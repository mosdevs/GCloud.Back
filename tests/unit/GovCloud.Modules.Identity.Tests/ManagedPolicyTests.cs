using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class ManagedPolicyTests
{
    private static readonly Guid Program = Guid.NewGuid();
    private static readonly Guid Subproject = Guid.NewGuid();
    private readonly AuthorizationDecisionService _decisions = new();
    private static AuthorizationResource Resource => new(AuthorizationResourceType.PlanProgress, Guid.NewGuid(), Program, Subproject);

    [Fact]
    public void Stored_custom_grant_is_effective_and_removal_denies_the_next_snapshot_without_rebuild()
    {
        var subject = Subject("custom-reviewer") with { PolicyGrants = [Grant("custom-reviewer")] };
        Assert.True(_decisions.Authorize(subject, AuthorizationAction.View, Resource).IsAllowed);
        Assert.False(_decisions.Authorize(subject with { PolicyGrants = [] }, AuthorizationAction.View, Resource).IsAllowed);
        Assert.False(_decisions.Authorize(subject with { PolicyGrants = [Grant("custom-reviewer") with { OwnerProgramId = null }] }, AuthorizationAction.View, Resource).IsAllowed);
        Assert.False(_decisions.Authorize(subject, AuthorizationAction.View, Resource with { ProgramId = Guid.NewGuid() }).IsAllowed);
        Assert.False(_decisions.Authorize(subject, AuthorizationAction.View, Resource with { SubprojectId = Guid.NewGuid() }).IsAllowed);
    }

    [Fact]
    public void Missing_or_duplicate_policy_denies_even_a_builtin_role()
    {
        var subject = Subject(WellKnownRoleCodes.ProjectControlPlanning);
        Assert.False(_decisions.Authorize(subject, AuthorizationAction.View, Resource).IsAllowed);
        var grant = Grant(WellKnownRoleCodes.ProjectControlPlanning);
        Assert.False(_decisions.Authorize(subject with { PolicyGrants = [grant, grant] }, AuthorizationAction.View, Resource).IsAllowed);
    }

    [Fact]
    public void Sensitive_custom_grant_requires_mfa_and_special_account_cannot_escape_via_custom_role()
    {
        var subject = Subject("custom-reviewer") with
        {
            PolicyGrants = [Grant("custom-reviewer") with { Action = AuthorizationAction.Approve }],
        };
        Assert.False(_decisions.Authorize(subject, AuthorizationAction.Approve, Resource).IsAllowed);
        Assert.True(_decisions.Authorize(subject with { MfaSatisfied = true }, AuthorizationAction.Approve, Resource).IsAllowed);
        foreach (var special in new[] { WellKnownRoleCodes.Auditor, WellKnownRoleCodes.SystemAdministrator, WellKnownRoleCodes.MachineAccount, WellKnownRoleCodes.ContractorUser })
        {
            var protectedSubject = subject with
            {
                MfaSatisfied = true,
                Assignments = [.. subject.Assignments, Subject(special).Assignments[0]],
            };
            Assert.False(_decisions.Authorize(protectedSubject, AuthorizationAction.Approve, Resource).IsAllowed);
            Assert.Empty(AuthorizationRlsScopes.ForProjectResource(protectedSubject, _decisions, AuthorizationResourceType.PlanProgress).Subprojects);
        }
    }

    [Fact]
    public void Delegation_ceiling_rejects_management_own_result_duplicates_unknown_and_unseeded_confidential_export()
    {
        Assert.True(PolicyDelegation.RulesAllowed([new(AuthorizationResourceType.PlanProgress, AuthorizationAction.View)]));
        Assert.False(PolicyDelegation.RulesAllowed([new(AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.ManageAccounts)]));
        Assert.False(PolicyDelegation.RulesAllowed([new(AuthorizationResourceType.ContractorEvaluation, AuthorizationAction.View, true)]));
        Assert.False(PolicyDelegation.RulesAllowed([new(AuthorizationResourceType.AuditLog, AuthorizationAction.ExportConfidential)]));
        Assert.False(PolicyDelegation.RulesAllowed([new((AuthorizationResourceType)999, AuthorizationAction.View)]));
        var rule = new PolicyRuleInput(AuthorizationResourceType.PlanProgress, AuthorizationAction.View);
        Assert.False(PolicyDelegation.RulesAllowed([rule, rule]));
        Assert.False(PolicyDelegation.RulesAllowed([null!]));
        Assert.False(PolicyDelegation.RulesAllowed([]));
    }

    [Fact]
    public void Administrator_requires_local_scoped_role_stored_management_policy_and_mfa()
    {
        var assignment = new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.SystemAdministrator,
            false, ScopeKindDto.Program, [Program], true);
        var subject = new AuthorizationSubject(Guid.NewGuid(), AccountKindDto.Human, true, [assignment])
        { PolicyGrants = [new(assignment.RoleCode, AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.ManageAccounts, false, false)] };
        Assert.False(IdentityAdministration.IsAdministrator(subject, Program));
        Assert.True(IdentityAdministration.IsAdministrator(subject with { MfaSatisfied = true }, Program));
        Assert.False(IdentityAdministration.IsAdministrator(subject with { MfaSatisfied = true }, Guid.NewGuid()));
        Assert.False(IdentityAdministration.IsAdministrator(subject with { MfaSatisfied = true, PolicyGrants = [] }, Program));
    }

    [Fact]
    public void Role_name_change_preserves_stable_code_and_owner_and_version()
    {
        var clock = new FixedClock();
        var role = RoleDefinition.Create(clock, Guid.NewGuid(), "custom-role", "نقش", true, [ScopeKind.Subproject]).Value;
        Assert.True(role.SetOwnerProgram(Program).IsSuccess);
        var id = role.Id;
        Assert.True(role.RenameDisplay("نام تازه").IsSuccess);
        role.Revise(false);
        Assert.Equal(id, role.Id);
        Assert.Equal("custom-role", role.Code);
        Assert.Equal(Program, role.OwnerProgramId);
        Assert.Equal(2, role.Version);
        Assert.False(role.IsActive);
        Assert.True(role.RenameBusinessCode("changed").IsFailure);
        Assert.True(role.SetOwnerProgram(Guid.NewGuid()).IsFailure);
    }

    private static AuthorizationPolicyGrant Grant(string role) => new(role, AuthorizationResourceType.PlanProgress,
        AuthorizationAction.View, true, false, Program);
    private static AuthorizationSubject Subject(string role) => new(Guid.NewGuid(), AccountKindDto.Human, true,
        [new(Guid.NewGuid(), Guid.NewGuid(), role, true, ScopeKindDto.Subproject, [Subproject], true)]);
    private sealed class FixedClock : IClock { public Instant UtcNow => Instant.FromUnixTimeMilliseconds(1800000000000); }
}
