using System.Globalization;

namespace GovCloud.SharedKernel.Time;

/// <summary>
/// Configurable working calendar: weekly rest days plus an official holiday set.
/// Activity duration uses this calendar, not wall-clock 24-hour days (plan stage 3).
/// </summary>
public sealed class WorkingCalendar
{
    private static readonly PersianCalendar Calendar = new();
    private readonly HashSet<DayOfWeek> _weeklyRestDays;
    private readonly HashSet<PersianDate> _officialHolidays;

    public WorkingCalendar(
        IEnumerable<DayOfWeek> weeklyRestDays,
        IEnumerable<PersianDate>? officialHolidays = null)
    {
        ArgumentNullException.ThrowIfNull(weeklyRestDays);

        _weeklyRestDays = weeklyRestDays.ToHashSet();
        if (_weeklyRestDays.Count == 0)
        {
            throw new ArgumentException("At least one weekly rest day is required.", nameof(weeklyRestDays));
        }

        if (_weeklyRestDays.Count >= 7)
        {
            throw new ArgumentException("At least one working weekday must remain.", nameof(weeklyRestDays));
        }

        _officialHolidays = officialHolidays?.ToHashSet() ?? [];
    }

    /// <summary>
    /// Default Iranian public-sector style: Friday weekly rest; no official holidays until configured.
    /// </summary>
    public static WorkingCalendar CreateDefaultIranian() =>
        new([DayOfWeek.Friday]);

    public IReadOnlyCollection<DayOfWeek> WeeklyRestDays => _weeklyRestDays;

    public IReadOnlyCollection<PersianDate> OfficialHolidays => _officialHolidays;

    public bool IsWorkingDay(PersianDate date)
    {
        var dayOfWeek = GetDayOfWeek(date);
        return !_weeklyRestDays.Contains(dayOfWeek) && !_officialHolidays.Contains(date);
    }

    public bool IsWorkingDay(Instant instant, TimeZoneInfo? timeZone = null)
    {
        var date = PersianCalendarConversion.ToPersianDate(instant, timeZone);
        return IsWorkingDay(date);
    }

    /// <summary>
    /// Counts inclusive working days from <paramref name="from"/> through <paramref name="to"/>.
    /// </summary>
    public int CountWorkingDays(PersianDate from, PersianDate to)
    {
        if (to < from)
        {
            throw new ArgumentException("End date must not be earlier than start date.", nameof(to));
        }

        var count = 0;
        for (var cursor = from; ; cursor = AddPersianDays(cursor, 1))
        {
            if (IsWorkingDay(cursor))
            {
                count++;
            }

            if (cursor == to)
            {
                break;
            }
        }

        return count;
    }

    public PersianDate AddWorkingDays(PersianDate start, int workingDays)
    {
        if (workingDays < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workingDays), workingDays, "Working days to add must be non-negative.");
        }

        if (workingDays == 0)
        {
            return start;
        }

        var cursor = start;
        var remaining = workingDays;
        while (remaining > 0)
        {
            cursor = AddPersianDays(cursor, 1);
            if (IsWorkingDay(cursor))
            {
                remaining--;
            }
        }

        return cursor;
    }

    private static DayOfWeek GetDayOfWeek(PersianDate date) => ToCivilDate(date).DayOfWeek;

    private static PersianDate AddPersianDays(PersianDate date, int days)
    {
        var shifted = Calendar.AddDays(ToCivilDate(date), days);
        return new PersianDate(Calendar.GetYear(shifted), Calendar.GetMonth(shifted), Calendar.GetDayOfMonth(shifted));
    }

    private static DateTime ToCivilDate(PersianDate date) =>
        Calendar.ToDateTime(date.Year, date.Month, date.Day, 0, 0, 0, 0);
}
