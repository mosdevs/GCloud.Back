using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class AuthorizationDecisionTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-000000000061");
    private static readonly Guid ProgramA = Guid.Parse("019a0000-0000-7000-8000-0000000000a1");
    private static readonly Guid ProgramB = Guid.Parse("019a0000-0000-7000-8000-0000000000a2");
    private static readonly Guid SubprojectA = Guid.Parse("019a0000-0000-7000-8000-0000000000b1");
    private static readonly Guid SubprojectB = Guid.Parse("019a0000-0000-7000-8000-0000000000b2");
    private static readonly Guid ContractA = Guid.Parse("019a0000-0000-7000-8000-0000000000c1");
    private static readonly Guid ContractB = Guid.Parse("019a0000-0000-7000-8000-0000000000c2");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc)));
    private readonly AuthorizationDecisionService _decisions;
    private readonly Dictionary<string, RoleDefinition> _roles;
    private int _sequence;

    public AuthorizationDecisionTests()
    {
        _decisions = new AuthorizationDecisionService();
        var created = RoleCatalog.CreateDefaults(_clock, ActorId);
        Assert.True(created.IsSuccess);
        _roles = created.Value.ToDictionary(role => role.Code, StringComparer.Ordinal);
    }

    [Fact]
    public void Steering_can_view_the_strategic_dashboard_and_cannot_register_plan_progress()
    {
        var steering = Assign(AccountKind.Human, WellKnownRoleCodes.SteeringCommitteeMember, ScopeKind.Program, ProgramA);
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        AssertAllowed(steering, AuthorizationAction.View, Dashboard(ProgramA));
        AssertDenied(steering, AuthorizationAction.View, Dashboard(ProgramB));
        AssertAllowed(steering, AuthorizationAction.View, plan);
        AssertDenied(steering, AuthorizationAction.Register, plan);
        AssertDenied(steering, AuthorizationAction.Approve, plan);
        Assert.Contains(WellKnownRoleCodes.SteeringCommitteeMember, PermissionCatalog.WorkflowApproveRoleCodes);

        var change = new AuthorizationResource(AuthorizationResourceType.ChangeRequest, Guid.NewGuid(), ProgramId: ProgramA);
        AssertAllowed(steering, AuthorizationAction.Approve, change);
        AssertDenied(steering, AuthorizationAction.View, change);
    }

    [Fact]
    public void Program_manager_can_approve_plan_and_system_admin_cannot_approve_or_view_it()
    {
        var manager = Assign(AccountKind.Human, WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var admin = Assign(AccountKind.Human, WellKnownRoleCodes.SystemAdministrator, ScopeKind.Program, ProgramA);
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        AssertAllowed(manager, AuthorizationAction.Approve, plan);
        AssertDenied(manager, AuthorizationAction.Register, plan);
        AssertDenied(manager, AuthorizationAction.Export, plan);
        AssertDenied(manager, AuthorizationAction.ManageAccounts, Users(ProgramA));
        AssertAllowed(manager, AuthorizationAction.View, Users(ProgramA));

        AssertDenied(admin, AuthorizationAction.View, plan);
        foreach (var type in Enum.GetValues<AuthorizationResourceType>())
        {
            var resource = new AuthorizationResource(type, Guid.NewGuid(), ProgramA, SubprojectA, ContractA);
            AssertDenied(admin, AuthorizationAction.Approve, resource);
        }
    }

    [Fact]
    public void Subproject_manager_approves_plan_only_on_the_assigned_subproject()
    {
        var manager = Assign(AccountKind.Human, WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject, SubprojectA);
        var resourceId = Guid.NewGuid();
        var onA = new AuthorizationResource(
            AuthorizationResourceType.PlanProgress,
            resourceId,
            ProgramA,
            SubprojectA,
            ContractA);
        var onB = new AuthorizationResource(
            AuthorizationResourceType.PlanProgress,
            resourceId,
            ProgramA,
            SubprojectB,
            ContractB);

        AssertAllowed(manager, AuthorizationAction.Approve, onA);
        AssertDenied(manager, AuthorizationAction.Approve, onB);
        AssertDenied(manager, AuthorizationAction.Register, onA);

        var both = Assign(
            AccountKind.Human,
            WellKnownRoleCodes.SubprojectManager,
            ScopeKind.Subproject,
            SubprojectA,
            SubprojectB);
        AssertAllowed(both, AuthorizationAction.Approve, onA);
        AssertAllowed(both, AuthorizationAction.Approve, onB);
    }

    [Fact]
    public void Starred_expert_with_an_empty_scope_cannot_view_progress()
    {
        var expert = Assign(AccountKind.Human, WellKnownRoleCodes.ProjectControlPlanning, ScopeKind.Subproject);
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        Assert.Empty(expert.Assignments[0].ScopeIds);
        Assert.False(expert.Assignments[0].GrantsDetailedDataAccess);
        AssertDenied(expert, AuthorizationAction.View, plan);

        var poisoned = expert with
        {
            Assignments = [expert.Assignments[0] with { GrantsDetailedDataAccess = true }],
        };
        AssertDenied(poisoned, AuthorizationAction.View, plan);

        var assigned = Assign(AccountKind.Human, WellKnownRoleCodes.ProjectControlPlanning, ScopeKind.Subproject, SubprojectA);
        AssertAllowed(assigned, AuthorizationAction.View, plan);
        AssertAllowed(assigned, AuthorizationAction.Register, plan);
        AssertDenied(assigned, AuthorizationAction.Approve, plan);
        AssertDenied(assigned, AuthorizationAction.View, Plan(ProgramA, SubprojectB, ContractB));

        var onContract = Assign(AccountKind.Human, WellKnownRoleCodes.ProjectControlCost, ScopeKind.Contract, ContractA);
        AssertAllowed(onContract, AuthorizationAction.View, new AuthorizationResource(
            AuthorizationResourceType.PlanProgress,
            Guid.NewGuid(),
            ProgramId: ProgramA,
            ContractId: ContractA));
        AssertDenied(onContract, AuthorizationAction.View, new AuthorizationResource(
            AuthorizationResourceType.PlanProgress,
            Guid.NewGuid(),
            ProgramId: ProgramA,
            SubprojectId: SubprojectA));
    }

    [Fact]
    public void Supervisor_approves_plan_program_wide_without_a_subproject_star()
    {
        var supervisor = Assign(AccountKind.Human, WellKnownRoleCodes.Supervisor, ScopeKind.Program, ProgramA);
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        Assert.DoesNotContain(supervisor.Assignments[0].ScopeIds, id => id == SubprojectA);
        Assert.False(supervisor.Assignments[0].RequiresExplicitScope);
        AssertAllowed(supervisor, AuthorizationAction.Approve, plan);
        AssertAllowed(supervisor, AuthorizationAction.View, plan);
        AssertDenied(supervisor, AuthorizationAction.Approve, Plan(ProgramB, SubprojectA, ContractA));
        AssertDenied(supervisor, AuthorizationAction.Approve, Plan(null, SubprojectA, ContractA));

        var poisoned = supervisor with
        {
            Assignments = [supervisor.Assignments[0] with { ScopeIds = [], GrantsDetailedDataAccess = true }],
        };
        AssertDenied(poisoned, AuthorizationAction.Approve, plan);

        var flagOff = supervisor with
        {
            Assignments = [supervisor.Assignments[0] with { GrantsDetailedDataAccess = false }],
        };
        AssertDenied(flagOff, AuthorizationAction.Approve, plan);
    }

    [Fact]
    public void Contractor_registers_plan_only_in_own_contract_and_cannot_approve()
    {
        var contractor = Assign(AccountKind.Human, WellKnownRoleCodes.ContractorUser, ScopeKind.Contract, ContractA);
        var own = Plan(ProgramA, SubprojectA, ContractA);
        var other = Plan(ProgramA, SubprojectA, ContractB);

        AssertAllowed(contractor, AuthorizationAction.Register, own);
        AssertDenied(contractor, AuthorizationAction.Register, other);
        AssertDenied(contractor, AuthorizationAction.Approve, own);
        AssertDenied(contractor, AuthorizationAction.View, own);
        AssertDenied(contractor, AuthorizationAction.Register, Plan(ProgramA, SubprojectA, contractId: null));

        var both = Assign(
            AccountKind.Human,
            WellKnownRoleCodes.ContractorUser,
            ScopeKind.Contract,
            ContractA,
            ContractB);
        AssertAllowed(both, AuthorizationAction.Register, other);
        AssertDenied(both, AuthorizationAction.Approve, other);
    }

    [Fact]
    public void Auditor_view_is_allowed_inside_the_mission_window_and_register_is_denied()
    {
        var auditor = Assign(AccountKind.Human, WellKnownRoleCodes.Auditor, ScopeKind.Program, ProgramA) with
        {
            AuditorMissionActive = true,
        };
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        AssertAllowed(auditor, AuthorizationAction.View, plan);
        AssertAllowed(auditor, AuthorizationAction.View, Dashboard(ProgramA));
        AssertAllowed(auditor, AuthorizationAction.View, Users(ProgramA));
        AssertDenied(auditor, AuthorizationAction.Register, plan);
        AssertDenied(auditor, AuthorizationAction.Approve, plan);
        AssertDenied(auditor, AuthorizationAction.ManageAccounts, Users(ProgramA));
        AssertDenied(auditor, AuthorizationAction.Export, plan);
        AssertDenied(auditor, AuthorizationAction.View, Plan(null, SubprojectA, ContractA));
        AssertDenied(auditor, AuthorizationAction.View, Dashboard(ProgramB));
    }

    [Fact]
    public void System_admin_can_manage_accounts_and_is_denied_on_project_modules()
    {
        var admin = Assign(AccountKind.Human, WellKnownRoleCodes.SystemAdministrator, ScopeKind.Program, ProgramA);
        var users = Users(ProgramA);

        AssertAllowed(admin, AuthorizationAction.ManageAccounts, users);
        AssertAllowed(admin, AuthorizationAction.View, users);
        AssertAllowed(admin, AuthorizationAction.Register, users);
        AssertAllowed(admin, AuthorizationAction.View, Audit(ProgramA));
        AssertDenied(admin, AuthorizationAction.ManageAccounts, Users(ProgramB));

        AuthorizationResourceType[] projectModules =
        [
            AuthorizationResourceType.StrategicDashboard,
            AuthorizationResourceType.PlanProgress,
            AuthorizationResourceType.CostPayment,
            AuthorizationResourceType.ContractObligation,
            AuthorizationResourceType.RiskIssueAction,
            AuthorizationResourceType.ChangeRequest,
            AuthorizationResourceType.ContractorEvaluation,
            AuthorizationResourceType.Document,
        ];

        foreach (var type in projectModules)
        {
            var resource = new AuthorizationResource(type, Guid.NewGuid(), ProgramA, SubprojectA, ContractA);
            AssertDenied(admin, AuthorizationAction.View, resource);
            AssertDenied(admin, AuthorizationAction.Register, resource);
            AssertDenied(admin, AuthorizationAction.Approve, resource);
        }
    }

    [Fact]
    public void Decision_uses_assignments_not_token_role_claims()
    {
        var steering = Assign(AccountKind.Human, WellKnownRoleCodes.SteeringCommitteeMember, ScopeKind.Program, ProgramA);
        var manager = Assign(AccountKind.Human, WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        var steeringHints = new HintingUser(AccountOf(steering), true, "program_manager", "system_administrator");
        var steeringQuiet = new HintingUser(AccountOf(steering), true);
        Assert.Equal(
            SamplePlanApproval.Approve(_decisions, steeringHints, plan),
            SamplePlanApproval.Approve(_decisions, steeringQuiet, plan));
        Assert.Equal(AuthorizationDecision.Denied, SamplePlanApproval.Approve(_decisions, steeringHints, plan));

        var managerHints = new HintingUser(AccountOf(manager), true, WellKnownRoleCodes.ContractorUser);
        Assert.Equal(AuthorizationDecision.Allow, SamplePlanApproval.Approve(_decisions, managerHints, plan));

        var anonymous = new HintingUser(null, false, "system_administrator", "program_manager");
        Assert.Equal(AuthorizationDecision.SubjectMissing, SamplePlanApproval.Approve(_decisions, anonymous, plan));
    }

    [Fact]
    public void One_resource_context_is_shared_by_every_role_without_a_role_branch()
    {
        var row = Plan(ProgramA, SubprojectA, ContractA);
        var subprojectManager = Assign(AccountKind.Human, WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject, SubprojectA);
        var otherSubproject = Assign(AccountKind.Human, WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject, SubprojectB);
        var contractor = Assign(AccountKind.Human, WellKnownRoleCodes.ContractorUser, ScopeKind.Contract, ContractA);
        var otherContract = Assign(AccountKind.Human, WellKnownRoleCodes.ContractorUser, ScopeKind.Contract, ContractB);
        var supervisor = Assign(AccountKind.Human, WellKnownRoleCodes.Supervisor, ScopeKind.Program, ProgramA);

        AssertAllowed(subprojectManager, AuthorizationAction.Approve, row);
        AssertDenied(otherSubproject, AuthorizationAction.Approve, row);
        AssertAllowed(contractor, AuthorizationAction.Register, row);
        AssertDenied(contractor, AuthorizationAction.Approve, row);
        AssertDenied(otherContract, AuthorizationAction.Register, row);
        AssertAllowed(supervisor, AuthorizationAction.Approve, row);

        var noProgram = row with { ProgramId = null };
        AssertAllowed(subprojectManager, AuthorizationAction.Approve, noProgram);
        AssertDenied(supervisor, AuthorizationAction.Approve, noProgram);
    }

    [Fact]
    public void Contractor_evaluation_is_own_result_only()
    {
        var contractor = Assign(AccountKind.Human, WellKnownRoleCodes.ContractorUser, ScopeKind.Contract, ContractA);
        var own = Evaluation(ContractA, contractor.UserAccountId);
        var someoneElse = Evaluation(ContractA, Guid.Parse("019a0000-0000-7000-8000-0000000000ee"));
        var missingOwner = Evaluation(ContractA, null);
        var otherContract = Evaluation(ContractB, contractor.UserAccountId);

        AssertAllowed(contractor, AuthorizationAction.View, own);
        AssertDenied(contractor, AuthorizationAction.View, someoneElse);
        AssertDenied(contractor, AuthorizationAction.View, missingOwner);
        AssertDenied(contractor, AuthorizationAction.View, otherContract);
        AssertDenied(contractor, AuthorizationAction.Register, own);

        var supervisor = Assign(AccountKind.Human, WellKnownRoleCodes.Supervisor, ScopeKind.Program, ProgramA);
        var anyOwner = new AuthorizationResource(
            AuthorizationResourceType.ContractorEvaluation,
            Guid.NewGuid(),
            ProgramA,
            SubprojectA,
            ContractA,
            Guid.Parse("019a0000-0000-7000-8000-0000000000ee"));
        AssertAllowed(supervisor, AuthorizationAction.View, anyOwner);
    }

    [Fact]
    public void Contract_owner_is_conservative_and_does_not_inherit_the_p055_approve_link()
    {
        var owner = Assign(AccountKind.Human, WellKnownRoleCodes.ContractOwner, ScopeKind.Contract, ContractA);
        Assert.Contains(WellKnownRoleCodes.ContractOwner, PermissionCatalog.WorkflowApproveRoleCodes);

        AssertAllowed(owner, AuthorizationAction.View, ContractRow(ContractA));
        AssertAllowed(owner, AuthorizationAction.Register, ContractRow(ContractA));
        AssertDenied(owner, AuthorizationAction.View, ContractRow(ContractB));
        AssertAllowed(owner, AuthorizationAction.View, Cost(contractId: ContractA));
        AssertDenied(owner, AuthorizationAction.Approve, Cost(contractId: ContractA));
        AssertDenied(owner, AuthorizationAction.Register, Cost(contractId: ContractA));
        AssertAllowed(owner, AuthorizationAction.View, new AuthorizationResource(
            AuthorizationResourceType.ChangeRequest,
            Guid.NewGuid(),
            ContractId: ContractA));
        AssertDenied(owner, AuthorizationAction.View, Plan(ProgramA, SubprojectA, ContractA));
    }

    [Fact]
    public void Beneficiary_can_view_and_register_documents_in_scope_only()
    {
        var beneficiary = Assign(
            AccountKind.Human,
            WellKnownRoleCodes.BeneficiaryRepresentative,
            ScopeKind.Subproject,
            SubprojectA);
        var ownDocument = new AuthorizationResource(
            AuthorizationResourceType.Document,
            Guid.NewGuid(),
            SubprojectId: SubprojectA);
        var otherDocument = new AuthorizationResource(
            AuthorizationResourceType.Document,
            Guid.NewGuid(),
            SubprojectId: SubprojectB);

        AssertAllowed(beneficiary, AuthorizationAction.View, ownDocument);
        AssertAllowed(beneficiary, AuthorizationAction.Register, ownDocument);
        AssertDenied(beneficiary, AuthorizationAction.Approve, ownDocument);
        AssertDenied(beneficiary, AuthorizationAction.View, otherDocument);
        AssertDenied(beneficiary, AuthorizationAction.View, Plan(ProgramA, SubprojectA, ContractA));
    }

    [Fact]
    public void Machine_can_view_and_register_in_scope_and_cannot_approve_or_manage_accounts()
    {
        var machine = Assign(AccountKind.Human, WellKnownRoleCodes.MachineAccount, ScopeKind.Subproject, SubprojectA);
        var plan = Plan(ProgramA, SubprojectA, ContractA);
        var other = Plan(ProgramA, SubprojectB, ContractB);

        Assert.Equal(AccountKindDto.Machine, machine.Kind);
        AssertAllowed(machine, AuthorizationAction.View, plan);
        AssertAllowed(machine, AuthorizationAction.Register, plan);
        AssertDenied(machine, AuthorizationAction.View, other);
        AssertDenied(machine, AuthorizationAction.Approve, plan);
        AssertDenied(machine, AuthorizationAction.ManageAccounts, Users(ProgramA));
        AssertDenied(machine, AuthorizationAction.View, Dashboard(ProgramA));
        AssertDenied(machine, AuthorizationAction.View, Evaluation(ContractA, machine.UserAccountId, ProgramA));

        var asHuman = machine with { Kind = AccountKindDto.Human };
        AssertDenied(asHuman, AuthorizationAction.View, plan);

        var manager = Assign(AccountKind.Human, WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var asMachine = manager with { Kind = AccountKindDto.Machine };
        AssertDenied(asMachine, AuthorizationAction.Approve, plan);
    }

    [Fact]
    public void Union_of_assignments_allows_either_grant()
    {
        var user = Register(AccountKind.Human);
        Assert.True(user.AssignRole(
            _clock,
            ActorId,
            _roles[WellKnownRoleCodes.Supervisor],
            ScopeKind.Program,
            [ProgramA]).IsSuccess);
        Assert.True(user.AssignRole(
            _clock,
            ActorId,
            _roles[WellKnownRoleCodes.ContractorUser],
            ScopeKind.Contract,
            [ContractA]).IsSuccess);
        var subject = AuthorizationSubject.FromAccount(UserAccountMapper.ToAuthenticatedAccount(user));
        var row = Plan(ProgramA, SubprojectA, ContractA);

        AssertAllowed(subject, AuthorizationAction.Approve, row);
        AssertAllowed(subject, AuthorizationAction.Register, row);
        AssertDenied(subject, AuthorizationAction.Register, Plan(ProgramA, SubprojectA, ContractB));
    }

    [Fact]
    public void Expired_additional_access_is_negative_on_the_next_decision()
    {
        var user = Register(AccountKind.Human);
        var start = _clock.UtcNow;
        var expiry = Instant.FromUtc(start.UtcDateTime.AddHours(2));
        var grant = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            user.Id,
            _roles[WellKnownRoleCodes.SubprojectManager],
            ScopeKind.Subproject,
            [SubprojectA],
            start,
            expiry,
            "جایگزینی مدیر در مرخصی").Value;
        var plan = Plan(ProgramA, SubprojectA, ContractA);
        var other = Plan(ProgramA, SubprojectB, ContractB);

        var during = AuthorizationSubjectComposer.Compose(user, [grant], [], start);
        Assert.True(grant.IsActiveAt(start));
        AssertAllowed(during, AuthorizationAction.View, plan);
        AssertAllowed(during, AuthorizationAction.Approve, plan);
        AssertDenied(during, AuthorizationAction.View, other);

        var after = AuthorizationSubjectComposer.Compose(user, [grant], [], expiry);
        Assert.False(grant.IsActiveAt(expiry));
        Assert.Empty(after.Assignments);
        Assert.False(after.AuditorMissionActive);
        AssertDenied(after, AuthorizationAction.View, plan);
        AssertDenied(after, AuthorizationAction.Approve, plan);
    }

    [Fact]
    public void Additional_access_for_another_user_or_a_deleted_grant_does_not_grant()
    {
        var user = Register(AccountKind.Human);
        var stranger = Register(AccountKind.Human);
        var start = _clock.UtcNow;
        var expiry = Instant.FromUtc(start.UtcDateTime.AddHours(4));
        var foreign = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            stranger.Id,
            _roles[WellKnownRoleCodes.SubprojectManager],
            ScopeKind.Subproject,
            [SubprojectA],
            start,
            expiry,
            "دسترسی شخص دیگر").Value;
        var deleted = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            user.Id,
            _roles[WellKnownRoleCodes.SubprojectManager],
            ScopeKind.Subproject,
            [SubprojectA],
            start,
            expiry,
            "دسترسی حذف‌شده").Value;
        Assert.True(deleted.SoftDelete(start, ActorId).IsSuccess);

        var subject = AuthorizationSubjectComposer.Compose(user, [foreign, deleted], [], start);
        Assert.Empty(subject.Assignments);
        AssertDenied(subject, AuthorizationAction.View, Plan(ProgramA, SubprojectA, ContractA));
        Assert.Throws<ArgumentNullException>(() =>
            AuthorizationSubjectComposer.Compose(null!, [], [], start));
    }

    [Fact]
    public void Auditor_outside_the_mission_window_is_denied_and_inside_can_view()
    {
        var user = Register(AccountKind.Human);
        Assert.True(user.AssignRole(
            _clock,
            ActorId,
            _roles[WellKnownRoleCodes.Auditor],
            ScopeKind.Program,
            [ProgramA]).IsSuccess);
        var start = _clock.UtcNow;
        var end = Instant.FromUtc(start.UtcDateTime.AddHours(3));
        var mission = AuditorMission.Create(
            _clock,
            ActorId,
            user.Id,
            start,
            end,
            "ممیزی دوره جاری").Value;
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        var inside = AuthorizationSubjectComposer.Compose(user, [], [mission], start);
        Assert.True(inside.AuditorMissionActive);
        AssertAllowed(inside, AuthorizationAction.View, plan);
        AssertDenied(inside, AuthorizationAction.Register, plan);

        var outside = AuthorizationSubjectComposer.Compose(user, [], [mission], end);
        Assert.False(mission.IsActiveAt(end));
        Assert.False(outside.AuditorMissionActive);
        AssertDenied(outside, AuthorizationAction.View, plan);

        var noMission = AuthorizationSubjectComposer.Compose(user, [], [], start);
        Assert.False(noMission.AuditorMissionActive);
        AssertDenied(noMission, AuthorizationAction.View, plan);

        Assert.True(user.AssignRole(
            _clock,
            ActorId,
            _roles[WellKnownRoleCodes.ContractorUser],
            ScopeKind.Contract,
            [ContractA]).IsSuccess);
        var closed = AuthorizationSubjectComposer.Compose(user, [], [mission], end);
        AssertDenied(closed, AuthorizationAction.View, plan);
        AssertAllowed(closed, AuthorizationAction.Register, plan);
    }

    [Fact]
    public void Machine_account_does_not_receive_extra_access()
    {
        var machine = Register(AccountKind.Machine);
        var start = _clock.UtcNow;
        var expiry = Instant.FromUtc(start.UtcDateTime.AddHours(2));
        var grant = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            machine.Id,
            _roles[WellKnownRoleCodes.MachineAccount],
            ScopeKind.Subproject,
            [SubprojectA],
            start,
            expiry,
            "نباید به حساب سامانه‌ای برسد").Value;

        var subject = AuthorizationSubjectComposer.Compose(machine, [grant], [], start);

        Assert.Empty(subject.Assignments);
        Assert.False(subject.AuditorMissionActive);
        AssertDenied(subject, AuthorizationAction.View, Plan(ProgramA, SubprojectA, ContractA));
    }

    [Fact]
    public void Missing_or_inactive_subject_is_denied_and_a_null_resource_throws()
    {
        var manager = Assign(AccountKind.Human, WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var plan = Plan(ProgramA, SubprojectA, ContractA);

        Assert.Equal(AuthorizationDecision.SubjectMissing, _decisions.Authorize(null, AuthorizationAction.View, plan));
        Assert.Equal(
            AuthorizationDecision.SubjectMissing,
            _decisions.Authorize(manager with { UserAccountId = Guid.Empty }, AuthorizationAction.Approve, plan));
        Assert.Equal(
            AuthorizationDecision.SubjectInactive,
            _decisions.Authorize(manager with { IsActive = false }, AuthorizationAction.Approve, plan));
        Assert.Equal(
            AuthorizationDecision.Denied,
            _decisions.Authorize(manager with { Assignments = [] }, AuthorizationAction.Approve, plan));
        Assert.Equal(
            AuthorizationDecision.Denied,
            _decisions.Authorize(manager, (AuthorizationAction)0, plan));
        Assert.Throws<ArgumentNullException>(() => _decisions.Authorize(manager, AuthorizationAction.View, null!));
    }

    private AuthorizationSubject Assign(AccountKind kind, string roleCode, ScopeKind scopeKind, params Guid[] scopeIds)
    {
        var user = Register(kind == AccountKind.Machine || roleCode == WellKnownRoleCodes.MachineAccount
            ? AccountKind.Machine
            : kind);
        var assigned = user.AssignRole(_clock, ActorId, _roles[roleCode], scopeKind, scopeIds);
        Assert.True(assigned.IsSuccess);
        return AuthorizationSubject.FromAccount(UserAccountMapper.ToAuthenticatedAccount(user));
    }

    private UserAccount Register(AccountKind kind)
    {
        _sequence++;
        var code = $"authz-{_sequence:0000}";
        var registered = UserAccount.Register(_clock, ActorId, code, "kc-" + code, "کاربر آزمون", kind);
        Assert.True(registered.IsSuccess);
        return registered.Value;
    }

    private void AssertAllowed(AuthorizationSubject subject, AuthorizationAction action, AuthorizationResource resource)
    {
        subject = WithSeed(subject);
        Assert.Equal(AuthorizationDecision.Allow, _decisions.Authorize(subject, action, resource));
    }

    private void AssertDenied(AuthorizationSubject subject, AuthorizationAction action, AuthorizationResource resource)
    {
        subject = WithSeed(subject);
        Assert.Equal(AuthorizationDecision.Denied, _decisions.Authorize(subject, action, resource));
    }

    private static AuthorizationSubject WithSeed(AuthorizationSubject subject) => subject with
    {
        PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(),
    };

    private static AuthorizationResource Plan(Guid? programId, Guid? subprojectId, Guid? contractId) =>
        new(AuthorizationResourceType.PlanProgress, Guid.NewGuid(), programId, subprojectId, contractId);

    private static AuthorizationResource Dashboard(Guid programId) =>
        new(AuthorizationResourceType.StrategicDashboard, programId, ProgramId: programId);

    private static AuthorizationResource Users(Guid programId) =>
        new(AuthorizationResourceType.UsersAndConfiguration, Guid.NewGuid(), ProgramId: programId);

    private static AuthorizationResource Audit(Guid programId) =>
        new(AuthorizationResourceType.AuditLog, Guid.NewGuid(), ProgramId: programId);

    private static AuthorizationResource ContractRow(Guid contractId) =>
        new(AuthorizationResourceType.ContractObligation, Guid.NewGuid(), ContractId: contractId);

    private static AuthorizationResource Cost(Guid? contractId) =>
        new(AuthorizationResourceType.CostPayment, Guid.NewGuid(), ContractId: contractId);

    private static AuthorizationResource Evaluation(Guid contractId, Guid? ownerId, Guid? programId = null) =>
        new(AuthorizationResourceType.ContractorEvaluation, Guid.NewGuid(), programId, null, contractId, ownerId);

    private static AuthenticatedAccount AccountOf(AuthorizationSubject subject) =>
        new(
            subject.UserAccountId,
            "kc-" + subject.UserAccountId.ToString("N"),
            "کاربر",
            subject.Kind,
            subject.Assignments)
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray() };

    private sealed class HintingUser(AuthenticatedAccount? account, bool authenticated, params string[] hints) : ICurrentUser
    {
        public bool IsAuthenticated { get; } = authenticated;

        public AuthenticatedAccount? Account { get; } = account;

        public IReadOnlyList<string> TokenRoleHints { get; } = hints;
    }
}
