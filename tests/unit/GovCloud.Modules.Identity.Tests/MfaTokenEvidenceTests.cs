using System.Security.Claims;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Tests;

public sealed class MfaTokenEvidenceTests
{
    public static IEnumerable<object[]> RequiredRoles() => MfaRequirement.ApproverRoleCodes.Concat(MfaRequirement.ExternalRoleCodes).Select(role => new object[] { role });

    [Theory]
    [MemberData(nameof(RequiredRoles))]
    public void Every_effective_protected_role_requires_mfa_even_for_legacy_account_metadata(string role)
    {
        var assignment = new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, false, ScopeKindDto.Program, [Guid.NewGuid()], true);
        var account = new AuthenticatedAccount(Guid.NewGuid(), "subject", "user", AccountKindDto.Human, [assignment]);
        Assert.True(MfaTokenEvidence.IsRequired(account));
        Assert.False(MfaTokenEvidence.IsRequired(account with { Kind = AccountKindDto.Machine }));
    }

    [Theory]
    [InlineData(WellKnownRoleCodes.SystemAdministrator)]
    [InlineData(WellKnownRoleCodes.ProjectControlPlanning)]
    [InlineData(WellKnownRoleCodes.Auditor)]
    public void Ordinary_internal_roles_remain_compatible(string role)
    {
        var assignment = new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, false, ScopeKindDto.Program, [Guid.NewGuid()], true);
        Assert.False(MfaTokenEvidence.IsRequired(new(Guid.NewGuid(), "subject", "user", AccountKindDto.Human, [assignment])));
    }

    [Fact]
    public void Flattened_and_json_amr_arrays_both_prove_actual_methods()
    {
        Assert.True(MfaTokenEvidence.HasPasswordAndOtp(Principal(new("amr", "pwd"), new("amr", "otp"))));
        Assert.True(MfaTokenEvidence.HasPasswordAndOtp(Principal(new Claim("amr", "[\"pwd\",\"otp\"]"))));
    }

    [Theory]
    [InlineData("pwd")]
    [InlineData("otp")]
    [InlineData("[\"pwd\"]")]
    [InlineData("[\"pwd\",null,\"otp\"]")]
    [InlineData("[\"pwd\",{\"otp\":true}]")]
    [InlineData("[\"pwd\",\"otp\"")]
    [InlineData("pwd otp")]
    [InlineData("[\"PWD\",\"OTP\"]")]
    public void Incomplete_or_malformed_evidence_is_rejected(string evidence) =>
        Assert.False(MfaTokenEvidence.HasPasswordAndOtp(Principal(new Claim("amr", evidence))));

    [Fact]
    public void Attributes_roles_or_acr_alone_are_never_mfa_evidence()
    {
        Assert.False(MfaTokenEvidence.HasPasswordAndOtp(Principal(new("acr", "2"), new("govcloud.mfa", "required"), new("roles", "otp"))));
        Assert.False(MfaTokenEvidence.HasPasswordAndOtp(null));
        Assert.False(MfaTokenEvidence.HasPasswordAndOtp(Principal(new Claim("amr", new string('x', 513)))));
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "validated-test-issuer"));
}
