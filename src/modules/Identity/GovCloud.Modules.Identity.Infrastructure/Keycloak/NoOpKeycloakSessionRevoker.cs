using GovCloud.Modules.Identity.Application;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Used when <c>Identity:KeycloakAdmin</c> is disabled or <c>BaseUrl</c> is empty.
/// Remote revoke is skipped. Local account disable still makes the Host reject the next JWT.
/// </summary>
internal sealed class NoOpKeycloakSessionRevoker(ILogger<NoOpKeycloakSessionRevoker> logger) : IKeycloakSessionRevoker
{
    public Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keycloakSubjectId);
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogDebug(
            "Keycloak session revoke skipped because Identity:KeycloakAdmin is disabled or BaseUrl is empty.");
        return Task.CompletedTask;
    }
}
