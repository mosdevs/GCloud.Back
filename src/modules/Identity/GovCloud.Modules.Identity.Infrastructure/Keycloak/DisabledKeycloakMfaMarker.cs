using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Used when <c>Identity:KeycloakAdmin</c> is disabled or <c>BaseUrl</c> is empty.
/// Requiring MFA fails closed. Not requiring it does not call Keycloak.
/// </summary>
internal sealed class DisabledKeycloakMfaMarker(ILogger<DisabledKeycloakMfaMarker> logger) : IKeycloakMfaMarker
{
    public Task<Result> SyncAsync(string keycloakSubjectId, bool mfaRequired, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keycloakSubjectId);
        cancellationToken.ThrowIfCancellationRequested();
        if (!mfaRequired)
        {
            logger.LogDebug(
                "Keycloak MFA marker left unchanged because MFA is not required and admin sync is disabled.");
            return Task.FromResult(Result.Success());
        }

        logger.LogDebug(
            "Keycloak MFA marker is unavailable because Identity:KeycloakAdmin is disabled or BaseUrl is empty.");
        return Task.FromResult(Result.Failure(IdentityErrors.MfaMarkerUnavailable()));
    }
}
