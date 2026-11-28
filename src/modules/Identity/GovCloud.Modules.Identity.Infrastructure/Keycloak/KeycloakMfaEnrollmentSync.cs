using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Machine accounts skip HTTP. Humans go through the marker, then existing sessions are revoked
/// when MFA becomes required so a password-only session cannot continue.
/// </summary>
internal sealed class KeycloakMfaEnrollmentSync(
    IKeycloakMfaMarker marker,
    IKeycloakSessionRevoker sessionRevoker,
    IOptions<KeycloakAdminOptions> options,
    ILogger<KeycloakMfaEnrollmentSync> logger) : IMfaEnrollmentSync
{
    public async Task<Result> ApplyAsync(
        AccountKind kind,
        string keycloakSubjectId,
        bool mfaRequired,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keycloakSubjectId);

        if (kind == AccountKind.Machine)
        {
            logger.LogDebug("Machine account skips the Keycloak MFA marker.");
            return Result.Success();
        }

        if (!KeycloakAdminHttp.IsRemoteAdminConfigured(options.Value))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!mfaRequired)
            {
                return Result.Success();
            }

            logger.LogDebug(
                "Keycloak MFA marker is unavailable because Identity:KeycloakAdmin is disabled or not usable.");
            return Result.Failure(IdentityErrors.MfaMarkerUnavailable());
        }

        var synced = await marker.SyncAsync(keycloakSubjectId, mfaRequired, cancellationToken);
        if (synced.IsFailure || !mfaRequired)
        {
            return synced;
        }

        try
        {
            await sessionRevoker.RevokeAllSessionsAsync(keycloakSubjectId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Keycloak session revoke after MFA marker failed. Outcome={Outcome}",
                IdentityErrors.MfaMarkerFailedCode);
            return Result.Failure(IdentityErrors.MfaMarkerFailed());
        }

        return Result.Success();
    }
}
