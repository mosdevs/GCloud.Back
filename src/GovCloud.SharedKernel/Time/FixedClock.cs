namespace GovCloud.SharedKernel.Time;

/// <summary>
/// Deterministic clock for unit and integration tests.
/// </summary>
public sealed class FixedClock : IClock
{
    public FixedClock(Instant utcNow)
    {
        UtcNow = utcNow;
    }

    public Instant UtcNow { get; }
}
