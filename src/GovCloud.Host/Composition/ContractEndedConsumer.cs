using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace GovCloud.Host;

/// <summary>Durable adapter; business handling remains idempotent.</summary>
internal sealed class ContractEndedConsumer(
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    ILogger<ContractEndedConsumer> logger) : BackgroundService
{
    internal const string Queue = "govcloud.identity.contract-ended";
    internal const string DeadLetterQueue = Queue + ".invalid";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    Uri = new Uri(configuration.GetConnectionString(ReadinessConnectionStringNames.RabbitMq)!),
                    AutomaticRecoveryEnabled = false,
                    RequestedConnectionTimeout = TimeSpan.FromSeconds(10),
                };
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await channel.ExchangeDeclareAsync(RabbitMqOutboxTransport.Exchange, ExchangeType.Topic,
                    durable: true, autoDelete: false, cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync(DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
                    arguments: new Dictionary<string, object?>
                    {
                        ["x-dead-letter-exchange"] = "",
                        ["x-dead-letter-routing-key"] = DeadLetterQueue,
                    }, cancellationToken: stoppingToken);
                await channel.QueueBindAsync(Queue, RabbitMqOutboxTransport.Exchange, "contract.ended", cancellationToken: stoppingToken);
                await channel.BasicQosAsync(0, 1, false, stoppingToken);
                var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync += (_, _) => { failed.TrySetResult(); return Task.CompletedTask; };
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    OutboxMessage envelope;
                    ContractEnded message;
                    try
                    {
                        envelope = Parse(delivery.BasicProperties.Type, delivery.Body.Span);
                        message = JsonSerializer.Deserialize<ContractEnded>(envelope.Payload,
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                            ?? throw new JsonException("Contract payload missing.");
                        if (message.ContractId == Guid.Empty) throw new JsonException("Contract identifier missing.");
                    }
                    catch (JsonException)
                    {
                        try { await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken: stoppingToken); }
                        catch (Exception) { failed.TrySetResult(); }
                        return;
                    }
                    try
                    {
                        await using var scope = scopeFactory.CreateAsyncScope();
                        var handler = scope.ServiceProvider.GetRequiredService<IContractEndedHandler>();
                        var result = await handler.HandleAsync(message, envelope.TraceId, stoppingToken);
                        if (result.IsFailure)
                        {
                            if (result.Error.Code == CommonErrors.RequiredFieldCode)
                            {
                                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken: stoppingToken);
                                return;
                            }
                            throw new InvalidOperationException("Contract event handling failed.");
                        }
                        await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
                    catch (Exception)
                    {
                        logger.LogWarning("ContractEnded handling failed; delivery will be retried.");
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                            await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: true, cancellationToken: stoppingToken);
                        }
                        catch (Exception) { failed.TrySetResult(); }
                    }
                };
                consumer.UnregisteredAsync += (_, _) => { failed.TrySetResult(); return Task.CompletedTask; };
                await channel.BasicConsumeAsync(Queue, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
                await failed.Task.WaitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("ContractEnded consumer connection failed; reconnecting."); }
            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    internal static OutboxMessage Parse(string? type, ReadOnlySpan<byte> body)
    {
        if (type != RabbitMqOutboxTransport.EnvelopeType || body.Length > OutboxMessage.MaxPayloadBytes * 6 + 4096)
            throw new JsonException("Unsupported envelope.");
        var envelope = JsonSerializer.Deserialize<OutboxMessage>(body);
        if (envelope is null || envelope.MessageId == Guid.Empty || envelope.Type != "contract.ended"
            || string.IsNullOrWhiteSpace(envelope.Payload)) throw new JsonException("Invalid envelope.");
        if (envelope.OccurredAt == default || envelope.OccurredAt.Offset != TimeSpan.Zero)
            throw new JsonException("Invalid envelope timestamp.");
        try
        {
            OutboxMessageRules.ValidatePayload(envelope.Payload);
            OutboxMessageRules.ValidateTraceId(envelope.TraceId);
        }
        catch (ArgumentException exception)
        {
            throw new JsonException("Invalid envelope limits.", exception);
        }
        return envelope;
    }
}
