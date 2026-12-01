using System.Text;
using System.Text.Json;
using GovCloud.SharedKernel.Messaging;
using RabbitMQ.Client;

namespace GovCloud.Host;

internal interface IOutboxTransport : IAsyncDisposable
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
}

internal sealed class RabbitMqOutboxTransport(IConfiguration configuration) : IOutboxTransport
{
    internal const string Exchange = "govcloud.events";
    internal const string EnvelopeType = "govcloud.outbox.v1";
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        if (_channel is null)
        {
            var uri = configuration.GetConnectionString(ReadinessConnectionStringNames.RabbitMq)
                ?? throw new InvalidOperationException("RabbitMQ configuration missing.");
            var factory = new ConnectionFactory
            {
                Uri = new Uri(uri),
                AutomaticRecoveryEnabled = false,
                RequestedConnectionTimeout = TimeSpan.FromSeconds(10),
            };
            try
            {
                _connection = await factory.CreateConnectionAsync(token);
                _channel = await _connection.CreateChannelAsync(new CreateChannelOptions(true, true), token);
                await _channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: token);
            }
            catch
            {
                await DisposeAsync();
                _channel = null;
                _connection = null;
                throw;
            }
        }
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            Type = EnvelopeType,
            MessageId = message.MessageId.ToString(),
            Headers = message.TraceId is null ? null : new Dictionary<string, object?>
            {
                [OutboxPublisher.TraceIdHeader] = Encoding.UTF8.GetBytes(message.TraceId),
            },
        };
        await _channel.BasicPublishAsync(Exchange, message.Type, mandatory: true,
            basicProperties: properties, body: JsonSerializer.SerializeToUtf8Bytes(message), cancellationToken: token);
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
