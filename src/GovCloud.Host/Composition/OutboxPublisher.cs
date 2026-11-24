using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Time;
using MassTransit;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GovCloud.Host;

/// <summary>
/// Background publisher: claim pending outbox rows and publish via MassTransit with traceId header.
/// </summary>
internal sealed class OutboxPublisher(
    IConfiguration configuration,
    IOptionsMonitor<OutboxOptions> options,
    IClock clock,
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    public const string TraceIdHeader = "traceId";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var current = options.CurrentValue;
            var delay = TimeSpan.FromSeconds(Math.Clamp(current.PollIntervalSeconds, 1, 60));

            try
            {
                await PublishPendingAsync(current, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Outbox publisher cycle failed.");
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task PublishPendingAsync(OutboxOptions current, CancellationToken cancellationToken)
    {
        if (current.Schemas.Length == 0)
        {
            return;
        }

        var connectionString = configuration.GetConnectionString(ReadinessConnectionStringNames.Primary);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        foreach (var schema in current.Schemas)
        {
            await PublishSchemaAsync(connection, schema, cancellationToken);
        }
    }

    private async Task PublishSchemaAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        IReadOnlyList<OutboxMessage> pending;
        try
        {
            pending = await OutboxWriter.ClaimPendingAsync(transaction, schema, cancellationToken: cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Outbox claim failed for schema {Schema}.", schema);
            await transaction.RollbackAsync(cancellationToken);
            return;
        }

        if (pending.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var bus = scope.ServiceProvider.GetRequiredService<IBus>();

        foreach (var message in pending)
        {
            try
            {
                await bus.Publish(
                    message,
                    context =>
                    {
                        if (!string.IsNullOrWhiteSpace(message.TraceId))
                        {
                            context.Headers.Set(TraceIdHeader, message.TraceId);
                        }
                    },
                    cancellationToken);

                await OutboxWriter.MarkPublishedAsync(transaction, schema, message.MessageId, clock.UtcNow, cancellationToken);
                logger.LogInformation(
                    "Published outbox message {MessageId} of type {MessageType}.",
                    message.MessageId,
                    message.Type);
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Failed to publish outbox message {MessageId} of type {MessageType}.",
                    message.MessageId,
                    message.Type);
                await OutboxWriter.IncrementAttemptAsync(transaction, schema, message.MessageId, cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
