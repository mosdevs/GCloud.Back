using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class Usr01RoleScopeTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000aa");
    private static readonly Guid SubprojectA = Guid.Parse("019a0000-0000-7000-8000-0000000000a1");
    private static readonly Guid SubprojectB = Guid.Parse("019a0000-0000-7000-8000-0000000000a2");
    private static readonly Guid ContractX = Guid.Parse("019a0000-0000-7000-8000-0000000000c3");
    private static readonly Guid ProgramId = Guid.Parse("019a0000-0000-7000-8000-0000000000ff");

    private static readonly DetailRef[] Universe =
    [
        new(ScopeKind.Subproject, SubprojectA),
        new(ScopeKind.Subproject, SubprojectB),
        new(ScopeKind.Contract, ContractX),
        new(ScopeKind.Program, ProgramId),
    ];

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void USR01_user_with_two_roles_on_two_subprojects_keeps_scopes_separate()
    {
        var manager = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;
        var expert = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.ProjectControlPlanning,
            "کارشناس کنترل پروژه — برنامه‌ریزی",
            requiresExplicitScope: true,
            [ScopeKind.Subproject, ScopeKind.Contract]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-dual",
            keycloakSubjectId: "kc-dual-1",
            displayName: "کاربر دو محدوده").Value;

        Assert.True(user.AssignRole(_clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
        Assert.True(user.AssignRole(_clock, ActorId, expert, ScopeKind.Subproject, [SubprojectB]).IsSuccess);

        Assert.Equal([SubprojectA], user.ScopeIdsFor(WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject));
        Assert.Equal([SubprojectB], user.ScopeIdsFor(WellKnownRoleCodes.ProjectControlPlanning, ScopeKind.Subproject));
        Assert.Equal(
            [new DetailRef(ScopeKind.Subproject, SubprojectA)],
            DetailedScope.Visible(ScopeKind.Subproject, [SubprojectA], Universe));
        Assert.Equal(
            [new DetailRef(ScopeKind.Subproject, SubprojectB)],
            DetailedScope.Visible(ScopeKind.Subproject, [SubprojectB], Universe));

        var view = UserAccountMapper.ToView(user);
        Assert.Equal(2, view.Assignments.Count);
    }

    [Fact]
    public void USR01_starred_role_with_empty_scope_grants_no_detailed_data()
    {
        var contractor = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.ContractorUser,
            "کاربر پیمانکار",
            requiresExplicitScope: true,
            [ScopeKind.Contract]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-empty-scope",
            keycloakSubjectId: "kc-empty-1",
            displayName: "پیمانکار بدون محدوده").Value;

        var assign = user.AssignRole(_clock, ActorId, contractor, ScopeKind.Contract, []);
        Assert.True(assign.IsSuccess);

        var assignment = Assert.Single(user.Assignments);
        Assert.True(assignment.RequiresExplicitScope);
        Assert.Empty(assignment.ScopeIds);
        Assert.False(assignment.GrantsDetailedDataAccess);
        Assert.Empty(DetailedScope.Visible(ScopeKind.Contract, assignment.ScopeIds, Universe));
        Assert.NotEqual(Universe.Length, DetailedScope.Visible(ScopeKind.Contract, assignment.ScopeIds, Universe).Count);
    }

    [Fact]
    public void Empty_target_set_never_returns_the_full_universe()
    {
        Assert.Empty(DetailedScope.Visible(ScopeKind.Subproject, [], Universe));
        Assert.Empty(DetailedScope.Visible(ScopeKind.Program, [], Universe));
        Assert.Empty(DetailedScope.Visible(ScopeKind.Contract, [], Universe));
    }

    [Fact]
    public void Program_role_rejects_empty_scope_set()
    {
        var steering = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SteeringCommitteeMember,
            "عضو کمیته راهبری",
            requiresExplicitScope: false,
            [ScopeKind.Program]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-program",
            keycloakSubjectId: "kc-program-1",
            displayName: "عضو کمیته").Value;

        var empty = user.AssignRole(_clock, ActorId, steering, ScopeKind.Program, []);
        Assert.True(empty.IsFailure);
        Assert.Equal(IdentityErrors.ProgramScopeRequiredCode, empty.Error.Code);

        Assert.True(user.AssignRole(_clock, ActorId, steering, ScopeKind.Program, [ProgramId]).IsSuccess);
        Assert.Equal(
            [new DetailRef(ScopeKind.Program, ProgramId)],
            DetailedScope.Visible(ScopeKind.Program, [ProgramId], Universe));
    }

    [Fact]
    public void Starred_role_rejects_program_scope_kind()
    {
        var manager = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-bad-kind",
            keycloakSubjectId: "kc-bad-1",
            displayName: "نامعتبر").Value;

        var result = user.AssignRole(_clock, ActorId, manager, ScopeKind.Program, [ProgramId]);
        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.InvalidScopeKindForRoleCode, result.Error.Code);
    }

    [Fact]
    public void Supervisor_is_program_role_and_rejects_subproject_kind()
    {
        var supervisor = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.Supervisor,
            "ناظر",
            requiresExplicitScope: false,
            [ScopeKind.Program]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-supervisor",
            keycloakSubjectId: "kc-sup-1",
            displayName: "ناظر").Value;

        var result = user.AssignRole(_clock, ActorId, supervisor, ScopeKind.Subproject, [SubprojectA]);
        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.InvalidScopeKindForRoleCode, result.Error.Code);
    }

    [Fact]
    public void Second_assignment_of_same_role_is_rejected()
    {
        var manager = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-dup",
            keycloakSubjectId: "kc-dup-1",
            displayName: "تکراری").Value;

        Assert.True(user.AssignRole(_clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
        var second = user.AssignRole(_clock, ActorId, manager, ScopeKind.Subproject, [SubprojectB]);
        Assert.True(second.IsFailure);
        Assert.Equal(IdentityErrors.DuplicateRoleAssignmentCode, second.Error.Code);
        Assert.Equal([SubprojectA], user.ScopeIdsFor(WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject));
    }

    [Fact]
    public void Initial_catalog_scope_flags_match_matrix_rules()
    {
        var catalog = RoleCatalog.CreateDefaults(_clock, ActorId);
        Assert.True(catalog.IsSuccess);
        Assert.Equal(RoleCatalog.Defaults.Count, catalog.Value.Count);

        foreach (var (code, _, requiresExplicitScope, allowed) in RoleCatalog.Defaults)
        {
            var role = Assert.Single(catalog.Value, item => item.Code == code);
            Assert.Equal(requiresExplicitScope, role.RequiresExplicitScope);
            Assert.Equal(allowed.OrderBy(kind => kind), role.AllowedScopeKinds.OrderBy(kind => kind));
        }
    }
}
