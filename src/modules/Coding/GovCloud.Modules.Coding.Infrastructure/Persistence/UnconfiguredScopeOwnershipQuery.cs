using GovCloud.Modules.Identity.Contracts;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

internal sealed class UnconfiguredScopeOwnershipQuery : IIdentityScopeOwnershipQuery
{
    public Task<bool> BelongsToProgramAsync(
        Guid programId, ScopeKindDto kind, Guid scopeId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
