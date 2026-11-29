using System.Globalization;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Domain;

public static class AuditEventTime
{
    public static Instant TruncateToMicroseconds(Instant instant)
    {
        var ticks = instant.UtcDateTimeOffset.Ticks;
        var truncated = ticks - (ticks % TimeSpan.TicksPerMicrosecond);
        return new Instant(new DateTimeOffset(truncated, TimeSpan.Zero));
    }

    public static DateOnly UtcDate(Instant instant) =>
        DateOnly.FromDateTime(instant.UtcDateTime);

    public static string Format(Instant instant) =>
        instant.UtcDateTimeOffset.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
