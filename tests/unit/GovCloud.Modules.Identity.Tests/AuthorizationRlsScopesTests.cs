using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Tests;

public sealed class AuthorizationRlsScopesTests
{
    [Fact]
    public void Inactive_auditor_and_unknown_roles_cannot_widen_database_program_scope()
    {
        var program = Guid.NewGuid();
        var auditor = Subject(WellKnownRoleCodes.Auditor, ScopeKindDto.Program, program);
        Assert.Empty(Scopes(auditor).Programs);
        Assert.Equal([program], Scopes(auditor with { AuditorMissionActive = true }).Programs);
        Assert.Empty(Scopes(Subject("unconfigured-role", ScopeKindDto.Program, program)).Programs);
    }

    [Fact]
    public void Program_subproject_and_contract_identifiers_remain_separate()
    {
        var program = Guid.NewGuid();
        var subproject = Guid.NewGuid();
        Assert.Equal([program], Scopes(Subject(WellKnownRoleCodes.ProgramManager, ScopeKindDto.Program, program)).Programs);
        Assert.Empty(Scopes(Subject(WellKnownRoleCodes.ProgramManager, ScopeKindDto.Program, program)).Subprojects);
        Assert.Equal([subproject], Scopes(Subject(WellKnownRoleCodes.ProjectControlPlanning, ScopeKindDto.Subproject, subproject)).Subprojects);
        var contract = Scopes(Subject(WellKnownRoleCodes.ProjectControlPlanning, ScopeKindDto.Contract, Guid.NewGuid()));
        Assert.Empty(contract.Subprojects);
        Assert.Empty(contract.Programs);
    }

    private static AuthorizationRlsScopes Scopes(AuthorizationSubject subject) =>
        AuthorizationRlsScopes.ForProjectResource(subject, new AuthorizationDecisionService(), AuthorizationResourceType.PlanProgress);

    private static AuthorizationSubject Subject(string role, ScopeKindDto kind, Guid scope) =>
        new(Guid.NewGuid(), AccountKindDto.Human, true,
            [new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, kind != ScopeKindDto.Program, kind, [scope], true)])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray() };
}
