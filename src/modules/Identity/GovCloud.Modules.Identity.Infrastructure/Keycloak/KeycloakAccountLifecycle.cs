using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class KeycloakAccountLifecycle(HttpClient http, IOptions<KeycloakAdminOptions> options) : IIdentityProviderAccounts, IIdentitySessionAdmission
{
    public bool IsAvailable => KeycloakAdminHttp.IsRemoteAdminConfigured(options.Value);
    public bool Enabled => options.Value.Enabled;

    public async Task<string> CreateDisabledAsync(string username, string email, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, "/users", new { username, email, enabled = false, emailVerified = false, requiredActions = new[] { "UPDATE_PASSWORD", "CONFIGURE_TOTP" } }, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Created) throw Rejected();
        var location = response.Headers.Location;
        var id = location is { IsAbsoluteUri: true } ? location.Segments.LastOrDefault() : null;
        if (!Guid.TryParse(id, out var subject)) throw Rejected();
        return subject.ToString("D");
    }

    public async Task EnableAndRevokeAsync(string subject, CancellationToken cancellationToken)
    {
        var userPath = UserPath(subject);
        // A partial representation updates enabled only; attributes/MFA/credentials are preserved.
        using (var response = await SendAsync(HttpMethod.Put, userPath, new { enabled = true }, cancellationToken))
            RequireNoContent(response);
        using (var response = await SendAsync(HttpMethod.Post, userPath + "/logout", null, cancellationToken))
            RequireNoContent(response);
    }

    public async Task<IReadOnlyList<ProviderSession>> SessionsAsync(string subject, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, UserPath(subject) + "/sessions", null, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            return [];
        }
        if (response.StatusCode != HttpStatusCode.OK) throw Rejected();
        return ParseSessions(await KeycloakAdminHttp.ReadLimitedAsync(response.Content, cancellationToken));
    }

    public async Task RevokeSessionAsync(string subject, string sessionId, CancellationToken cancellationToken)
    {
        _ = UserPath(subject);
        if (!SafeSessionId(sessionId)) throw Rejected();
        // Defense in depth: the provider session must belong to this subject even for internal callers.
        if (!(await SessionsAsync(subject, cancellationToken)).Any(s => s.Id == sessionId)) throw Rejected();
        using var response = await SendAsync(HttpMethod.Delete, "/sessions/" + Uri.EscapeDataString(sessionId), null, cancellationToken);
        RequireNoContent(response);
    }

    public async Task SendRecoveryAsync(string subject, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Put, UserPath(subject) + "/execute-actions-email?lifespan=300", new[] { "UPDATE_PASSWORD" }, cancellationToken);
        RequireNoContent(response);
    }

    public async Task<bool> IsActiveAsync(string subject, string? sessionId, CancellationToken cancellationToken) =>
        IsAvailable && SafeSessionId(sessionId) && (await SessionsAsync(subject, cancellationToken)).Any(s => s.Id == sessionId);

    internal static IReadOnlyList<ProviderSession> ParseSessions(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > 100) throw Rejected();
            var sessions = new List<ProviderSession>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String || !SafeSessionId(idElement.GetString())
                    || !item.TryGetProperty("start", out var start) || !start.TryGetInt64(out var started) || started < 0
                    || !item.TryGetProperty("lastAccess", out var access) || !access.TryGetInt64(out var last) || last < started) throw Rejected();
                sessions.Add(new(idElement.GetString()!, started, last));
            }
            if (sessions.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != sessions.Count) throw Rejected();
            return sessions;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw Rejected(); }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string suffix, object? body, CancellationToken cancellationToken)
    {
        if (!IsAvailable) throw Rejected();
        var current = options.Value;
        var token = await KeycloakAdminHttp.RequestAccessTokenAsync(http, current, cancellationToken);
        using var request = new HttpRequestMessage(method, KeycloakAdminHttp.Endpoint(current, "/admin/realms/" + Uri.EscapeDataString(current.Realm.Trim()) + suffix));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        var response = await http.SendAsync(request, cancellationToken);
        if (KeycloakAdminHttp.IsRedirect(response.StatusCode)) { response.Dispose(); throw Rejected(); }
        return response;
    }
    private static string UserPath(string subject) => Guid.TryParse(subject, out var id) && id != Guid.Empty ? "/users/" + id.ToString("D", CultureInfo.InvariantCulture) : throw Rejected();
    private static bool SafeSessionId(string? id) => id is { Length: > 0 and <= 128 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static void RequireNoContent(HttpResponseMessage response) { if (response.StatusCode != HttpStatusCode.NoContent) throw Rejected(); }
    private static InvalidOperationException Rejected() => new("Identity provider operation was rejected.");
}

public static class IdentityAccountLifecycleRegistration
{
    public static IServiceCollection AddIdentityAccountLifecycle(this IServiceCollection services)
    {
        services.AddScoped<IIdentityAccountStore, Persistence.EfIdentityAccountStore>();
        services.AddScoped<IIdentityAccountService, IdentityAccountService>();
        services.AddHttpClient<KeycloakAccountLifecycle>(client => { client.Timeout = TimeSpan.FromSeconds(10); client.MaxResponseContentBufferSize = KeycloakAdminHttp.MaxBodyBytes; })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None });
        services.AddScoped<IIdentityProviderAccounts>(p => p.GetRequiredService<KeycloakAccountLifecycle>());
        services.AddScoped<IIdentitySessionAdmission>(p => p.GetRequiredService<KeycloakAccountLifecycle>());
        return services;
    }
}
