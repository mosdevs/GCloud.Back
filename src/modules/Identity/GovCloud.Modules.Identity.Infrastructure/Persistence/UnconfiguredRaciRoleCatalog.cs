using GovCloud.Modules.Identity.Contracts;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class UnconfiguredRaciRoleCatalog : IRaciRoleCatalog
{
    public Task<IReadOnlySet<string>> GetKnownCodesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal));
    }
}
