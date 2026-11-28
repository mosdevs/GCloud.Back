using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure.DirectorySync;

/// <summary>
/// Fail-closed stand-in when <c>Integrations:Ldap=true</c> before the real adapter ships.
/// Never pretends a successful sync.
/// </summary>
internal sealed class UnimplementedDirectorySync(ILogger<UnimplementedDirectorySync> logger) : IDirectorySync
{
    public Task<Result> SyncInternalUsersAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogWarning(
            "Directory sync port invoked with Integrations:Ldap=true but no LDAP adapter is registered. Outcome={Outcome}",
            IdentityErrors.DirectorySyncUnavailableCode);
        return Task.FromResult(Result.Failure(IdentityErrors.DirectorySyncUnavailable()));
    }
}
