using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Networks;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace GovCloud.Host.IntegrationTests.Authentication;

/// <summary>Uses only a disposable realm/container. Never accesses a developer's existing Keycloak.</summary>
public sealed class KeycloakSecurityLiveFixture : IAsyncLifetime
{
    internal const string WebSecret = "isolated-web-client-secret-123456";
    internal const string AdminSecret = "isolated-admin-client-secret-123456";
    internal const string Password = "Isolated-User-Password-123!";
    private const string BootstrapPassword = "Isolated-Bootstrap-Password-123!";
    private IContainer _container = null!;
    private IContainer _mail = null!;
    private INetwork _network = null!;
    private byte[] _certificateHash = [];
    internal string BaseUrl { get; private set; } = string.Empty;
    internal string MailUrl { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        var realm = await File.ReadAllTextAsync(RealmPath());
        realm = realm.Replace("${KEYCLOAK_WEB_CLIENT_SECRET}", WebSecret, StringComparison.Ordinal)
            .Replace("${KEYCLOAK_MACHINE_CLIENT_SECRET}", "isolated-machine-secret-123456", StringComparison.Ordinal)
            .Replace("${KEYCLOAK_IDENTITY_ADMIN_CLIENT_SECRET}", AdminSecret, StringComparison.Ordinal);
        using var rsa = RSA.Create(2048);
        var certificateRequest = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        names.AddIpAddress(IPAddress.IPv6Loopback);
        certificateRequest.CertificateExtensions.Add(names.Build());
        certificateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        certificateRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        certificateRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        using var certificate = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(2));
        _certificateHash = certificate.GetCertHash(HashAlgorithmName.SHA256);
        _network = new NetworkBuilder().Build();
        await _network.CreateAsync();
        _mail = new ContainerBuilder("ghcr.io/axllent/mailpit:v1.34.0@sha256:23a2ef85bc50853ab3093645d1d64679afd8887e89da5e48a88940c172591a4e")
            .WithNetwork(_network).WithNetworkAliases("isolated-mail")
            .WithPortBinding(8025, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8025).ForPath("/readyz")))
            .Build();
        await _mail.StartAsync();
        MailUrl = $"http://{_mail.Hostname}:{_mail.GetMappedPublicPort(8025)}";
        _container = new ContainerBuilder("quay.io/keycloak/keycloak:26.8.2@sha256:7e66a96e4739239070aeaf72e4c5decf0f7f682cfc725b9f7ea2b336eaba38b3")
            .WithNetwork(_network)
            .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "isolated-admin")
            .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", BootstrapPassword)
            // Bound the disposable JVM; Keycloak's default heap scales to the entire Docker VM otherwise.
            .WithEnvironment("JAVA_OPTS_KC_HEAP", "-Xms64m -Xmx512m")
            .WithEnvironment("JAVA_OPTS_APPEND", "-XX:ActiveProcessorCount=2")
            .WithEnvironment("KC_LOG_LEVEL_ORG_KEYCLOAK_PROTOCOL_OIDC_MAPPERS_AMRPROTOCOLMAPPER", "debug")
            .WithEnvironment("KC_HTTP_ENABLED", "false")
            .WithEnvironment("KC_HTTPS_CERTIFICATE_FILE", "/opt/keycloak/conf/test.crt")
            .WithEnvironment("KC_HTTPS_CERTIFICATE_KEY_FILE", "/opt/keycloak/conf/test.key")
            .WithPortBinding(8443, true)
            .WithResourceMapping(Encoding.UTF8.GetBytes(certificate.ExportCertificatePem()), FilePath.Of("/opt/keycloak/conf/test.crt"), uid: 1000, fileMode: UnixFileModes.UserRead)
            .WithResourceMapping(Encoding.UTF8.GetBytes(rsa.ExportPkcs8PrivateKeyPem()), FilePath.Of("/opt/keycloak/conf/test.key"), uid: 1000, fileMode: UnixFileModes.UserRead)
            .WithResourceMapping(Encoding.UTF8.GetBytes(realm), FilePath.Of("/opt/keycloak/data/import/govcloud-realm.json"))
            .WithCommand("start-dev", "--import-realm")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Keycloak .* started in"))
            .Build();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        try
        {
            await _container.StartAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException("Isolated Keycloak did not become ready. " + await SanitizedLogsAsync(), exception);
        }
        BaseUrl = $"https://{_container.Hostname}:{_container.GetMappedPublicPort(8443)}";
    }

    internal HttpClientHandler CreatePinnedHandler(bool useCookies) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = useCookies,
        AutomaticDecompression = DecompressionMethods.None,
        ServerCertificateCustomValidationCallback = (_, certificate, _, errors) =>
            certificate is not null
            && errors is SslPolicyErrors.None or SslPolicyErrors.RemoteCertificateChainErrors
            && DateTime.UtcNow >= certificate.NotBefore.ToUniversalTime()
            && DateTime.UtcNow <= certificate.NotAfter.ToUniversalTime()
            && CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), _certificateHash),
    };

    internal HttpClient CreateClient() => new(CreatePinnedHandler(useCookies: true)) { Timeout = TimeSpan.FromSeconds(30) };

    internal async Task<string> SanitizedLogsAsync()
    {
        var (stdout, stderr) = await _container.GetLogsAsync();
        var diagnostic = (stdout + stderr).Replace(WebSecret, "[redacted]", StringComparison.Ordinal)
            .Replace(AdminSecret, "[redacted]", StringComparison.Ordinal)
            .Replace(Password, "[redacted]", StringComparison.Ordinal)
            .Replace(BootstrapPassword, "[redacted]", StringComparison.Ordinal);
        return diagnostic[^Math.Min(diagnostic.Length, 6000)..];
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        if (_mail is not null) await _mail.DisposeAsync();
        if (_network is not null) await _network.DisposeAsync();
    }

    internal async Task<HttpClient> AdminAsync()
    {
        var http = CreateClient();
        http.BaseAddress = new Uri(BaseUrl);
        using var response = await http.PostAsync("/realms/master/protocol/openid-connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "admin-cli",
            ["username"] = "isolated-admin",
            ["password"] = BootstrapPassword,
        }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static string RealmPath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "deploy", "compose", "keycloak", "import", "govcloud-realm.json");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new InvalidOperationException("Realm import file is missing.");
    }
}

