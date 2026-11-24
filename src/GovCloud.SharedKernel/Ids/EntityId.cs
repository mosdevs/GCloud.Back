using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Ids;

/// <summary>
/// Time-ordered internal identifiers (Guid version 7) for new entities.
/// </summary>
public static class EntityId
{
    public static Guid New() => Guid.CreateVersion7();

    public static Guid New(Instant timestamp) => Guid.CreateVersion7(timestamp.UtcDateTimeOffset);

    public static Guid New(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return New(clock.UtcNow);
    }
}
