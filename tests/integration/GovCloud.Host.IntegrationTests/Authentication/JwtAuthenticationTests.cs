using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using Microsoft.IdentityModel.Tokens;

namespace GovCloud.Host.IntegrationTests.Authentication;

public sealed class JwtAuthenticationTests(AuthenticationApiFactory factory)
    : IClassFixture<AuthenticationApiFactory>
{
    private const string ValidationRoute = "/api/v1/samples/validation";
    private const string ProbeRoute = "/api/v1/samples/current-user";

    public static IEnumerable<object[]> ProtectedRoles() =>
        GovCloud.Modules.Identity.Domain.MfaRequirement.ApproverRoleCodes
            .Concat(GovCloud.Modules.Identity.Domain.MfaRequirement.ExternalRoleCodes)
            .SelectMany(role => new[] { new object[] { role, false }, new object[] { role, true } });

    [Theory]
    [MemberData(nameof(ProtectedRoles))]
    public async Task Every_protected_local_role_rejects_password_only_tokens_and_accepts_verified_otp(string role, bool otp)
    {
        var subject = $"mfa-{Guid.NewGuid():N}";
        SeedActive(subject, "عامل دوم", role);
        var claims = otp
            ? new[] { new Claim("amr", "pwd"), new Claim("amr", "otp") }
            : new[] { new Claim("amr", "pwd"), new Claim("acr", "2"), new Claim("govcloud.mfa", "required") };
        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Get, ProbeRoute, factory.Keys.Mint(subject, extraClaims: claims));
        using var response = await client.SendAsync(request);
        Assert.Equal(otp ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Missing_authorization_returns_persian_401()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(ValidationRoute, new { name = "نمونه" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertPersianUnauthorized(body);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.DoesNotContain("error_description", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("error_description", response.Headers.WwwAuthenticate.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("wrong-key")]
    [InlineData("expired")]
    [InlineData("wrong-issuer")]
    [InlineData("wrong-audience")]
    [InlineData("long-subject")]
    public async Task Invalid_token_returns_401_without_leaking_details(string mode)
    {
        var subject = $"subj-{mode}-{Guid.NewGuid():N}";
        SeedActive(subject, "از-پایگاه", WellKnownRoleCodes.Auditor);
        var token = mode switch
        {
            "wrong-key" => MintWithForeignKey(subject),
            "expired" => factory.Keys.Mint(subject, expires: DateTime.UtcNow.AddMinutes(-10)),
            "wrong-issuer" => factory.Keys.Mint(subject, issuer: "https://evil.example/realms/govcloud"),
            "wrong-audience" => factory.Keys.Mint(subject, audience: "other-api"),
            "long-subject" => factory.Keys.Mint(new string('x', 129)),
            _ => throw new InvalidOperationException(mode),
        };

        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, ValidationRoute, token);
        request.Content = JsonContent.Create(new { name = "نمونه" });
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertPersianUnauthorized(body);
        Assert.Contains("invalid_token", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(subject, body, StringComparison.Ordinal);
        Assert.DoesNotContain("RS256", body, StringComparison.Ordinal);
        Assert.DoesNotContain("error_description", response.Headers.WwwAuthenticate.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Missing_local_account_returns_same_401_as_disabled()
    {
        var missingSubject = $"missing-{Guid.NewGuid():N}";
        var disabledSubject = $"disabled-{Guid.NewGuid():N}";
        factory.Accounts.Set(disabledSubject, LocalAccountLookup.Disabled());

        var missingBody = await PostAuthorizedAsync(missingSubject, factory.Keys.Mint(missingSubject));
        var disabledBody = await PostAuthorizedAsync(disabledSubject, factory.Keys.Mint(disabledSubject));

        Assert.Equal(missingBody.StatusCode, disabledBody.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, missingBody.StatusCode);
        AssertPersianUnauthorized(missingBody.Body);
        AssertPersianUnauthorized(disabledBody.Body);
        Assert.DoesNotContain("Disabled", missingBody.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Disabled", disabledBody.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(missingSubject, missingBody.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(disabledSubject, disabledBody.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task USR03_still_valid_jwt_is_rejected_when_local_account_is_disabled()
    {
        var subject = $"usr03-{Guid.NewGuid():N}";
        factory.Accounts.Set(subject, LocalAccountLookup.Disabled());

        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, ValidationRoute, factory.Keys.Mint(subject));
        request.Content = JsonContent.Create(new { name = "نمونه" });
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertPersianUnauthorized(body);
        Assert.Contains("invalid_token", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(subject, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Disabled", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Query_exception_returns_401_without_sentinel()
    {
        var subject = $"throw-{Guid.NewGuid():N}";
        const string sentinel = "Npgsql-SENTINEL-42";
        factory.Accounts.ThrowOnceOnFind(new InvalidOperationException(sentinel));

        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, ValidationRoute, factory.Keys.Mint(subject));
        request.Content = JsonContent.Create(new { name = "نمونه" });
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertPersianUnauthorized(body);
        Assert.DoesNotContain(sentinel, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Active_account_uses_database_roles_not_token_roles()
    {
        var subject = $"active-{Guid.NewGuid():N}";
        var accountId = Guid.Parse("019a0000-0000-7000-8000-0000000000d1");
        SeedActive(
            subject,
            "از-پایگاه",
            WellKnownRoleCodes.Auditor,
            accountId,
            AccountKindDto.Human);

        var token = factory.Keys.Mint(
            subject,
            extraClaims:
            [
                new Claim("preferred_username", "token-name"),
                new Claim("roles", WellKnownRoleCodes.SystemAdministrator),
                new Claim("realm_access", """{"roles":["system_administrator"]}"""),
            ]);

        using var client = factory.CreateClient();
        using var validationRequest = CreateAuthorizedRequest(HttpMethod.Post, ValidationRoute, token);
        validationRequest.Content = JsonContent.Create(new { name = "نمونه" });
        using var validationResponse = await client.SendAsync(validationRequest);
        Assert.Equal(HttpStatusCode.NoContent, validationResponse.StatusCode);

        using var probeRequest = CreateAuthorizedRequest(HttpMethod.Get, ProbeRoute, token);
        using var probeResponse = await client.SendAsync(probeRequest);
        var body = await probeResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, probeResponse.StatusCode);

        using var document = JsonDocument.Parse(body);
        Assert.Equal("از-پایگاه", document.RootElement.GetProperty("displayName").GetString());
        Assert.Equal(accountId.ToString("D"), document.RootElement.GetProperty("userAccountId").GetString());
        Assert.Equal(
            [WellKnownRoleCodes.Auditor],
            document.RootElement.GetProperty("roleCodes").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Empty(document.RootElement.GetProperty("tokenRoleHints").EnumerateArray());
    }

    [Fact]
    public async Task Token_role_hints_are_copied_separately_from_business_roles()
    {
        var subject = $"hints-{Guid.NewGuid():N}";
        SeedActive(subject, "ممیز", WellKnownRoleCodes.Auditor);

        var token = factory.Keys.Mint(
            subject,
            extraClaims: [new Claim(GovCloudClaimTypes.TokenRoleHint, WellKnownRoleCodes.SystemAdministrator)]);

        using var client = factory.CreateClient();
        using var probeRequest = CreateAuthorizedRequest(HttpMethod.Get, ProbeRoute, token);
        using var probeResponse = await client.SendAsync(probeRequest);
        var body = await probeResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, probeResponse.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(
            [WellKnownRoleCodes.Auditor],
            document.RootElement.GetProperty("roleCodes").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Equal(
            [WellKnownRoleCodes.SystemAdministrator],
            document.RootElement.GetProperty("tokenRoleHints").EnumerateArray().Select(x => x.GetString()!).ToArray());
    }

    [Fact]
    public async Task Too_many_token_role_hints_are_dropped()
    {
        var subject = $"hint-overflow-{Guid.NewGuid():N}";
        SeedActive(subject, "ممیز", WellKnownRoleCodes.Auditor);

        var hints = Enumerable.Range(0, 9)
            .Select(i => new Claim(GovCloudClaimTypes.TokenRoleHint, $"hint-{i}"))
            .ToArray();
        var token = factory.Keys.Mint(subject, extraClaims: hints);

        using var client = factory.CreateClient();
        using var probeRequest = CreateAuthorizedRequest(HttpMethod.Get, ProbeRoute, token);
        using var probeResponse = await client.SendAsync(probeRequest);
        var body = await probeResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, probeResponse.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Empty(document.RootElement.GetProperty("tokenRoleHints").EnumerateArray());
    }

    [Fact]
    public async Task Active_account_with_zero_roles_is_authenticated()
    {
        var subject = $"zero-roles-{Guid.NewGuid():N}";
        factory.Accounts.Set(
            subject,
            LocalAccountLookup.Active(new AuthenticatedAccount(
                Guid.Parse("019a0000-0000-7000-8000-0000000000d2"),
                subject,
                "بدون نقش",
                AccountKindDto.Human,
                [])));

        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, ValidationRoute, factory.Keys.Mint(subject));
        request.Content = JsonContent.Create(new { name = "نمونه" });
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Health_live_ignores_garbage_authorization_header()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "garbage");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private void SeedActive(
        string subject,
        string displayName,
        string roleCode,
        Guid? accountId = null,
        AccountKindDto kind = AccountKindDto.Human)
    {
        factory.Accounts.Set(
            subject,
            LocalAccountLookup.Active(new AuthenticatedAccount(
                accountId ?? Guid.CreateVersion7(),
                subject,
                displayName,
                kind,
                [
                    new RoleAssignmentView(
                        Guid.CreateVersion7(),
                        Guid.CreateVersion7(),
                        roleCode,
                        RequiresExplicitScope: false,
                        ScopeKindDto.Program,
                        [Guid.CreateVersion7()],
                        GrantsDetailedDataAccess: false),
                ])));
    }

    private async Task<(HttpStatusCode StatusCode, string Body)> PostAuthorizedAsync(string subject, string token)
    {
        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, ValidationRoute, token);
        request.Content = JsonContent.Create(new { name = "نمونه" });
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, body);
    }

    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string route, string token)
    {
        var request = new HttpRequestMessage(method, route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private string MintWithForeignKey(string subject)
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "foreign" };
        return factory.Keys.Mint(
            subject,
            credentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
    }

    private static void AssertPersianUnauthorized(string body)
    {
        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        Assert.Equal("احراز هویت انجام نشده است", problem.GetProperty("title").GetString());
        Assert.Equal("برای ادامه باید وارد شوید.", problem.GetProperty("detail").GetString());
        Assert.Equal(401, problem.GetProperty("status").GetInt32());
    }
}

// Avoid unused WellKnownRoleCodes import confusion by aliasing domain constants through Contracts-facing strings.
file static class WellKnownRoleCodes
{
    public const string Auditor = "auditor";
    public const string SystemAdministrator = "system_administrator";
}
