using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class LocalAccountLookupClassifierTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000cc");
    private static readonly Guid SubprojectA = Guid.Parse("019a0000-0000-7000-8000-0000000000c1");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 24, 16, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void Null_account_is_missing()
    {
        var lookup = LocalAccountLookupClassifier.Classify(null);
        Assert.Equal(LocalAccountLookupStatus.Missing, lookup.Status);
        Assert.Null(lookup.Account);
    }

    [Fact]
    public void Active_human_with_assignments_is_active()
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
            "کارشناس",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-active",
            "kc-active-1",
            "فعال").Value;

        Assert.True(user.AssignRole(_clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
        Assert.True(user.AssignRole(_clock, ActorId, expert, ScopeKind.Subproject, [SubprojectA]).IsSuccess);

        var lookup = LocalAccountLookupClassifier.Classify(user);
        Assert.Equal(LocalAccountLookupStatus.Active, lookup.Status);
        Assert.NotNull(lookup.Account);
        Assert.Equal(AccountKindDto.Human, lookup.Account.Kind);
        Assert.Equal(
            new[] { WellKnownRoleCodes.ProjectControlPlanning, WellKnownRoleCodes.SubprojectManager },
            lookup.Account.Roles.Select(role => role.RoleCode).OrderBy(code => code, StringComparer.Ordinal).ToArray());
        Assert.Contains(
            lookup.Account.Roles,
            role => role.RoleCode == WellKnownRoleCodes.SubprojectManager
                && role.ScopeIds.SequenceEqual([SubprojectA]));
    }

    [Fact]
    public void Disable_marks_account_disabled_for_classifier()
    {
        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-disable",
            "kc-disable-1",
            "غیرفعال‌شونده").Value;

        Assert.True(user.Disable().IsSuccess);

        var lookup = LocalAccountLookupClassifier.Classify(user);
        Assert.Equal(LocalAccountLookupStatus.Disabled, lookup.Status);
        Assert.Null(lookup.Account);

        var second = user.Disable();
        Assert.True(second.IsFailure);
        Assert.Equal(IdentityErrors.AccountDisabledCode, second.Error.Code);
    }

    [Fact]
    public void Soft_deleted_active_status_is_treated_as_disabled()
    {
        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-soft",
            "kc-soft-1",
            "حذف‌شده").Value;

        Assert.True(user.SoftDelete(_clock.UtcNow, ActorId).IsSuccess);

        var lookup = LocalAccountLookupClassifier.Classify(user);
        Assert.Equal(LocalAccountLookupStatus.Disabled, lookup.Status);
        Assert.Null(lookup.Account);
    }

    [Fact]
    public void Soft_deleted_assignment_is_omitted_from_authenticated_account()
    {
        var manager = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;

        var auditor = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.Auditor,
            "ممیز",
            requiresExplicitScope: false,
            [ScopeKind.Program]).Value;

        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-omit",
            "kc-omit-1",
            "حذف نقش").Value;

        Assert.True(user.AssignRole(_clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
        Assert.True(user.AssignRole(
            _clock,
            ActorId,
            auditor,
            ScopeKind.Program,
            [Guid.Parse("019a0000-0000-7000-8000-0000000000ff")]).IsSuccess);

        var deleted = user.Assignments.Single(a => a.RoleCode == WellKnownRoleCodes.SubprojectManager);
        Assert.True(deleted.SoftDelete(_clock.UtcNow, ActorId).IsSuccess);

        var lookup = LocalAccountLookupClassifier.Classify(user);
        Assert.Equal(LocalAccountLookupStatus.Active, lookup.Status);
        Assert.NotNull(lookup.Account);
        Assert.Equal([WellKnownRoleCodes.Auditor], lookup.Account.Roles.Select(role => role.RoleCode).ToArray());
    }

    [Fact]
    public void Machine_kind_maps_to_machine_dto()
    {
        var user = UserAccount.Register(
            _clock,
            ActorId,
            "user-machine",
            "kc-machine-1",
            "ماشین",
            AccountKind.Machine).Value;

        var lookup = LocalAccountLookupClassifier.Classify(user);
        Assert.Equal(LocalAccountLookupStatus.Active, lookup.Status);
        Assert.Equal(AccountKindDto.Machine, lookup.Account!.Kind);
    }

    [Fact]
    public void Assign_role_on_disabled_account_fails()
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
            "user-disabled-assign",
            "kc-disabled-assign",
            "غیرفعال").Value;

        Assert.True(user.Disable().IsSuccess);
        var result = user.AssignRole(_clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]);
        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.AccountDisabledCode, result.Error.Code);
    }
}
