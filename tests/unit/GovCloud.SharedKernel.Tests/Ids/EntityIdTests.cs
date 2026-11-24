using GovCloud.SharedKernel.Ids;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Ids;

public sealed class EntityIdTests
{
    [Fact]
    public void New_creates_version_7_guid()
    {
        var id = EntityId.New();

        Assert.Equal(7, id.Version);
    }

    [Fact]
    public void New_with_clock_is_time_ordered()
    {
        var earlier = Instant.FromUtc(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var later = Instant.FromUtc(new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        var first = EntityId.New(new FixedClock(earlier));
        var second = EntityId.New(new FixedClock(later));

        Assert.Equal(7, first.Version);
        Assert.Equal(7, second.Version);
        Assert.True(first.CompareTo(second) < 0);
    }
}
