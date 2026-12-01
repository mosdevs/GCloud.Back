using GovCloud.Modules.Identity.Application;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Used when <c>Identity:KeycloakAdmin</c> is disabled or <c>BaseUrl</c> is empty.
/// Remote revocation is unavailable; durable recovery remains pending. Local disable still rejects the next JWT.
/// </summary>
internal sealed class UnavailableKeycloakSessionRevoker(ILogger<UnavailableKeycloakSessionRevoker> logger) : IKeycloakSessionRevoker
{
    public Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keycloakSubjectId);
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogDebug(
            "Keycloak session revocation remains pending because remote administration is disabled.");
        throw new KeycloakSessionRevokeException("Keycloak session revocation is unavailable while remote administration is disabled.");
    }
}
