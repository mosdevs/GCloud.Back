using GovCloud.Modules.Identity.Application;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

/// <summary>
/// Fail-closed query used when ConnectionStrings:Primary is blank. Never opens a socket.
/// </summary>
internal sealed class UnconfiguredLocalAccountBySubjectQuery : ILocalAccountBySubjectQuery
{
    public Task<LocalAccountLookup> FindAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LocalAccountLookup.Unavailable());
    }
}
