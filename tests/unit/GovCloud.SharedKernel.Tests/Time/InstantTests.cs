using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Time;

public sealed class InstantTests
{
    [Fact]
    public void FromUtc_accepts_utc_kind_and_preserves_ticks()
    {
        var utc = new DateTime(2024, 3, 20, 12, 0, 0, DateTimeKind.Utc);

        var instant = Instant.FromUtc(utc);

        Assert.Equal(TimeSpan.Zero, instant.UtcDateTimeOffset.Offset);
        Assert.Equal(utc, instant.UtcDateTime);
    }

    [Fact]
    public void FromUtc_rejects_unspecified_kind()
    {
        var unspecified = new DateTime(2024, 3, 20, 12, 0, 0, DateTimeKind.Unspecified);

        var ex = Assert.Throws<ArgumentException>(() => Instant.FromUtc(unspecified));

        Assert.Equal("utcDateTime", ex.ParamName);
        Assert.Contains("Unspecified", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FromUtc_rejects_local_kind()
    {
        var local = new DateTime(2024, 3, 20, 12, 0, 0, DateTimeKind.Local);

        var ex = Assert.Throws<ArgumentException>(() => Instant.FromUtc(local));

        Assert.Equal("utcDateTime", ex.ParamName);
    }

    [Fact]
    public void FromDateTimeOffset_normalizes_to_utc()
    {
        var tehran = new DateTimeOffset(2024, 3, 20, 0, 0, 0, TimeSpan.FromHours(3.5));

        var instant = Instant.FromDateTimeOffset(tehran);

        Assert.Equal(TimeSpan.Zero, instant.UtcDateTimeOffset.Offset);
        Assert.Equal(new DateTimeOffset(2024, 3, 19, 20, 30, 0, TimeSpan.Zero), instant.UtcDateTimeOffset);
    }

    [Fact]
    public void Constructor_rejects_non_zero_offset()
    {
        var offset = new DateTimeOffset(2024, 3, 20, 0, 0, 0, TimeSpan.FromHours(3.5));

        Assert.Throws<ArgumentException>(() => new Instant(offset));
    }
}
