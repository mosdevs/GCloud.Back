using System.Net;
using System.Text;
using System.Text.Json;
using GovCloud.Modules.Identity.Infrastructure;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Tests;

public sealed class KeycloakAccountLifecycleHttpTests
{
    private static readonly string Subject = Guid.NewGuid().ToString("D");

    [Fact]
    public async Task Provisioning_starts_disabled_with_required_password_and_otp_actions()
    {
        var handler = new Handler { Status = HttpStatusCode.Created };
        using var client = new HttpClient(handler);
        var provider = new KeycloakAccountLifecycle(client, Settings());
        Assert.Equal(Subject, await provider.CreateDisabledAsync("username", "user@example.test", default));
        using var json = JsonDocument.Parse(handler.Body!);
        Assert.False(json.RootElement.GetProperty("enabled").GetBoolean());
        Assert.False(json.RootElement.GetProperty("emailVerified").GetBoolean());
        Assert.Contains(json.RootElement.GetProperty("requiredActions").EnumerateArray(), v => v.GetString() == "CONFIGURE_TOTP");
        Assert.DoesNotContain("credentials", handler.Body!, StringComparison.Ordinal);
        Assert.Equal("Bearer service-token", handler.Authorization);
    }

    [Fact]
    public async Task Recovery_uses_provider_action_with_expiry_and_no_client_redirect_or_password()
    {
        var handler = new Handler();
        using var client = new HttpClient(handler);
        await new KeycloakAccountLifecycle(client, Settings()).SendRecoveryAsync(Subject, default);
        Assert.EndsWith("/execute-actions-email?lifespan=300", handler.Url, StringComparison.Ordinal);
        Assert.Equal("[\"UPDATE_PASSWORD\"]", handler.Body);
        Assert.DoesNotContain("redirect_uri", handler.Url!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disabled_configuration_and_redirect_never_report_success()
    {
        var handler = new Handler { Status = HttpStatusCode.Found };
        using var client = new HttpClient(handler);
        var provider = new KeycloakAccountLifecycle(client, Settings());
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SendRecoveryAsync(Subject, default));
        var disabled = Settings();
        disabled.Value.Enabled = false;
        var unavailable = new KeycloakAccountLifecycle(client, disabled);
        Assert.False(unavailable.IsAvailable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unavailable.SessionsAsync(Subject, default));
        Assert.False(await unavailable.IsActiveAsync(Subject, "session-id", default));
    }

    private static IOptions<KeycloakAdminOptions> Settings() => Options.Create(new KeycloakAdminOptions
    { Enabled = true, BaseUrl = "https://keycloak.test", Realm = "govcloud", ClientId = "identity-admin", ClientSecret = "server-secret" });
    private sealed class Handler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.NoContent;
        public string? Body { get; private set; }
        public string? Url { get; private set; }
        public string? Authorization { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal))
                return new(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"service-token\"}", Encoding.UTF8, "application/json") };
            Url = request.RequestUri.OriginalString;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var response = new HttpResponseMessage(Status);
            response.Headers.Location = new Uri("https://keycloak.test/admin/realms/govcloud/users/" + Subject);
            return response;
        }
    }
}
