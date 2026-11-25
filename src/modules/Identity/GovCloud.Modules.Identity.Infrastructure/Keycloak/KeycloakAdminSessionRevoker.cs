using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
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
    private const int MaxBodyBytes = 65_536;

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
        var accessToken = await RequestAccessTokenAsync(current, cancellationToken);
        if (!await UserExistsAsync(current, accessToken, userPathId, cancellationToken))
        {
            logger.LogInformation(
                "Keycloak user was already absent during session revoke. Outcome={Outcome}",
                "already-gone");
            return;
        }

        await LogoutAsync(current, accessToken, userPathId, cancellationToken);
    }

    private async Task<string> RequestAccessTokenAsync(
        KeycloakAdminOptions current,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            Endpoint(current, $"/realms/{Uri.EscapeDataString(current.Realm.Trim())}/protocol/openid-connect/token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = current.ClientId.Trim(),
                ["client_secret"] = current.ClientSecret.Trim(),
            }),
        };

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (IsRedirect(response.StatusCode) || response.StatusCode != HttpStatusCode.OK)
        {
            await DrainAsync(response.Content, cancellationToken);
            throw new KeycloakSessionRevokeException(
                $"Keycloak token request failed with status {(int)response.StatusCode}.");
        }

        var body = await ReadLimitedAsync(response.Content, cancellationToken);
        return ReadAccessToken(body);
    }

    private async Task<bool> UserExistsAsync(
        KeycloakAdminOptions current,
        string accessToken,
        string userId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            Endpoint(current, $"/admin/realms/{Uri.EscapeDataString(current.Realm.Trim())}/users/{Uri.EscapeDataString(userId)}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            await DrainAsync(response.Content, cancellationToken);
            return false;
        }

        if (IsRedirect(response.StatusCode) || response.StatusCode != HttpStatusCode.OK)
        {
            await DrainAsync(response.Content, cancellationToken);
            throw new KeycloakSessionRevokeException(
                $"Keycloak user lookup failed with status {(int)response.StatusCode}.");
        }

        await DrainAsync(response.Content, cancellationToken);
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
            Endpoint(
                current,
                $"/admin/realms/{Uri.EscapeDataString(current.Realm.Trim())}/users/{Uri.EscapeDataString(userId)}/logout"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.NotFound)
        {
            await DrainAsync(response.Content, cancellationToken);
            return;
        }

        await DrainAsync(response.Content, cancellationToken);
        throw new KeycloakSessionRevokeException(
            IsRedirect(response.StatusCode)
                ? "Keycloak admin endpoint returned a redirect."
                : $"Keycloak logout failed with status {(int)response.StatusCode}.");
    }

    private static Uri Endpoint(KeycloakAdminOptions current, string path)
    {
        var baseUrl = current.BaseUrl.Trim().TrimEnd('/');
        return new Uri(baseUrl + path, UriKind.Absolute);
    }

    private static string ReadAccessToken(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("access_token", out var tokenElement)
                || tokenElement.ValueKind != JsonValueKind.String)
            {
                throw new KeycloakSessionRevokeException("Keycloak token response did not include an access token.");
            }

            var token = tokenElement.GetString();
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new KeycloakSessionRevokeException("Keycloak token response did not include an access token.");
            }

            return token;
        }
        catch (KeycloakSessionRevokeException)
        {
            throw;
        }
        catch (JsonException)
        {
            throw new KeycloakSessionRevokeException("Keycloak token response was not valid JSON.");
        }
    }

    private static async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is > MaxBodyBytes)
        {
            throw new KeycloakSessionRevokeException("Keycloak response was too large.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > MaxBodyBytes)
            {
                throw new KeycloakSessionRevokeException("Keycloak response was too large.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    private static async Task DrainAsync(HttpContent? content, CancellationToken cancellationToken)
    {
        if (content is null)
        {
            return;
        }

        if (content.Headers.ContentLength is > MaxBodyBytes)
        {
            return;
        }

        try
        {
            await using var stream = await content.ReadAsStreamAsync(cancellationToken);
            var chunk = new byte[8192];
            var total = 0;
            while (total < MaxBodyBytes)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (IOException)
        {
            // The status code is already known. A truncated error body is discarded.
        }
    }

    private static bool IsRedirect(HttpStatusCode statusCode) =>
        (int)statusCode is >= 300 and <= 399;
}
