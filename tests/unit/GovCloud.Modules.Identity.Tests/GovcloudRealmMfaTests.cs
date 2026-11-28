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
            requirement: "REQUIRED");
        AssertExecution(
            flows["govcloud-browser-conditional-otp"],
            authenticator: "conditional-user-attribute",
            requirement: "REQUIRED",
            authenticatorConfig: "govcloud-mfa-attribute");
        AssertExecution(
            flows["govcloud-browser-conditional-otp"],
            authenticator: "auth-otp-form",
            requirement: "REQUIRED");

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
