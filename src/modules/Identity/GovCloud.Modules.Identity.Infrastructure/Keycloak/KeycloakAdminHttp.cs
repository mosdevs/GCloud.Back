using System.Net;
using System.Text;
using System.Text.Json;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Shared Keycloak admin HTTP calls. Token and logout failures keep the P054 exception text.
/// Response bodies are never logged; callers must not put secrets into exception messages.
/// </summary>
internal static class KeycloakAdminHttp
{
    public const int MaxBodyBytes = 65_536;

    public static bool IsRemoteAdminConfigured(KeycloakAdminOptions current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return current.Enabled
            && !string.IsNullOrWhiteSpace(current.BaseUrl)
            && KeycloakAdminOptionsValidator.Check(current).Succeeded;
    }

    public static Uri Endpoint(KeycloakAdminOptions current, string path)
    {
        var baseUrl = current.BaseUrl.Trim().TrimEnd('/');
        return new Uri(baseUrl + path, UriKind.Absolute);
    }

    public static async Task<string> RequestAccessTokenAsync(
        HttpClient httpClient,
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

    public static string ReadAccessToken(string json)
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

    public static async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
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

    public static async Task DrainAsync(HttpContent? content, CancellationToken cancellationToken)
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

    public static bool IsRedirect(HttpStatusCode statusCode) =>
        (int)statusCode is >= 300 and <= 399;
}
