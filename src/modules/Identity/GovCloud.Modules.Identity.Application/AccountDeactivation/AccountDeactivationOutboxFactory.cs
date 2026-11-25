using System.Text.Json;
using System.Text.Json.Serialization;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application;

internal static class AccountDeactivationOutboxFactory
{
    internal const int MaxReasonLength = 500;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static OutboxMessage Deactivated(
        UserAccount account,
        Guid actorId,
        string? reason,
        string? traceId,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(clock);

        var normalizedReason = NormalizeReason(reason);
        if (normalizedReason is { Length: > MaxReasonLength })
        {
            throw new ArgumentException(
                $"Deactivation reason must be at most {MaxReasonLength} characters.",
                nameof(reason));
        }

        var occurredAt = clock.UtcNow.UtcDateTimeOffset;
        var payload = JsonSerializer.Serialize(
            new DeactivatedPayload(
                account.Id,
                account.KeycloakSubjectId,
                actorId,
                occurredAt,
                normalizedReason),
            JsonOptions);

        return OutboxMessage.Create(
            AccountDeactivationEventTypes.Deactivated,
            payload,
            NormalizeTrace(traceId),
            clock);
    }

    internal static string? NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        return reason.Trim();
    }

    private static string? NormalizeTrace(string? traceId)
    {
        if (string.IsNullOrWhiteSpace(traceId) || traceId.Length > OutboxMessage.MaxTraceIdLength)
        {
            return null;
        }

        return traceId;
    }

    private sealed record DeactivatedPayload(
        Guid UserAccountId,
        string KeycloakSubjectId,
        Guid ActorId,
        DateTimeOffset OccurredAt,
        string? Reason);
}
