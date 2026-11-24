using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Time;

public sealed class ClockTests
{
    [Fact]
    public void FixedClock_returns_configured_instant()
    {
        var instant = Instant.FromUtc(new DateTime(2024, 3, 20, 12, 0, 0, DateTimeKind.Utc));
        IClock clock = new FixedClock(instant);

        Assert.Equal(instant, clock.UtcNow);
    }

    [Fact]
    public void SystemClock_returns_utc_instant()
    {
        IClock clock = new SystemClock();

        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var now = clock.UtcNow;
        var after = DateTimeOffset.UtcNow.AddSeconds(1);

        Assert.Equal(TimeSpan.Zero, now.UtcDateTimeOffset.Offset);
        Assert.InRange(now.UtcDateTimeOffset, before, after);
    }
}
