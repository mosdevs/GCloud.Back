using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class RoleDelegationTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000d1");
    private static readonly Guid DelegatorId = Guid.Parse("019a0000-0000-7000-8000-0000000000d2");
    private static readonly Guid DelegateeId = Guid.Parse("019a0000-0000-7000-8000-0000000000d3");
    private static readonly DateTimeOffset At = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    private readonly FixedClock _clock = new(Instant.FromUtc(At.UtcDateTime));

    [Fact]
    public void Create_requires_inclusive_open_range_with_end_after_start()
    {
        var role = CreateRole();
        var starts = Instant.FromUtc(At.UtcDateTime);
        var ends = Instant.FromUtc(At.AddDays(7).UtcDateTime);

        var created = RoleDelegation.Create(
            _clock,
            ActorId,
            DelegatorId,
            DelegateeId,
            role,
            starts,
            ends,
            " مرخصی هفتگی ");

        Assert.True(created.IsSuccess);
        Assert.Equal(DelegatorId, created.Value.DelegatorUserAccountId);
        Assert.Equal(DelegateeId, created.Value.DelegateeUserAccountId);
        Assert.Equal(role.Id, created.Value.RoleDefinitionId);
        Assert.Equal(WellKnownRoleCodes.SubprojectManager, created.Value.RoleCode);
        Assert.Equal(starts, created.Value.StartsAt);
        Assert.Equal(ends, created.Value.EndsAt);
        Assert.Equal("مرخصی هفتگی", created.Value.Reason);
        Assert.Null(created.Value.DeletedAt);
    }

    [Fact]
    public void Create_rejects_inverted_or_equal_range()
    {
        var role = CreateRole();
        var starts = Instant.FromUtc(At.UtcDateTime);
        var equal = RoleDelegation.Create(
            _clock,
            ActorId,
            DelegatorId,
            DelegateeId,
            role,
            starts,
            starts,
            "دلیل");
        var inverted = RoleDelegation.Create(
            _clock,
            ActorId,
            DelegatorId,
            DelegateeId,
            role,
            starts,
            Instant.FromUtc(At.AddHours(-1).UtcDateTime),
            "دلیل");

        Assert.Equal(CommonErrors.InvertedDateRangeCode, equal.Error.Code);
        Assert.Equal(CommonErrors.InvertedDateRangeCode, inverted.Error.Code);
    }

    [Fact]
    public void Create_rejects_same_party_empty_reason_and_empty_actor()
    {
        var role = CreateRole();
        var starts = Instant.FromUtc(At.UtcDateTime);
        var ends = Instant.FromUtc(At.AddDays(1).UtcDateTime);

        var same = RoleDelegation.Create(
            _clock,
            ActorId,
            DelegatorId,
            DelegatorId,
            role,
            starts,
            ends,
            "دلیل");
        var blankReason = RoleDelegation.Create(
            _clock,
            ActorId,
            DelegatorId,
            DelegateeId,
            role,
            starts,
            ends,
            "   ");
        var emptyActor = RoleDelegation.Create(
            _clock,
            Guid.Empty,
            DelegatorId,
            DelegateeId,
            role,
            starts,
            ends,
            "دلیل");

        Assert.Equal(IdentityErrors.DelegationSamePartyCode, same.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, blankReason.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, emptyActor.Error.Code);
    }

    private RoleDefinition CreateRole() =>
        RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;
}
