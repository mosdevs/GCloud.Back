using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// Writes the Keycloak user attribute that the govcloud browser flow uses for conditional OTP.
/// Implementations must not log secrets, access tokens, or the user document.
/// </summary>
public interface IKeycloakMfaMarker
{
    Task<Result> SyncAsync(string keycloakSubjectId, bool mfaRequired, CancellationToken cancellationToken);
}
