namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Keycloak admin call failed. The message must stay free of client secrets and access tokens.
/// </summary>
internal sealed class KeycloakSessionRevokeException : Exception
{
    public KeycloakSessionRevokeException(string message)
        : base(message)
    {
    }
}
