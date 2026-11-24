namespace GovCloud.SharedKernel.Time;

public sealed class SystemClock : IClock
{
    public Instant UtcNow => Instant.FromDateTimeOffset(DateTimeOffset.UtcNow);
}
