using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application;

public sealed record IssueContractorInvitation(
    Guid ActorId,
    Guid ContractId,
    Instant ContractEndsAt,
    string LetterReference,
    string DisplayName,
    string KeycloakSubjectId,
    string? TraceId);

public sealed record AcceptContractorInvitation(string Token, string? TraceId);

public sealed record RevokeContractorInvitation(Guid InvitationId, Guid ActorId, string? TraceId);

public sealed record IssuedContractorInvitation(
    Guid InvitationId,
    string PlaintextToken,
    Instant ContractEndsAt,
    Instant ExpiresAt,
    int GraceDaysApplied);

public sealed record AcceptedContractorInvitation(
    Guid InvitationId,
    Guid UserAccountId,
    Guid ContractId,
    string KeycloakSubjectId);
