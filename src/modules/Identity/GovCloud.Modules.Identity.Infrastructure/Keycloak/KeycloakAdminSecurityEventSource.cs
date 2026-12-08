using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class KeycloakAdminSecurityEventSource(HttpClient http, IOptions<KeycloakAdminOptions> options) : IKeycloakSecurityEventSource
{
    internal static bool IsSupportedType(string? type) => type is "LOGIN_ERROR" or "LOGOUT" or "LOGOUT_ERROR" or "USER_DISABLED_BY_TEMPORARY_LOCKOUT" or "USER_DISABLED_BY_PERMANENT_LOCKOUT";

    public async Task<IReadOnlyList<KeycloakSecurityEvent>> ReadAsync(KeycloakSecurityEventCursor cursor, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!KeycloakAdminHttp.IsRemoteAdminConfigured(settings) || !string.Equals(cursor.Realm, settings.Realm.Trim(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Keycloak security event source is unavailable.");
        }

        var token = await KeycloakAdminHttp.RequestAccessTokenAsync(http, settings, cancellationToken);
        var path = $"/admin/realms/{Uri.EscapeDataString(cursor.Realm)}/events"
            + $"?dateFrom={cursor.FromMilliseconds.ToString(CultureInfo.InvariantCulture)}&dateTo={cursor.ToMilliseconds.ToString(CultureInfo.InvariantCulture)}"
            + $"&first={cursor.Offset.ToString(CultureInfo.InvariantCulture)}&max={IKeycloakSecurityEventSource.PageSize}&direction=asc"
            + "&type=LOGIN_ERROR&type=LOGOUT&type=LOGOUT_ERROR&type=USER_DISABLED_BY_TEMPORARY_LOCKOUT&type=USER_DISABLED_BY_PERMANENT_LOCKOUT";
        using var request = new HttpRequestMessage(HttpMethod.Get, KeycloakAdminHttp.Endpoint(settings, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            throw new InvalidOperationException("Keycloak security event request failed.");
        }

        return Parse(await KeycloakAdminHttp.ReadLimitedAsync(response.Content, cancellationToken), cursor);
    }

    internal static IReadOnlyList<KeycloakSecurityEvent> Parse(string json, KeycloakSecurityEventCursor cursor)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (document.RootElement.ValueKind != JsonValueKind.Array
                || document.RootElement.GetArrayLength() > IKeycloakSecurityEventSource.PageSize)
            {
                throw InvalidPage();
            }

            var events = new List<KeycloakSecurityEvent>();
            var lastTime = cursor.FromMilliseconds;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !TryString(item, "id", out var id) || !Guid.TryParse(id, out var eventId)
                    || !TryString(item, "type", out var type) || !IsSupportedType(type)
                    || !item.TryGetProperty("time", out var timeElement) || !timeElement.TryGetInt64(out var time)
                    || time < lastTime || time > cursor.ToMilliseconds)
                {
                    throw InvalidPage();
                }

                lastTime = time;
                string? subject = null;
                if (TryString(item, "userId", out var userId) && Guid.TryParse(userId, out var parsedUser))
                {
                    subject = parsedUser.ToString("D");
                }

                string? clientIp = null;
                if (TryString(item, "ipAddress", out var ip) && IPAddress.TryParse(ip, out var parsedIp))
                {
                    clientIp = parsedIp.ToString();
                }

                events.Add(new(eventId.ToString("D"), type!, Instant.FromUnixTimeMilliseconds(time), subject, clientIp));
            }

            return events;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentOutOfRangeException or InvalidOperationException or FormatException)
        {
            // A hostile or malformed response never reaches a checkpoint or a log body.
            throw InvalidPage();
        }
    }

    private static bool TryString(JsonElement element, string name, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return value is { Length: > 0 and <= 128 };
    }

    private static InvalidOperationException InvalidPage() => new("Keycloak security event page was rejected.");
}
