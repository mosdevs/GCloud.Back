namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// Revokes every Keycloak session for a local account subject. Implementations must not log secrets or access tokens.
/// </summary>
public interface IKeycloakSessionRevoker
{
    Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken);
}
