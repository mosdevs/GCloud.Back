using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class MachineAccountRulesTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000a5");
    private static readonly Guid SubprojectA = Guid.Parse("019a0000-0000-7000-8000-0000000000b5");
    private static readonly Guid SubprojectB = Guid.Parse("019a0000-0000-7000-8000-0000000000b6");
    private static readonly Guid ContractA = Guid.Parse("019a0000-0000-7000-8000-0000000000c5");
    private static readonly Guid ProgramId = Guid.Parse("019a0000-0000-7000-8000-0000000000d5");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void Machine_accepts_only_the_machine_role_on_one_subproject_or_contract()
    {
        var machine = Register(AccountKind.Machine, "machine-ok", "kc-machine-ok");
        var machineRole = Role(WellKnownRoleCodes.MachineAccount, explicitScope: true, ScopeKind.Subproject, ScopeKind.Contract);

        Assert.True(machine.AssignRole(_clock, ActorId, machineRole, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
        Assert.False(machine.AllowsInteractiveLogin);
        Assert.False(machine.CanParticipateInInbox());
        Assert.False(machine.RequiresMfa());

        var contracted = Register(AccountKind.Machine, "machine-contract", "kc-machine-contract");
        Assert.True(contracted.AssignRole(_clock, ActorId, machineRole, ScopeKind.Contract, [ContractA]).IsSuccess);
        Assert.False(contracted.CanParticipateInInbox());
    }

    [Fact]
    public void Machine_rejects_a_human_role_and_a_span_of_subprojects()
    {
        var machine = Register(AccountKind.Machine, "machine-role", "kc-machine-role");
        var contractor = Role(WellKnownRoleCodes.ContractorUser, explicitScope: true, ScopeKind.Contract);
        var wrongRole = machine.AssignRole(_clock, ActorId, contractor, ScopeKind.Contract, [ContractA]);
        Assert.Equal(IdentityErrors.MachineRoleRequiredCode, wrongRole.Error.Code);

        var spanned = Register(AccountKind.Machine, "machine-span", "kc-machine-span");
        var machineRole = Role(WellKnownRoleCodes.MachineAccount, explicitScope: true, ScopeKind.Subproject, ScopeKind.Contract);
        var span = spanned.AssignRole(
            _clock,
            ActorId,
            machineRole,
            ScopeKind.Subproject,
            [SubprojectA, SubprojectB]);
        Assert.Equal(IdentityErrors.MachineSubprojectSpanCode, span.Error.Code);
        Assert.Empty(spanned.Assignments);
    }

    [Fact]
    public void Human_cannot_take_the_machine_role_and_can_use_the_inbox()
    {
        var human = Register(AccountKind.Human, "human-inbox", "kc-human-inbox");
        var machineRole = Role(WellKnownRoleCodes.MachineAccount, explicitScope: true, ScopeKind.Subproject, ScopeKind.Contract);
        var forbidden = human.AssignRole(_clock, ActorId, machineRole, ScopeKind.Subproject, [SubprojectA]);
        Assert.Equal(IdentityErrors.MachineRoleForbiddenCode, forbidden.Error.Code);

        Assert.True(human.AllowsInteractiveLogin);
        Assert.True(human.CanParticipateInInbox());

        Assert.True(human.Disable().IsSuccess);
        Assert.False(human.CanParticipateInInbox());
        Assert.True(human.AllowsInteractiveLogin);
    }

    [Fact]
    public void Human_mfa_follows_external_and_approver_roles_only()
    {
        var contractor = Register(AccountKind.Human, "human-contractor", "kc-human-contractor");
        Assert.True(contractor.AssignRole(
            _clock,
            ActorId,
            Role(WellKnownRoleCodes.ContractorUser, explicitScope: true, ScopeKind.Contract),
            ScopeKind.Contract,
            [ContractA]).IsSuccess);
        Assert.True(contractor.RequiresMfa());
        Assert.True(contractor.CanParticipateInInbox());

        var admin = Register(AccountKind.Human, "human-admin", "kc-human-admin");
        Assert.True(admin.AssignRole(
            _clock,
            ActorId,
            Role(WellKnownRoleCodes.SystemAdministrator, explicitScope: false, ScopeKind.Program),
            ScopeKind.Program,
            [ProgramId]).IsSuccess);
        Assert.False(admin.RequiresMfa());

        var approver = Register(AccountKind.Human, "human-approver", "kc-human-approver");
        Assert.True(approver.AssignRole(
            _clock,
            ActorId,
            Role(WellKnownRoleCodes.SubprojectManager, explicitScope: true, ScopeKind.Subproject),
            ScopeKind.Subproject,
            [SubprojectA]).IsSuccess);
        Assert.True(approver.RequiresMfa());
    }

    private UserAccount Register(AccountKind kind, string businessCode, string subject) =>
        UserAccount.Register(_clock, ActorId, businessCode, subject, "حساب آزمون", kind).Value;

    private RoleDefinition Role(string code, bool explicitScope, params ScopeKind[] kinds) =>
        RoleDefinition.Create(_clock, ActorId, code, code, explicitScope, kinds).Value;
}
