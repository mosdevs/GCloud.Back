using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Tests;

public sealed class MfaRequirementTests
{
    public static IEnumerable<object[]> RequiredRoles() =>
        MfaRequirement.ApproverRoleCodes
            .Concat(MfaRequirement.ExternalRoleCodes)
            .Select(code => new object[] { code });

    [Fact]
    public void Approver_roles_match_plan_stage_5_until_bpmn()
    {
        Assert.Equal(
            [
                WellKnownRoleCodes.SubprojectManager,
                WellKnownRoleCodes.ProgramManager,
                WellKnownRoleCodes.Supervisor,
                WellKnownRoleCodes.ContractOwner,
                WellKnownRoleCodes.SteeringCommitteeMember,
            ],
            MfaRequirement.ApproverRoleCodes);
        Assert.Equal(5, MfaRequirement.ApproverRoleCodes.Count);
    }

    [Fact]
    public void External_roles_are_contractor_and_beneficiary()
    {
        Assert.Equal(
            [
                WellKnownRoleCodes.ContractorUser,
                WellKnownRoleCodes.BeneficiaryRepresentative,
            ],
            MfaRequirement.ExternalRoleCodes);
    }

    [Theory]
    [MemberData(nameof(RequiredRoles))]
    public void Role_requires_mfa(string roleCode)
    {
        Assert.True(MfaRequirement.RoleRequiresMfa(roleCode));
    }

    [Theory]
    [InlineData(WellKnownRoleCodes.SystemAdministrator)]
    [InlineData(WellKnownRoleCodes.Auditor)]
    [InlineData(WellKnownRoleCodes.MachineAccount)]
    [InlineData(WellKnownRoleCodes.ProjectControlPlanning)]
    [InlineData(WellKnownRoleCodes.ProjectControlSecurity)]
    [InlineData("")]
    [InlineData(" ")]
    public void Role_does_not_require_mfa_outside_the_sec01_list(string roleCode)
    {
        Assert.False(MfaRequirement.RoleRequiresMfa(roleCode));
    }

    [Fact]
    public void Machine_kind_never_requires_mfa_even_with_approver_codes()
    {
        Assert.False(MfaRequirement.AccountRequiresMfa(AccountKind.Machine, MfaRequirement.ApproverRoleCodes));
        Assert.False(MfaRequirement.AccountRequiresMfa(AccountKind.Machine, MfaRequirement.ExternalRoleCodes));
    }

    [Fact]
    public void Human_requires_mfa_when_any_assigned_role_does()
    {
        Assert.True(MfaRequirement.AccountRequiresMfa(AccountKind.Human, [WellKnownRoleCodes.ContractorUser]));
        Assert.True(MfaRequirement.AccountRequiresMfa(
            AccountKind.Human,
            [WellKnownRoleCodes.Auditor, WellKnownRoleCodes.Supervisor]));
        Assert.False(MfaRequirement.AccountRequiresMfa(AccountKind.Human, [WellKnownRoleCodes.SystemAdministrator]));
        Assert.False(MfaRequirement.AccountRequiresMfa(AccountKind.Human, []));
    }

}
