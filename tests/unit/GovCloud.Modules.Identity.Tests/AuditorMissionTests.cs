using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class AuditorMissionTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000f1");
    private static readonly Guid AuditorId = Guid.Parse("019a0000-0000-7000-8000-0000000000f2");
    private static readonly DateTimeOffset At = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    private readonly FixedClock _clock = new(Instant.FromUtc(At.UtcDateTime));

    [Fact]
    public void Create_trims_the_reason_and_keeps_the_window()
    {
        var starts = Instant.FromUtc(At.UtcDateTime);
        var ends = Instant.FromUtc(At.AddDays(5).UtcDateTime);

        var created = AuditorMission.Create(_clock, ActorId, AuditorId, starts, ends, " ممیزی سالانه ");

        Assert.True(created.IsSuccess);
        Assert.Equal(AuditorId, created.Value.UserAccountId);
        Assert.Equal(starts, created.Value.StartsAt);
        Assert.Equal(ends, created.Value.EndsAt);
        Assert.Equal("ممیزی سالانه", created.Value.Reason);
        Assert.Null(created.Value.DeletedAt);
    }

    [Fact]
    public void IsActiveAt_is_inclusive_at_the_start_and_exclusive_at_the_end()
    {
        var starts = Instant.FromUtc(At.UtcDateTime);
        var ends = Instant.FromUtc(At.AddHours(6).UtcDateTime);
        var mission = AuditorMission.Create(_clock, ActorId, AuditorId, starts, ends, "دلیل").Value;

        Assert.False(mission.IsActiveAt(Instant.FromUtc(starts.UtcDateTime.AddSeconds(-1))));
        Assert.True(mission.IsActiveAt(starts));
        Assert.True(mission.IsActiveAt(Instant.FromUtc(ends.UtcDateTime.AddSeconds(-1))));
        Assert.False(mission.IsActiveAt(ends));
        Assert.True(mission.SoftDelete(starts, ActorId).IsSuccess);
        Assert.False(mission.IsActiveAt(starts));
    }

    [Fact]
    public void Create_rejects_inverted_range_blank_reason_and_control_characters()
    {
        var starts = Instant.FromUtc(At.UtcDateTime);
        var ends = Instant.FromUtc(At.AddHours(1).UtcDateTime);

        var equal = AuditorMission.Create(_clock, ActorId, AuditorId, starts, starts, "دلیل");
        var blank = AuditorMission.Create(_clock, ActorId, AuditorId, starts, ends, "  ");
        var control = AuditorMission.Create(_clock, ActorId, AuditorId, starts, ends, "دلیل\u0007");
        var tooLong = AuditorMission.Create(
            _clock,
            ActorId,
            AuditorId,
            starts,
            ends,
            new string('ن', AuditorMission.MaxReasonLength + 1));
        var emptyActor = AuditorMission.Create(_clock, Guid.Empty, AuditorId, starts, ends, "دلیل");
        var emptyUser = AuditorMission.Create(_clock, ActorId, Guid.Empty, starts, ends, "دلیل");

        Assert.Equal(CommonErrors.InvertedDateRangeCode, equal.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, blank.Error.Code);
        Assert.Equal(IdentityErrors.AuditorMissionReasonInvalidCode, control.Error.Code);
        Assert.Equal(IdentityErrors.AuditorMissionReasonInvalidCode, tooLong.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, emptyActor.Error.Code);
        Assert.Equal(CommonErrors.RequiredFieldCode, emptyUser.Error.Code);
    }
}
