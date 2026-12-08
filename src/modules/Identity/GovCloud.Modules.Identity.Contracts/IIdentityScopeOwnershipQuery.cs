namespace GovCloud.Modules.Identity.Contracts;

public interface IIdentityScopeOwnershipQuery
{
    Task<bool> BelongsToProgramAsync(Guid programId, ScopeKindDto kind, Guid scopeId, CancellationToken cancellationToken = default);
}
