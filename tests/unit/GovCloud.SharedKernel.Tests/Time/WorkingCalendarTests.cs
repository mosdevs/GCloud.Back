using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Time;

public sealed class WorkingCalendarTests
{
    [Theory]
    [InlineData(1401, 6, 30, 1401, 6, 31)]
    [InlineData(1401, 1, 1, 1401, 1, 2)]
    [InlineData(1401, 1, 2, 1401, 1, 3)]
    public void Historical_dst_transitions_advance_by_civil_days(
        int year, int month, int day, int nextYear, int nextMonth, int nextDay)
    {
        var calendar = WorkingCalendar.CreateDefaultIranian();
        var start = new PersianDate(year, month, day);
        var next = new PersianDate(nextYear, nextMonth, nextDay);

        Assert.Equal(next, calendar.AddWorkingDays(start, 1));
        Assert.Equal(2, calendar.CountWorkingDays(start, next));
    }

    [Fact]
    public void Historical_autumn_transition_still_skips_rest_days_and_holidays()
    {
        var calendar = new WorkingCalendar([DayOfWeek.Friday], [new PersianDate(1401, 6, 31)]);

        Assert.Equal(new PersianDate(1401, 7, 2), calendar.AddWorkingDays(new PersianDate(1401, 6, 30), 1));
        Assert.Equal(2, calendar.CountWorkingDays(new PersianDate(1401, 6, 30), new PersianDate(1401, 7, 2)));
    }

    [Fact]
    public void CountWorkingDays_handles_the_last_supported_civil_date_without_advancing_past_it()
    {
        var bcl = new System.Globalization.PersianCalendar();
        var last = bcl.MaxSupportedDateTime;
        var date = new PersianDate(bcl.GetYear(last), bcl.GetMonth(last), bcl.GetDayOfMonth(last));
        var calendar = WorkingCalendar.CreateDefaultIranian();

        Assert.Equal(calendar.IsWorkingDay(date) ? 1 : 0, calendar.CountWorkingDays(date, date));
        Assert.Throws<ArgumentException>(() => calendar.AddWorkingDays(date, 1));
    }

    [Fact]
    public void Invalid_range_and_negative_working_days_are_rejected()
    {
        var calendar = WorkingCalendar.CreateDefaultIranian();
        var start = new PersianDate(1403, 1, 2);

        Assert.Throws<ArgumentException>(() => calendar.CountWorkingDays(start, new PersianDate(1403, 1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.AddWorkingDays(start, -1));
        Assert.Equal(start, calendar.AddWorkingDays(start, 0));
    }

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