[CollectionDefinition(nameof(KeycloakSecurityLiveCollection), DisableParallelization = true)]
public sealed class KeycloakSecurityLiveCollection;

[Collection(nameof(KeycloakSecurityLiveCollection))]
public sealed class KeycloakSecurityLiveTests(KeycloakSecurityLiveFixture fixture) : IClassFixture<KeycloakSecurityLiveFixture>
{
    private const string Callback = "http://127.0.0.1:5204/";

    [Fact]
    public async Task Actual_browser_requires_otp_signed_token_reports_methods_and_admin_pull_observes_failure()
    {
        try
        {
            await RunScenarioAsync();
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException("Isolated authentication scenario failed. " + await fixture.SanitizedLogsAsync(), exception);
        }
    }

    private async Task RunScenarioAsync()
    {
        using var admin = await fixture.AdminAsync();
        var username = "isolated-mfa-" + Guid.NewGuid().ToString("N");
        string userId;
        var user = new JsonObject
        {
            ["username"] = username,
            ["enabled"] = true,
            ["emailVerified"] = true,
            ["email"] = username + "@example.test",
            ["firstName"] = "Isolated",
            ["lastName"] = "Test",
            ["attributes"] = new JsonObject { ["govcloud.mfa"] = new JsonArray("required") },
            ["credentials"] = new JsonArray(new JsonObject { ["type"] = "password", ["value"] = KeycloakSecurityLiveFixture.Password, ["temporary"] = false }),
        };
        using (var create = await admin.PostAsync("/admin/realms/govcloud/users", Json(user)))
        {
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            Assert.NotNull(create.Headers.Location);
            userId = create.Headers.Location.Segments[^1];
            Assert.True(Guid.TryParse(userId, out _));
        }

        var started = DateTimeOffset.UtcNow.AddSeconds(-2).ToUnixTimeMilliseconds();
        using (var failedBrowser = Browser())
        using (var failed = await PasswordLoginAsync(failedBrowser, username, "incorrect-password"))
        {
            Assert.False(HasCode(failed));
        }

        // The first login reaches enrollment; no authorization code may be issued by password alone.
        using (var enrollment = Browser())
        using (var challenge = await PasswordLoginAsync(enrollment, username, KeycloakSecurityLiveFixture.Password))
        {
            Assert.False(HasCode(challenge));
            var html = await challenge.Content.ReadAsStringAsync();
            // Keycloak's QR view exposes the human-readable secret only after the manual-mode link is followed.
            var manualLink = Regex.Matches(html, "<a\\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))
                .Cast<Match>().SingleOrDefault(link => Attribute(link.Value, "id") == "mode-manual");
            if (manualLink is not null)
            {
                var manualPath = Attribute(manualLink.Value, "href");
                Assert.NotNull(manualPath);
                using var manual = await enrollment.GetAsync(IssuerTarget(manualPath));
                Assert.Equal(HttpStatusCode.OK, manual.StatusCode);
                html = await manual.Content.ReadAsStringAsync();
            }

            var secretMatch = Regex.Match(html, "id=\"kc-totp-secret-key\"[^>]*>([^<]+)<", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            var title = Regex.Match(html, "<title[^>]*>([^<]*)<", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            var error = Regex.Match(html, "id=\"kc-error-message\"[^>]*>([\\s\\S]*?)</div>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            var errorText = WebUtility.HtmlDecode(Regex.Replace(error.Groups[1].Value, "<[^>]*>", string.Empty, RegexOptions.None, TimeSpan.FromSeconds(1))).Trim();
            Assert.True(secretMatch.Success, $"A real OTP enrollment challenge was not returned. HTTP={(int)challenge.StatusCode}; page={title.Groups[1].Value.Trim()}; error={errorText[..Math.Min(errorText.Length, 300)]}");
            var secret = WebUtility.HtmlDecode(secretMatch.Groups[1].Value).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
            var form = Form(html);
            form.Fields["totp"] = Totp(secret);
            form.Fields["userLabel"] = "isolated-test";
            using var enrolled = await enrollment.PostAsync(form.Action, new FormUrlEncodedContent(form.Fields));
            Assert.True(enrolled.StatusCode is HttpStatusCode.OK or HttpStatusCode.Found, "OTP enrollment failed.");

            // A new cookie jar forces a real OTP authentication after enrollment, rather than counting enrollment as proof.
            using var browser = Browser();
            using var otpChallenge = await PasswordLoginAsync(browser, username, KeycloakSecurityLiveFixture.Password);
            Assert.False(HasCode(otpChallenge));
            var otpForm = Form(await otpChallenge.Content.ReadAsStringAsync());
            Assert.True(otpForm.Fields.ContainsKey("otp"), "An enrolled user did not receive the OTP authentication form.");
            // OTP reuse is disabled. The configured one-step look-ahead accepts the next interval.
            otpForm.Fields["otp"] = Totp(secret, 1);
            using var completed = await FollowIssuerRedirectsAsync(browser,
                await browser.PostAsync(otpForm.Action, new FormUrlEncodedContent(otpForm.Fields)));
            Assert.True(HasCode(completed), "Valid OTP did not complete authorization.");
            var code = QueryValue(completed.Headers.Location!.Query, "code");
            using var tokenResponse = await browser.PostAsync(fixture.BaseUrl + "/realms/govcloud/protocol/openid-connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = "govcloud-web",
                ["client_secret"] = KeycloakSecurityLiveFixture.WebSecret,
                ["redirect_uri"] = Callback,
                ["code"] = code,
                ["code_verifier"] = _verifiers[browser],
            }));
            Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
            var accessToken = JsonNode.Parse(await tokenResponse.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
            var keys = new JsonWebKeySet(await browser.GetStringAsync(fixture.BaseUrl + "/realms/govcloud/protocol/openid-connect/certs"));
            var validation = await new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateTokenAsync(accessToken, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = fixture.BaseUrl + "/realms/govcloud",
                ValidateAudience = true,
                ValidAudience = "govcloud-api",
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                RequireSignedTokens = true,
                IssuerSigningKeys = keys.GetSigningKeys(),
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            });
            Assert.True(validation.IsValid, "The real issuer-signed access token failed validation.");
            Assert.Equal(userId, validation.ClaimsIdentity.FindFirst("sub")?.Value);
            var amrValues = validation.ClaimsIdentity.FindAll("amr").Select(claim => claim.Value).ToArray();
            Assert.True(MfaTokenEvidence.HasPasswordAndOtp(new ClaimsPrincipal(validation.ClaimsIdentity)),
                $"Signed AMR did not attest both password and OTP. AMR values: [{string.Join(",", amrValues)}].");
        }

        await GrantAdminRolesAsync(admin, "view-events");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIdentityModule(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Primary"] = "Host=127.0.0.1;Database=unused;Username=unused;Password=unused",
            ["Identity:KeycloakAdmin:Enabled"] = "true",
            ["Identity:KeycloakAdmin:BaseUrl"] = fixture.BaseUrl,
            ["Identity:KeycloakAdmin:Realm"] = "govcloud",
            ["Identity:KeycloakAdmin:ClientId"] = "govcloud-identity-admin",
            ["Identity:KeycloakAdmin:ClientSecret"] = KeycloakSecurityLiveFixture.AdminSecret,
        }).Build());
        services.AddHttpClient(nameof(IKeycloakSecurityEventSource))
            .ConfigurePrimaryHttpMessageHandler(() => fixture.CreatePinnedHandler(useCookies: false));
        services.AddHttpClient(nameof(IKeycloakSessionRevoker))
            .ConfigurePrimaryHttpMessageHandler(() => fixture.CreatePinnedHandler(useCookies: false));
        services.AddHttpClient("KeycloakAccountLifecycle")
            .ConfigurePrimaryHttpMessageHandler(() => fixture.CreatePinnedHandler(useCookies: false));
        await using var provider = services.BuildServiceProvider();
        var source = provider.GetRequiredService<IKeycloakSecurityEventSource>();
        var events = await source.ReadAsync(new("govcloud", started, DateTimeOffset.UtcNow.AddSeconds(1).ToUnixTimeMilliseconds(), 0), CancellationToken.None);
        Assert.Contains(events, item => item.Type == "LOGIN_ERROR");

        await GrantAdminRolesAsync(admin, "manage-users");
        Assert.NotEmpty(JsonNode.Parse(await admin.GetStringAsync($"/admin/realms/govcloud/users/{userId}/sessions"))!.AsArray());
        var accounts = provider.GetRequiredService<IIdentityProviderAccounts>();
        var admission = provider.GetRequiredService<IIdentitySessionAdmission>();
        var session = Assert.Single(await accounts.SessionsAsync(userId, CancellationToken.None));
        Assert.True(await admission.IsActiveAsync(userId, session.Id, CancellationToken.None));
        await provider.GetRequiredService<IKeycloakSessionRevoker>().RevokeAllSessionsAsync(userId, CancellationToken.None);
        Assert.Empty(JsonNode.Parse(await admin.GetStringAsync($"/admin/realms/govcloud/users/{userId}/sessions"))!.AsArray());
        Assert.False(await admission.IsActiveAsync(userId, session.Id, CancellationToken.None));

        var createdSubject = await accounts.CreateDisabledAsync("cv1-" + Guid.NewGuid().ToString("N"), "cv1-" + Guid.NewGuid().ToString("N") + "@example.test", CancellationToken.None);
        var newUser = JsonNode.Parse(await admin.GetStringAsync($"/admin/realms/govcloud/users/{createdSubject}"))!;
        Assert.False(newUser["enabled"]!.GetValue<bool>());
        Assert.False(await admission.IsActiveAsync(createdSubject, session.Id, CancellationToken.None));
        Assert.Contains(newUser["requiredActions"]!.AsArray(), item => item!.GetValue<string>() == "CONFIGURE_TOTP");
        await accounts.EnableAndRevokeAsync(createdSubject, CancellationToken.None);
        Assert.True(JsonNode.Parse(await admin.GetStringAsync($"/admin/realms/govcloud/users/{createdSubject}"))!["enabled"]!.GetValue<bool>());
        Assert.Empty(await accounts.SessionsAsync(createdSubject, CancellationToken.None));
    }

