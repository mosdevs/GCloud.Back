using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Messaging;

/// <summary>
/// Durable outbox row and versioned RabbitMQ envelope. Consumers must tolerate duplicate deliveries.
/// </summary>
public sealed record OutboxMessage
{
    public const int MaxTypeLength = 200;
    public const int MaxPayloadBytes = 64 * 1024;
    public const int MaxTraceIdLength = 128;
    public const int MaxPublishAttempts = 5;

    public required Guid MessageId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string Type { get; init; }

    public required string Payload { get; init; }

    public string? TraceId { get; init; }

    public static OutboxMessage Create(
        string type,
        string payloadJson,
        string? traceId,
        IClock clock,
        Guid? messageId = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        OutboxMessageRules.ValidateType(type);
        OutboxMessageRules.ValidatePayload(payloadJson);
        OutboxMessageRules.ValidateTraceId(traceId);

        var occurredAt = clock.UtcNow.UtcDateTimeOffset;
        return new OutboxMessage
        {
            MessageId = messageId ?? Ids.EntityId.New(clock),
            OccurredAt = occurredAt,
            Type = type,
            Payload = payloadJson,
            TraceId = traceId,
        };
    }
}
