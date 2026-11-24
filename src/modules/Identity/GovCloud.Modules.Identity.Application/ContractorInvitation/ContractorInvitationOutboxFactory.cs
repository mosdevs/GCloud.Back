using System.Text.Json;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application;

internal static class ContractorInvitationOutboxFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public static OutboxMessage Issued(ContractorInvitation invitation, string plaintextToken, string? traceId, IClock clock)
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                invitationId = invitation.Id,
                contractId = invitation.ContractId,
                letterReference = invitation.LetterReference,
                displayName = invitation.DisplayName,
                keycloakSubjectId = invitation.KeycloakSubjectId,
                contractEndsAt = invitation.ContractEndsAt.UtcDateTimeOffset,
                expiresAt = invitation.ExpiresAt.UtcDateTimeOffset,
                graceDaysApplied = invitation.GraceDaysApplied,
                token = plaintextToken,
            },
            JsonOptions);

        return OutboxMessage.Create(ContractorInvitationEventTypes.Issued, payload, NormalizeTrace(traceId), clock);
    }

    public static OutboxMessage Accepted(ContractorInvitation invitation, Guid userAccountId, string? traceId, IClock clock)
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                invitationId = invitation.Id,
                contractId = invitation.ContractId,
                userAccountId,
                keycloakSubjectId = invitation.KeycloakSubjectId,
                expiresAt = invitation.ExpiresAt.UtcDateTimeOffset,
            },
            JsonOptions);

        return OutboxMessage.Create(ContractorInvitationEventTypes.Accepted, payload, NormalizeTrace(traceId), clock);
    }

    public static OutboxMessage Rejected(ContractorInvitation invitation, Error error, string? traceId, IClock clock)
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                invitationId = invitation.Id,
                contractId = invitation.ContractId,
                reason = RejectReasonFor(error),
            },
            JsonOptions);

        return OutboxMessage.Create(ContractorInvitationEventTypes.Rejected, payload, NormalizeTrace(traceId), clock);
    }

    public static OutboxMessage Revoked(ContractorInvitation invitation, Guid revokedBy, string? traceId, IClock clock)
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                invitationId = invitation.Id,
                contractId = invitation.ContractId,
                revokedBy,
            },
            JsonOptions);

        return OutboxMessage.Create(ContractorInvitationEventTypes.Revoked, payload, NormalizeTrace(traceId), clock);
    }

    public static string RejectReasonFor(Error error) => error.Code switch
    {
        IdentityErrors.InvitationExpiredCode => "expired",
        IdentityErrors.InvitationAlreadyUsedCode => "used",
        IdentityErrors.InvitationRevokedCode => "revoked",
        _ => "rejected",
    };

    private static string? NormalizeTrace(string? traceId)
    {
        if (string.IsNullOrWhiteSpace(traceId) || traceId.Length > OutboxMessage.MaxTraceIdLength)
        {
            return null;
        }

        return traceId;
    }
}