    private readonly Dictionary<HttpClient, string> _verifiers = [];

    [Fact]
    public async Task Actual_recovery_email_changes_password_and_rejects_tampered_replayed_and_expired_actions()
    {
        using var admin = await fixture.AdminAsync();
        using (var configure = await admin.PutAsync("/admin/realms/govcloud", Json(new JsonObject
        {
            ["smtpServer"] = new JsonObject { ["host"] = "isolated-mail", ["port"] = "1025", ["from"] = "identity@example.test", ["ssl"] = "false", ["starttls"] = "false", ["auth"] = "false" },
        }))) Assert.Equal(HttpStatusCode.NoContent, configure.StatusCode);
        var username = "recovery-" + Guid.NewGuid().ToString("N");
        string userId;
        using (var create = await admin.PostAsync("/admin/realms/govcloud/users", Json(new JsonObject
        {
            ["username"] = username,
            ["email"] = username + "@example.test",
            ["emailVerified"] = true,
            ["firstName"] = "Recovery",
            ["lastName"] = "Test",
            ["enabled"] = true,
            ["credentials"] = new JsonArray(new JsonObject { ["type"] = "password", ["value"] = KeycloakSecurityLiveFixture.Password, ["temporary"] = false }),
        })))
        {
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            userId = create.Headers.Location!.Segments[^1];
        }
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIdentityModule(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Primary"] = "Host=127.0.0.1;Database=unused;Username=unused;Password=unused",
            ["Identity:KeycloakAdmin:Enabled"] = "true",
            ["Identity:KeycloakAdmin:BaseUrl"] = fixture.BaseUrl,
            ["Identity:KeycloakAdmin:Realm"] = "govcloud",
            ["Identity:KeycloakAdmin:ClientId"] = "govcloud-identity-admin",
            ["Identity:KeycloakAdmin:ClientSecret"] = KeycloakSecurityLiveFixture.AdminSecret,
        }).Build());
        services.AddHttpClient("KeycloakAccountLifecycle").ConfigurePrimaryHttpMessageHandler(() => fixture.CreatePinnedHandler(false));
        await GrantAdminRolesAsync(admin, "manage-users");
        await using var provider = services.BuildServiceProvider();
        using var mail = new HttpClient { BaseAddress = new Uri(fixture.MailUrl) };
        await mail.DeleteAsync("/api/v1/messages");
        await provider.GetRequiredService<IIdentityProviderAccounts>().SendRecoveryAsync(userId, CancellationToken.None);
        var link = await RecoveryLinkAsync(mail, username + "@example.test");

        // Alter only the signed action token; user identity and redirect remain the real isolated issuer.
        var token = QueryValue(link.Query, "key");
        var parts = token.Split('.');
        var signature = parts[2].ToCharArray(); signature[0] = signature[0] == 'A' ? 'B' : 'A'; parts[2] = new string(signature);
        var tampered = new Uri(link.OriginalString.Replace(token, string.Join('.', parts), StringComparison.Ordinal));
        using (var browser = Browser())
        using (var rejected = await browser.GetAsync(tampered))
            Assert.False((await rejected.Content.ReadAsStringAsync()).Contains("password-new", StringComparison.Ordinal), "Tampered recovery action offered a credential form.");

        using (var browser = Browser())
        {
            using var open = await FollowIssuerRedirectsAsync(browser, await browser.GetAsync(link));
            var html = await open.Content.ReadAsStringAsync();
            if (!html.Contains("password-new", StringComparison.Ordinal))
            {
                var confirmation = Form(html);
                using var accepted = await FollowIssuerRedirectsAsync(browser, await browser.PostAsync(confirmation.Action, new FormUrlEncodedContent(confirmation.Fields)));
                html = await accepted.Content.ReadAsStringAsync();
            }
            Assert.True(html.Contains("password-new", StringComparison.Ordinal), "Recovery did not reach the password change form.");
            var form = Form(html);
            form.Fields["password-new"] = "Recovered-Password-456!";
            form.Fields["password-confirm"] = "Recovered-Password-456!";
            using var changed = await FollowIssuerRedirectsAsync(browser, await browser.PostAsync(form.Action, new FormUrlEncodedContent(form.Fields)));
            Assert.False((await changed.Content.ReadAsStringAsync()).Contains("password-new", StringComparison.Ordinal), "Password update was rejected.");
        }
        using (var browser = Browser())
        using (var replayed = await browser.GetAsync(link))
            Assert.False((await replayed.Content.ReadAsStringAsync()).Contains("password-new", StringComparison.Ordinal), "Consumed recovery action offered a credential form.");
        using (var browser = Browser())
        using (var oldPassword = await PasswordLoginAsync(browser, username, KeycloakSecurityLiveFixture.Password)) Assert.False(HasCode(oldPassword));
        using (var browser = Browser())
        using (var newPassword = await PasswordLoginAsync(browser, username, "Recovered-Password-456!")) Assert.True(HasCode(newPassword));

        await mail.DeleteAsync("/api/v1/messages");
        using (var send = await admin.PutAsync($"/admin/realms/govcloud/users/{userId}/execute-actions-email?lifespan=1", Json(new JsonArray("UPDATE_PASSWORD"))))
            Assert.Equal(HttpStatusCode.NoContent, send.StatusCode);
        var expiring = await RecoveryLinkAsync(mail, username + "@example.test");
        await Task.Delay(TimeSpan.FromSeconds(3));
        using (var browser = Browser())
        using (var expired = await browser.GetAsync(expiring))
            Assert.False((await expired.Content.ReadAsStringAsync()).Contains("password-new", StringComparison.Ordinal), "Expired recovery action offered a credential form.");
    }

    private async Task<Uri> RecoveryLinkAsync(HttpClient mail, string recipient)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var messages = JsonNode.Parse(await mail.GetStringAsync("/api/v1/messages"))!["messages"]!.AsArray();
            foreach (var message in messages)
            {
                var full = JsonNode.Parse(await mail.GetStringAsync("/api/v1/message/" + message!["ID"]!.GetValue<string>()))!;
                if (!full["To"]!.ToJsonString().Contains(recipient, StringComparison.Ordinal)) continue;
                var text = (full["Text"]?.GetValue<string>() ?? "") + " " + WebUtility.HtmlDecode(full["HTML"]?.GetValue<string>() ?? "");
                var match = Regex.Match(text, "https://[^\\s<>\\\"]+/login-actions/action-token\\?[^\\s<>\\\"]+", RegexOptions.None, TimeSpan.FromSeconds(1));
                Assert.True(match.Success, "Recovery email did not contain an action link.");
                return IssuerTarget(match.Value.TrimEnd('.'));
            }
            await Task.Delay(250);
        }
        throw new InvalidOperationException("The isolated SMTP server received no recovery email.");
    }

    private HttpClient Browser() => fixture.CreateClient();

    private async Task<HttpResponseMessage> PasswordLoginAsync(HttpClient browser, string username, string password)
    {
        var verifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        _verifiers[browser] = verifier;
        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var uri = fixture.BaseUrl + "/realms/govcloud/protocol/openid-connect/auth?client_id=govcloud-web&redirect_uri=" + Uri.EscapeDataString(Callback)
            + "&response_type=code&scope=openid&state=isolated&nonce=isolated&code_challenge_method=S256&code_challenge=" + challenge;
        using var start = await browser.GetAsync(uri);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var form = Form(await start.Content.ReadAsStringAsync());
        form.Fields["username"] = username;
        form.Fields["password"] = password;
        form.Fields["credentialId"] = string.Empty;
        form.Fields["login"] = "Sign In";
        return await FollowIssuerRedirectsAsync(browser,
            await browser.PostAsync(form.Action, new FormUrlEncodedContent(form.Fields)));
    }

    private async Task<HttpResponseMessage> FollowIssuerRedirectsAsync(HttpClient browser, HttpResponseMessage response)
    {
        for (var redirects = 0; redirects < 8 && !HasCode(response)
            && response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther; redirects++)
        {
            var location = response.Headers.Location;
            Assert.NotNull(location);
            var target = IssuerTarget(location.OriginalString);
            response.Dispose();
            response = await browser.GetAsync(target);
        }

        return response;
    }

    private Uri IssuerTarget(string path)
    {
        var origin = new Uri(fixture.BaseUrl);
        var target = new Uri(origin, path);
        Assert.True(target.Scheme == origin.Scheme && target.Host == origin.Host && target.Port == origin.Port,
            "An authentication target points outside the isolated issuer.");
        return target;
    }

    private (Uri Action, Dictionary<string, string> Fields) Form(string html)
    {
        var form = Regex.Match(html, "<form\\b[^>]*action=\"([^\"]+)\"[^>]*>([\\s\\S]*?)</form>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        Assert.True(form.Success, "A Keycloak authentication form was missing.");
        var action = IssuerTarget(WebUtility.HtmlDecode(form.Groups[1].Value));
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match input in Regex.Matches(form.Groups[2].Value, "<input\\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
        {
            var name = Attribute(input.Value, "name");
            if (!string.IsNullOrEmpty(name))
            {
                fields[name] = Attribute(input.Value, "value") ?? string.Empty;
            }
        }

        return (action, fields);
    }

    private static string? Attribute(string tag, string name)
    {
        var match = Regex.Match(tag, name + "=\"([^\"]*)\"", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }

    private static bool HasCode(HttpResponseMessage response) => response.Headers.Location is Uri location && location.IsAbsoluteUri && location.Query.Contains("code=", StringComparison.Ordinal);
    private static string QueryValue(string query, string name) => Uri.UnescapeDataString(query.TrimStart('?').Split('&').Single(pair => pair.StartsWith(name + "=", StringComparison.Ordinal))[(name.Length + 1)..]);
    private static StringContent Json(JsonNode node) => new(node.ToJsonString(), Encoding.UTF8, "application/json");

    private static string Totp(string base32, int intervalOffset = 0)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in base32.TrimEnd('=').ToUpperInvariant())
        {
            var value = alphabet.IndexOf(character);
            Assert.True(value >= 0, "OTP setup returned an invalid secret format.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)(buffer >> bits));
            }
        }

        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30) + intervalOffset);
        var hash = HMACSHA256.HashData(bytes.ToArray(), counter);
        var offset = hash[^1] & 15;
        var code = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7fffffff) % 1_000_000;
        return code.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task GrantAdminRolesAsync(HttpClient admin, params string[] roles)
    {
        var clients = JsonNode.Parse(await admin.GetStringAsync("/admin/realms/govcloud/clients?clientId=govcloud-identity-admin"))!;
        var client = clients[0]!["id"]!.GetValue<string>();
        var account = JsonNode.Parse(await admin.GetStringAsync($"/admin/realms/govcloud/clients/{client}/service-account-user"))!["id"]!.GetValue<string>();
        var management = JsonNode.Parse(await admin.GetStringAsync("/admin/realms/govcloud/clients?clientId=realm-management"))![0]!["id"]!.GetValue<string>();
        var mappings = new JsonArray();
        foreach (var role in roles)
        {
            mappings.Add(JsonNode.Parse(await admin.GetStringAsync($"/admin/realms/govcloud/clients/{management}/roles/{role}"))!);
        }
        using var grant = await admin.PostAsync($"/admin/realms/govcloud/users/{account}/role-mappings/clients/{management}", Json(mappings));
        Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);
    }
}
