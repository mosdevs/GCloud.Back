using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure.DirectorySync;

/// <summary>
/// No-op for <c>Integrations:Ldap=false</c>. Does not invent directory users (USR-05 deferred).
/// </summary>
internal sealed class NoOpDirectorySync(ILogger<NoOpDirectorySync> logger) : IDirectorySync
{
    public Task<Result> SyncInternalUsersAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogDebug("Directory sync skipped because Integrations:Ldap is false (USR-05 deferred).");
        return Task.FromResult(Result.Success());
    }
}
