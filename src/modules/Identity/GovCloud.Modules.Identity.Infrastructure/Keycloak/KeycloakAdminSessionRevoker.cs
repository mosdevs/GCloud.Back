using System.Net;
using System.Net.Http.Headers;
using GovCloud.Modules.Identity.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Keycloak Admin client-credentials caller. Logs status only — never the client secret or access token.
/// </summary>
internal sealed class KeycloakAdminSessionRevoker(
    HttpClient httpClient,
    IOptions<KeycloakAdminOptions> options,
    ILogger<KeycloakAdminSessionRevoker> logger) : IKeycloakSessionRevoker
{
    public async Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keycloakSubjectId);

        var current = options.Value;
        if (!current.Enabled || !KeycloakAdminOptionsValidator.Check(current).Succeeded)
        {
            throw new KeycloakSessionRevokeException("Keycloak admin client configuration is not usable.");
        }

        if (keycloakSubjectId.AsSpan().IndexOfAny("/\\?#") >= 0
            || !Guid.TryParse(keycloakSubjectId.Trim(), out var userId))
        {
            throw new KeycloakSessionRevokeException("Keycloak subject is not a user id.");
        }

        var userPathId = userId.ToString("D");
        var accessToken = await KeycloakAdminHttp.RequestAccessTokenAsync(httpClient, current, cancellationToken);
        if (!await UserExistsAsync(current, accessToken, userPathId, cancellationToken))
        {
            logger.LogInformation(
                "Keycloak user was already absent during session revoke. Outcome={Outcome}",
                "already-gone");
            return;
        }

        await LogoutAsync(current, accessToken, userPathId, cancellationToken);
    }

    private async Task<bool> UserExistsAsync(
        KeycloakAdminOptions current,
        string accessToken,
        string userId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            KeycloakAdminHttp.Endpoint(current, $"/admin/realms/{Uri.EscapeDataString(current.Realm.Trim())}/users/{Uri.EscapeDataString(userId)}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            return false;
        }

        if (KeycloakAdminHttp.IsRedirect(response.StatusCode) || response.StatusCode != HttpStatusCode.OK)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            throw new KeycloakSessionRevokeException(
                $"Keycloak user lookup failed with status {(int)response.StatusCode}.");
        }

        await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
        return true;
    }

    private async Task LogoutAsync(
        KeycloakAdminOptions current,
        string accessToken,
        string userId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            KeycloakAdminHttp.Endpoint(
                current,
                $"/admin/realms/{Uri.EscapeDataString(current.Realm.Trim())}/users/{Uri.EscapeDataString(userId)}/logout"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.NotFound)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            return;
        }

        await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
        throw new KeycloakSessionRevokeException(
            KeycloakAdminHttp.IsRedirect(response.StatusCode)
                ? "Keycloak admin endpoint returned a redirect."
                : $"Keycloak logout failed with status {(int)response.StatusCode}.");
    }
}
