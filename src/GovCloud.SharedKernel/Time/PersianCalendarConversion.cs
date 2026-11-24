using System.Globalization;

namespace GovCloud.SharedKernel.Time;

/// <summary>
/// Bidirectional Persian calendar conversion using BCL <see cref="PersianCalendar"/> only (plan stage 3).
/// API edges convert Jalali civil dates to <see cref="Instant"/> in a known zone (default: Iran).
/// </summary>
public static class PersianCalendarConversion
{
    private static readonly PersianCalendar Calendar = new();

    /// <summary>
    /// Resolves the Iran civil time zone. Prefers IANA <c>Asia/Tehran</c>, then Windows
    /// <c>Iran Standard Time</c>.
    /// </summary>
    public static TimeZoneInfo IranTimeZone { get; } = ResolveIranTimeZone();

    public static void Validate(int year, int month, int day)
    {
        if (year is < 1 or > 9378)
        {
            throw new ArgumentOutOfRangeException(nameof(year), year, "Persian year is out of the supported BCL range.");
        }

        if (month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month), month, "Persian month must be between 1 and 12.");
        }

        var daysInMonth = Calendar.GetDaysInMonth(year, month);
        if (day < 1 || day > daysInMonth)
        {
            throw new ArgumentOutOfRangeException(
                nameof(day),
                day,
                $"Persian day must be between 1 and {daysInMonth} for {year}/{month}.");
        }
    }

    public static bool IsLeapYear(int year) => Calendar.IsLeapYear(year);

    public static int GetDaysInMonth(int year, int month)
    {
        if (month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month), month, "Persian month must be between 1 and 12.");
        }

        return Calendar.GetDaysInMonth(year, month);
    }

    public static PersianDate ToPersianDate(Instant instant, TimeZoneInfo? timeZone = null)
    {
        var zone = timeZone ?? IranTimeZone;
        var local = TimeZoneInfo.ConvertTime(instant.UtcDateTimeOffset, zone);
        var localDateTime = DateTime.SpecifyKind(local.DateTime, DateTimeKind.Unspecified);
        return new PersianDate(
            Calendar.GetYear(localDateTime),
            Calendar.GetMonth(localDateTime),
            Calendar.GetDayOfMonth(localDateTime));
    }

    public static Instant ToUtcInstant(
        PersianDate date,
        TimeOnly timeOfDay,
        TimeZoneInfo? timeZone = null)
    {
        var zone = timeZone ?? IranTimeZone;
        var unspecified = Calendar.ToDateTime(date.Year, date.Month, date.Day, timeOfDay.Hour, timeOfDay.Minute, timeOfDay.Second, timeOfDay.Millisecond);
        var offset = zone.GetUtcOffset(unspecified);
        var local = new DateTimeOffset(unspecified, offset);
        return Instant.FromDateTimeOffset(local);
    }

    public static Instant StartOfPersianDayUtc(PersianDate date, TimeZoneInfo? timeZone = null) =>
        ToUtcInstant(date, TimeOnly.MinValue, timeZone);

    private static TimeZoneInfo ResolveIranTimeZone()
    {
        Exception? lastFailure = null;
        foreach (var id in new[] { "Asia/Tehran", "Iran Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                lastFailure = ex;
            }
        }

        throw new InvalidOperationException(
            "Neither 'Asia/Tehran' nor 'Iran Standard Time' is available on this host.",
            lastFailure);
    }
}
