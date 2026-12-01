using System.Text.Json;

namespace GovCloud.Modules.Identity.Tests;

public sealed class GovcloudRealmMfaTests
{
    [Fact]
    public void Realm_import_requires_attribute_otp_and_keeps_machine_non_interactive()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FindRealmFile()));
        var realm = document.RootElement;

        Assert.Equal("govcloud-browser", realm.GetProperty("browserFlow").GetString());
        Assert.Equal("totp", realm.GetProperty("otpPolicyType").GetString());
        Assert.Equal("HmacSHA256", realm.GetProperty("otpPolicyAlgorithm").GetString());
        Assert.Equal(6, realm.GetProperty("otpPolicyDigits").GetInt32());
        Assert.Equal(30, realm.GetProperty("otpPolicyPeriod").GetInt32());

        var flows = realm.GetProperty("authenticationFlows").EnumerateArray().ToDictionary(
            flow => flow.GetProperty("alias").GetString() ?? string.Empty,
            flow => flow);
        Assert.True(flows.ContainsKey("govcloud-browser"));
        Assert.True(flows.ContainsKey("govcloud-browser-forms"));
        Assert.True(flows.ContainsKey("govcloud-browser-conditional-otp"));
        Assert.Equal("govcloud-browser", flows["govcloud-browser"].GetProperty("id").GetString());
        Assert.True(flows["govcloud-browser"].GetProperty("topLevel").GetBoolean());
        Assert.False(flows["govcloud-browser-forms"].GetProperty("topLevel").GetBoolean());
        Assert.False(flows["govcloud-browser-conditional-otp"].GetProperty("topLevel").GetBoolean());

        AssertExecution(
            flows["govcloud-browser-forms"],
            flowAlias: "govcloud-browser-conditional-otp",
            requirement: "CONDITIONAL");
        AssertExecution(
            flows["govcloud-browser-forms"],
            authenticator: "auth-username-password-form",
            requirement: "REQUIRED",
            authenticatorConfig: "govcloud-password-amr");
        AssertExecution(
            flows["govcloud-browser-conditional-otp"],
            authenticator: "conditional-user-attribute",
            requirement: "REQUIRED",
            authenticatorConfig: "govcloud-mfa-attribute");
        AssertExecution(
            flows["govcloud-browser-conditional-otp"],
            authenticator: "auth-otp-form",
            requirement: "REQUIRED",
            authenticatorConfig: "govcloud-otp-amr");

        var amrConfigs = realm.GetProperty("authenticatorConfig").EnumerateArray().ToDictionary(item => item.GetProperty("alias").GetString()!);
        Assert.Equal("pwd", amrConfigs["govcloud-password-amr"].GetProperty("config").GetProperty("default.reference.value").GetString());
        Assert.Equal("otp", amrConfigs["govcloud-otp-amr"].GetProperty("config").GetProperty("default.reference.value").GetString());
        var apiScope = realm.GetProperty("clientScopes").EnumerateArray().Single(scope => scope.GetProperty("name").GetString() == "govcloud-api-audience");
        Assert.Contains(apiScope.GetProperty("protocolMappers").EnumerateArray(),
            mapper => mapper.GetProperty("protocolMapper").GetString() == "oidc-amr-mapper"
                && mapper.GetProperty("config").GetProperty("access.token.claim").GetString() == "true");

        var config = realm.GetProperty("authenticatorConfig").EnumerateArray().Single(item =>
            item.GetProperty("alias").GetString() == "govcloud-mfa-attribute");
        var values = config.GetProperty("config");
        Assert.Equal("govcloud.mfa", values.GetProperty("attribute_name").GetString());
        Assert.Equal("required", values.GetProperty("attribute_expected_value").GetString());
        Assert.Equal("false", values.GetProperty("include_group_attributes").GetString());
        Assert.Equal("false", values.GetProperty("not").GetString());
        Assert.Equal("false", values.GetProperty("regex").GetString());

        var clients = realm.GetProperty("clients").EnumerateArray().ToDictionary(
            client => client.GetProperty("clientId").GetString() ?? string.Empty,
            client => client);
        Assert.Equal(
            "govcloud-browser",
            clients["govcloud-web"].GetProperty("authenticationFlowBindingOverrides").GetProperty("browser").GetString());

        var machine = clients["govcloud-machine"];
        Assert.False(machine.GetProperty("standardFlowEnabled").GetBoolean());
        Assert.False(machine.GetProperty("implicitFlowEnabled").GetBoolean());
        Assert.False(machine.GetProperty("directAccessGrantsEnabled").GetBoolean());
        Assert.True(machine.GetProperty("serviceAccountsEnabled").GetBoolean());
        Assert.False(machine.TryGetProperty("authenticationFlowBindingOverrides", out _));

        Assert.Equal("true", realm.GetProperty("attributes").GetProperty("userProfileEnabled").GetString());
        var profileConfig = realm
            .GetProperty("components")
            .GetProperty("org.keycloak.userprofile.UserProfileProvider")[0]
            .GetProperty("config")
            .GetProperty("kc.user.profile.config")[0]
            .GetString();
        Assert.False(string.IsNullOrWhiteSpace(profileConfig));
        using var profile = JsonDocument.Parse(profileConfig);
        Assert.Equal("ADMIN_EDIT", profile.RootElement.GetProperty("unmanagedAttributePolicy").GetString());
        Assert.Contains(
            profile.RootElement.GetProperty("attributes").EnumerateArray(),
            attribute => attribute.GetProperty("name").GetString() == "govcloud.mfa");
    }

    [Fact]
    public void Every_referenced_client_scope_exists_and_standard_profile_claims_are_preserved()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FindRealmFile()));
        var realm = document.RootElement;
        var scopes = realm.GetProperty("clientScopes").EnumerateArray().ToDictionary(scope => scope.GetProperty("name").GetString()!);

        foreach (var client in realm.GetProperty("clients").EnumerateArray())
        {
            foreach (var reference in client.GetProperty("defaultClientScopes").EnumerateArray()
                .Concat(client.GetProperty("optionalClientScopes").EnumerateArray()))
            {
                Assert.True(scopes.ContainsKey(reference.GetString()!), $"Client '{client.GetProperty("clientId").GetString()}' references an undeclared scope.");
            }

            Assert.Contains(client.GetProperty("defaultClientScopes").EnumerateArray(), reference => reference.GetString() == "basic");
        }

        Assert.All(scopes.Values, scope => Assert.Equal("openid-connect", scope.GetProperty("protocol").GetString()));
        var profileMappers = scopes["profile"].GetProperty("protocolMappers").EnumerateArray().ToArray();
        Assert.Contains(profileMappers, mapper => mapper.GetProperty("protocolMapper").GetString() == "oidc-full-name-mapper");
        var profileClaims = profileMappers.Where(mapper => mapper.GetProperty("config").TryGetProperty("claim.name", out _))
            .Select(mapper => mapper.GetProperty("config").GetProperty("claim.name").GetString()).ToHashSet(StringComparer.Ordinal);
        Assert.Subset(profileClaims, new HashSet<string?>(StringComparer.Ordinal)
        {
            "family_name", "given_name", "middle_name", "nickname", "preferred_username", "profile", "picture",
            "website", "gender", "birthdate", "zoneinfo", "locale", "updated_at",
        });
        Assert.Contains(scopes["email"].GetProperty("protocolMappers").EnumerateArray(),
            mapper => mapper.GetProperty("config").GetProperty("claim.name").GetString() == "email");
        Assert.Contains(scopes["email"].GetProperty("protocolMappers").EnumerateArray(),
            mapper => mapper.GetProperty("config").GetProperty("claim.name").GetString() == "email_verified");
        Assert.Equal("oidc-allowed-origins-mapper", Assert.Single(scopes["web-origins"].GetProperty("protocolMappers").EnumerateArray()).GetProperty("protocolMapper").GetString());
        Assert.Equal("oidc-acr-mapper", Assert.Single(scopes["acr"].GetProperty("protocolMappers").EnumerateArray()).GetProperty("protocolMapper").GetString());
    }

    [Fact]
    public void Basic_scope_maps_the_real_subject_and_authentication_time()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FindRealmFile()));
        var basic = document.RootElement.GetProperty("clientScopes").EnumerateArray().Single(scope => scope.GetProperty("name").GetString() == "basic");
        Assert.Equal("false", basic.GetProperty("attributes").GetProperty("include.in.token.scope").GetString());
        var subject = FindMapper(basic, "oidc-sub-mapper").GetProperty("config");
        Assert.Equal("true", subject.GetProperty("access.token.claim").GetString());
        Assert.Equal("true", subject.GetProperty("introspection.token.claim").GetString());

        var authenticationTime = FindMapper(basic, "oidc-usersessionmodel-note-mapper").GetProperty("config");
        Assert.Equal("AUTH_TIME", authenticationTime.GetProperty("user.session.note").GetString());
        Assert.Equal("auth_time", authenticationTime.GetProperty("claim.name").GetString());
        Assert.Equal("long", authenticationTime.GetProperty("jsonType.label").GetString());
        Assert.Equal("true", authenticationTime.GetProperty("access.token.claim").GetString());
        Assert.Equal("true", authenticationTime.GetProperty("id.token.claim").GetString());
        Assert.Equal("true", authenticationTime.GetProperty("introspection.token.claim").GetString());
    }

    [Fact]
    public void Admin_scope_and_resolved_roles_are_limited_to_the_non_interactive_admin_client()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FindRealmFile()));
        var realm = document.RootElement;
        var clients = realm.GetProperty("clients").EnumerateArray().ToDictionary(client => client.GetProperty("clientId").GetString()!);
        var scopes = realm.GetProperty("clientScopes").EnumerateArray().ToDictionary(scope => scope.GetProperty("name").GetString()!);
        Assert.All(clients.Values, client => Assert.False(client.GetProperty("fullScopeAllowed").GetBoolean()));
        var admin = clients["govcloud-identity-admin"];
        Assert.True(admin.GetProperty("serviceAccountsEnabled").GetBoolean());
        Assert.False(admin.GetProperty("standardFlowEnabled").GetBoolean());
        Assert.False(admin.GetProperty("implicitFlowEnabled").GetBoolean());
        Assert.False(admin.GetProperty("directAccessGrantsEnabled").GetBoolean());
        Assert.Contains(admin.GetProperty("defaultClientScopes").EnumerateArray(), scope => scope.GetString() == "roles");
        Assert.Contains(admin.GetProperty("defaultClientScopes").EnumerateArray(), scope => scope.GetString() == "kc-admin-api");
        Assert.DoesNotContain(admin.GetProperty("defaultClientScopes").EnumerateArray(), scope => scope.GetString() == "govcloud-api-audience");
        foreach (var client in clients.Values.Where(client => client.GetProperty("clientId").GetString() != "govcloud-identity-admin"))
        {
            Assert.DoesNotContain(client.GetProperty("defaultClientScopes").EnumerateArray()
                .Concat(client.GetProperty("optionalClientScopes").EnumerateArray()), scope => scope.GetString() is "roles" or "kc-admin-api");
        }

        var managementScopes = Assert.Single(realm.GetProperty("clientScopeMappings").EnumerateObject());
        Assert.Equal("realm-management", managementScopes.Name);
        var adminMapping = Assert.Single(managementScopes.Value.EnumerateArray());
        Assert.Equal("govcloud-identity-admin", adminMapping.GetProperty("client").GetString());
        Assert.Equal(new[] { "manage-users", "view-events" }, adminMapping.GetProperty("roles").EnumerateArray()
            .Select(role => role.GetString()).OrderBy(role => role, StringComparer.Ordinal).ToArray());
        if (realm.TryGetProperty("users", out var users))
        {
            Assert.DoesNotContain(users.EnumerateArray(), user => user.TryGetProperty("serviceAccountClientId", out var client)
                && client.GetString() == "govcloud-identity-admin");
        }

        var roleScope = scopes["roles"];
        var realmRoles = FindMapper(roleScope, "oidc-usermodel-realm-role-mapper").GetProperty("config");
        var clientRoles = FindMapper(roleScope, "oidc-usermodel-client-role-mapper").GetProperty("config");
        Assert.Equal("realm_access.roles", realmRoles.GetProperty("claim.name").GetString());
        Assert.Equal("resource_access.${client_id}.roles", clientRoles.GetProperty("claim.name").GetString());
        foreach (var roleMapper in new[] { realmRoles, clientRoles })
        {
            Assert.Equal("true", roleMapper.GetProperty("multivalued").GetString());
            Assert.Equal("true", roleMapper.GetProperty("access.token.claim").GetString());
            Assert.Equal("false", roleMapper.GetProperty("id.token.claim").GetString());
            Assert.Equal("true", roleMapper.GetProperty("introspection.token.claim").GetString());
        }

        Assert.Equal("true", FindMapper(roleScope, "oidc-audience-resolve-mapper").GetProperty("config").GetProperty("access.token.claim").GetString());
        var adminScope = scopes["kc-admin-api"];
        Assert.Equal("true", adminScope.GetProperty("attributes").GetProperty("include.in.token.scope").GetString());
        var audience = FindMapper(adminScope, "oidc-admin-api-audience-mapper").GetProperty("config");
        Assert.Equal("true", audience.GetProperty("access.token.claim").GetString());
        Assert.Equal("true", audience.GetProperty("introspection.token.claim").GetString());
        Assert.Equal("true", audience.GetProperty("lightweight.claim").GetString());
        Assert.False(audience.TryGetProperty("included.custom.audience", out _));
    }

    private static JsonElement FindMapper(JsonElement scope, string provider) =>
        scope.GetProperty("protocolMappers").EnumerateArray().Single(mapper => mapper.GetProperty("protocolMapper").GetString() == provider);

    private static void AssertExecution(
        JsonElement flow,
        string requirement,
        string? authenticator = null,
        string? flowAlias = null,
        string? authenticatorConfig = null)
    {
        var match = flow.GetProperty("authenticationExecutions").EnumerateArray().Single(execution =>
            (authenticator is null || execution.TryGetProperty("authenticator", out var name) && name.GetString() == authenticator)
            && (flowAlias is null || execution.TryGetProperty("flowAlias", out var alias) && alias.GetString() == flowAlias));
        Assert.Equal(requirement, match.GetProperty("requirement").GetString());
        if (authenticatorConfig is not null)
        {
            Assert.Equal(authenticatorConfig, match.GetProperty("authenticatorConfig").GetString());
        }
    }

    private static string FindRealmFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "deploy", "compose", "keycloak", "import", "govcloud-realm.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("govcloud-realm.json was not found from the test output directory.");
    }
}
