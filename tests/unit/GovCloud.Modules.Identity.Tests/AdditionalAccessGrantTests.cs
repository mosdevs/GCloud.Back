using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class AdditionalAccessGrantTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000e1");
    private static readonly Guid BeneficiaryId = Guid.Parse("019a0000-0000-7000-8000-0000000000e2");
    private static readonly DateTimeOffset At = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    private readonly FixedClock _clock = new(Instant.FromUtc(At.UtcDateTime));

    [Fact]
    public void Create_trims_reason_and_snapshots_the_role()
    {
        var role = StarredRole();
        var starts = Instant.FromUtc(At.UtcDateTime);
        var expires = Instant.FromUtc(At.AddDays(2).UtcDateTime);
        var scopeId = Guid.Parse("019a0000-0000-7000-8000-0000000000b1");

        var created = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            BeneficiaryId,
            role,
            ScopeKind.Subproject,
            [Guid.Empty, scopeId, scopeId],
            starts,
            expires,
            " پوشش مرخصی ");

        Assert.True(created.IsSuccess);
        Assert.Equal(BeneficiaryId, created.Value.UserAccountId);
        Assert.Equal(role.Id, created.Value.RoleDefinitionId);
        Assert.Equal(WellKnownRoleCodes.SubprojectManager, created.Value.RoleCode);
        Assert.True(created.Value.RequiresExplicitScope);
        Assert.Equal(ScopeKind.Subproject, created.Value.ScopeKind);
        Assert.Equal([scopeId], created.Value.ScopeIds);
        Assert.True(created.Value.GrantsDetailedDataAccess);
        Assert.Equal(starts, created.Value.StartsAt);
        Assert.Equal(expires, created.Value.ExpiresAt);
        Assert.Equal("پوشش مرخصی", created.Value.Reason);
        Assert.Null(created.Value.DeletedAt);
    }

    [Fact]
    public void IsActiveAt_is_inclusive_at_the_start_and_exclusive_at_expiry()
    {
        var starts = Instant.FromUtc(At.UtcDateTime);
        var expires = Instant.FromUtc(At.AddHours(8).UtcDateTime);
        var grant = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            BeneficiaryId,
            StarredRole(),
            ScopeKind.Subproject,
            [Guid.Parse("019a0000-0000-7000-8000-0000000000b1")],
            starts,
            expires,
            "دلیل").Value;

        Assert.False(grant.IsActiveAt(Instant.FromUtc(starts.UtcDateTime.AddSeconds(-1))));
        Assert.True(grant.IsActiveAt(starts));
        Assert.True(grant.IsActiveAt(Instant.FromUtc(expires.UtcDateTime.AddSeconds(-1))));
        Assert.False(grant.IsActiveAt(expires));
        Assert.True(grant.SoftDelete(starts, ActorId).IsSuccess);
        Assert.False(grant.IsActiveAt(starts));
    }

    [Fact]
    public void Create_rejects_inverted_range_blank_reason_and_control_characters()
    {
        var role = StarredRole();
        var starts = Instant.FromUtc(At.UtcDateTime);
        var expires = Instant.FromUtc(At.AddHours(1).UtcDateTime);
        var scopeId = Guid.Parse("019a0000-0000-7000-8000-0000000000b1");

        var equal = AdditionalAccessGrant.Create(
            _clock, ActorId, BeneficiaryId, role, ScopeKind.Subproject, [scopeId], starts, starts, "دلیل");
        var blank = AdditionalAccessGrant.Create(
            _clock, ActorId, BeneficiaryId, role, ScopeKind.Subproject, [scopeId], starts, expires, "   ");
        var control = AdditionalAccessGrant.Create(
            _clock, ActorId, BeneficiaryId, role, ScopeKind.Subproject, [scopeId], starts, expires, "دلیل\u0001");
        var tooLong = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            BeneficiaryId,
            role,
            ScopeKind.Subproject,
            [scopeId],
            starts,
            expires,
            new string('ن', AdditionalAccessGrant.MaxReasonLength + 1));
        var emptyActor = AdditionalAccessGrant.Create(
            _clock, Guid.Empty, BeneficiaryId, role, ScopeKind.Subproject, [scopeId], starts, expires, "دلیل");
        var emptyUser = AdditionalAccessGrant.Create(
            _clock, ActorId, Guid.Empty, role, ScopeKind.Subproject, [scopeId], starts, expires, "دلیل");

        Assert.Equal(CommonErrors.InvertedDateRangeCode, equal.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, blank.Error.Code);
        Assert.Equal(IdentityErrors.AdditionalAccessReasonInvalidCode, control.Error.Code);
        Assert.Equal(IdentityErrors.AdditionalAccessReasonInvalidCode, tooLong.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, emptyActor.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, emptyUser.Error.Code);
    }

    [Fact]
    public void Create_uses_the_same_fail_closed_scope_rules_as_role_assignment()
    {
        var starred = StarredRole();
        var starts = Instant.FromUtc(At.UtcDateTime);
        var expires = Instant.FromUtc(At.AddHours(1).UtcDateTime);
        var wrongKind = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            BeneficiaryId,
            starred,
            ScopeKind.Program,
            [Guid.Parse("019a0000-0000-7000-8000-0000000000a1")],
            starts,
            expires,
            "دلیل");
        var emptyStar = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            BeneficiaryId,
            starred,
            ScopeKind.Subproject,
            [],
            starts,
            expires,
            "دلیل");
        var program = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.ProgramManager,
            "مدیر پروژه",
            requiresExplicitScope: false,
            [ScopeKind.Program]).Value;
        var emptyProgram = AdditionalAccessGrant.Create(
            _clock,
            ActorId,
            BeneficiaryId,
            program,
            ScopeKind.Program,
            [],
            starts,
            expires,
            "دلیل");

        Assert.Equal(IdentityErrors.InvalidScopeKindForRoleCode, wrongKind.Error.Code);
        Assert.True(emptyStar.IsSuccess);
        Assert.False(emptyStar.Value.GrantsDetailedDataAccess);
        Assert.Equal(IdentityErrors.ProgramScopeRequiredCode, emptyProgram.Error.Code);
    }

    private RoleDefinition StarredRole() =>
        RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;
}
