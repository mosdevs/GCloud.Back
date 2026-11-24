using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Time;

public sealed class WorkingCalendarTests
{
    [Fact]
    public void Default_iranian_calendar_treats_friday_as_rest_day()
    {
        var calendar = WorkingCalendar.CreateDefaultIranian();

        // 1403/01/02 is a Thursday (2024-03-21); 1403/01/03 is a Friday (2024-03-22).
        var thursday = new PersianDate(1403, 1, 2);
        var friday = new PersianDate(1403, 1, 3);

        Assert.True(calendar.IsWorkingDay(thursday));
        Assert.False(calendar.IsWorkingDay(friday));
    }

    [Fact]
    public void Official_holiday_is_not_a_working_day_even_on_weekday()
    {
        var holiday = new PersianDate(1403, 1, 2);
        var calendar = new WorkingCalendar([DayOfWeek.Friday], [holiday]);

        Assert.False(calendar.IsWorkingDay(holiday));
    }

    [Fact]
    public void CountWorkingDays_skips_weekly_rest_and_holidays()
    {
        var holiday = new PersianDate(1403, 1, 4); // Saturday working day becomes holiday
        var calendar = new WorkingCalendar([DayOfWeek.Friday], [holiday]);

        // 1403/01/01 Wed work, 01/02 Thu work, 01/03 Fri rest, 01/04 Sat holiday, 01/05 Sun work.
        var count = calendar.CountWorkingDays(new PersianDate(1403, 1, 1), new PersianDate(1403, 1, 5));

        Assert.Equal(3, count);
    }

    [Fact]
    public void AddWorkingDays_advances_past_rest_days()
    {
        var calendar = WorkingCalendar.CreateDefaultIranian();
        var start = new PersianDate(1403, 1, 2); // Thursday

        var result = calendar.AddWorkingDays(start, 1);

        // Friday is rest, so next working day is Saturday 1403/01/04.
        Assert.Equal(new PersianDate(1403, 1, 4), result);
    }

    [Fact]
    public void Constructor_rejects_empty_or_full_week_rest_set()
    {
        Assert.Throws<ArgumentException>(() => new WorkingCalendar(Array.Empty<DayOfWeek>()));
        Assert.Throws<ArgumentException>(() => new WorkingCalendar(Enum.GetValues<DayOfWeek>()));
    }
}
