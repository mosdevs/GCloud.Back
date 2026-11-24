namespace GovCloud.SharedKernel.Time;

/// <summary>
/// A civil date on the Persian (Solar Hijri) calendar. Conversion to UTC happens at the API edge via
/// <see cref="PersianCalendarConversion"/>; this type itself carries no clock or time zone.
/// </summary>
public readonly record struct PersianDate : IComparable<PersianDate>, IEquatable<PersianDate>
{
    public PersianDate(int year, int month, int day)
    {
        PersianCalendarConversion.Validate(year, month, day);
        Year = year;
        Month = month;
        Day = day;
    }

    public int Year { get; }

    public int Month { get; }

    public int Day { get; }

    public int CompareTo(PersianDate other)
    {
        var year = Year.CompareTo(other.Year);
        if (year != 0)
        {
            return year;
        }

        var month = Month.CompareTo(other.Month);
        return month != 0 ? month : Day.CompareTo(other.Day);
    }

    public bool Equals(PersianDate other) => Year == other.Year && Month == other.Month && Day == other.Day;

    public override int GetHashCode() => HashCode.Combine(Year, Month, Day);

    public override string ToString() => $"{Year:0000}/{Month:00}/{Day:00}";

    public static bool operator <(PersianDate left, PersianDate right) => left.CompareTo(right) < 0;

    public static bool operator >(PersianDate left, PersianDate right) => left.CompareTo(right) > 0;

    public static bool operator <=(PersianDate left, PersianDate right) => left.CompareTo(right) <= 0;

    public static bool operator >=(PersianDate left, PersianDate right) => left.CompareTo(right) >= 0;
}
