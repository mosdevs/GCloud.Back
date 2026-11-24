namespace GovCloud.SharedKernel.Time;

/// <summary>
/// Abstract wall clock so deadline and period tests are not coupled to real time.
/// </summary>
public interface IClock
{
    Instant UtcNow { get; }
}
