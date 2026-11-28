using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// LDAP/directory sync port (USR-05). Stage 5 ships the port only; real sync stays deferred.
/// When enabled later, sync must create internal users only and must never clear local roles.
/// </summary>
public interface IDirectorySync
{
    Task<Result> SyncInternalUsersAsync(CancellationToken cancellationToken);
}
