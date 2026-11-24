namespace GovCloud.SharedKernel.Time;

/// <summary>
/// A single instant on the UTC timeline. Storage and persistence must use this shape
/// (FE-03, DB-02): never <see cref="DateTimeKind.Unspecified"/>.
/// </summary>
public readonly record struct Instant : IComparable<Instant>, IEquatable<Instant>
{
    public Instant(DateTimeOffset utcValue)
    {
        if (utcValue.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Instant requires a UTC DateTimeOffset (Offset must be zero).", nameof(utcValue));
        }

        UtcDateTimeOffset = utcValue;
    }

    public DateTimeOffset UtcDateTimeOffset { get; }

    public DateTime UtcDateTime => UtcDateTimeOffset.UtcDateTime;

    public static Instant FromUtc(DateTime utcDateTime)
    {
        return utcDateTime.Kind switch
        {
            DateTimeKind.Utc => new Instant(new DateTimeOffset(utcDateTime, TimeSpan.Zero)),
            DateTimeKind.Local => throw new ArgumentException(
                "Local DateTime is not allowed for Instant; convert through a known time zone first.",
                nameof(utcDateTime)),
            _ => throw new ArgumentException(
                "DateTime.Kind must be Utc. Unspecified values must not reach storage (FE-03, DB-02).",
                nameof(utcDateTime)),
        };
    }

    public static Instant FromDateTimeOffset(DateTimeOffset value) =>
        new(value.ToUniversalTime());

    public static Instant FromUnixTimeMilliseconds(long milliseconds) =>
        new(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds));

    public int CompareTo(Instant other) => UtcDateTimeOffset.CompareTo(other.UtcDateTimeOffset);

    public bool Equals(Instant other) => UtcDateTimeOffset.Equals(other.UtcDateTimeOffset);

    public override int GetHashCode() => UtcDateTimeOffset.GetHashCode();

    public override string ToString() => UtcDateTimeOffset.ToString("O");

    public static bool operator <(Instant left, Instant right) => left.CompareTo(right) < 0;

    public static bool operator >(Instant left, Instant right) => left.CompareTo(right) > 0;

    public static bool operator <=(Instant left, Instant right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Instant left, Instant right) => left.CompareTo(right) >= 0;
}
