namespace GovCloud.Modules.Identity.Application;

public sealed record DeactivateUserAccount(
    Guid ActorId,
    Guid UserAccountId,
    string? Reason,
    string? TraceId);
