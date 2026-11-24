using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Time;

public sealed class PersianCalendarConversionTests
{
    [Theory]
    [InlineData(1403, 1, 1, 2024, 3, 20)]
    [InlineData(1403, 1, 31, 2024, 4, 19)]
    [InlineData(1403, 6, 31, 2024, 9, 21)]
    [InlineData(1403, 7, 1, 2024, 9, 22)]
    [InlineData(1403, 12, 29, 2025, 3, 19)]
    [InlineData(1403, 12, 30, 2025, 3, 20)]
    [InlineData(1402, 12, 29, 2024, 3, 19)]
    [InlineData(1399, 12, 30, 2021, 3, 20)]
    [InlineData(1400, 1, 1, 2021, 3, 21)]
    [InlineData(1404, 1, 1, 2025, 3, 21)]
    public void ToUtcInstant_maps_persian_midnight_iran_to_expected_gregorian_civil_day(
        int persianYear,
        int persianMonth,
        int persianDay,
        int gregorianYear,
        int gregorianMonth,
        int gregorianDay)
    {
        var date = new PersianDate(persianYear, persianMonth, persianDay);

        var instant = PersianCalendarConversion.ToUtcInstant(date, TimeOnly.MinValue);
        var iranLocal = TimeZoneInfo.ConvertTime(instant.UtcDateTimeOffset, PersianCalendarConversion.IranTimeZone);

        Assert.Equal(gregorianYear, iranLocal.Year);
        Assert.Equal(gregorianMonth, iranLocal.Month);
        Assert.Equal(gregorianDay, iranLocal.Day);
        Assert.Equal(0, iranLocal.Hour);
        Assert.Equal(0, iranLocal.Minute);
        Assert.Equal(TimeSpan.Zero, instant.UtcDateTimeOffset.Offset);
    }

    [Theory]
    [InlineData(1403, 1, 1, 2024, 3, 20)]
    [InlineData(1403, 12, 30, 2025, 3, 20)]
    [InlineData(1402, 12, 29, 2024, 3, 19)]
    public void ToPersianDate_round_trips_iran_midnight(
        int persianYear,
        int persianMonth,
        int persianDay,
        int gregorianYear,
        int gregorianMonth,
        int gregorianDay)
    {
        var iranMidnight = new DateTimeOffset(gregorianYear, gregorianMonth, gregorianDay, 0, 0, 0, TimeSpan.FromHours(3.5));
        var instant = Instant.FromDateTimeOffset(iranMidnight);

        var persian = PersianCalendarConversion.ToPersianDate(instant);

        Assert.Equal(new PersianDate(persianYear, persianMonth, persianDay), persian);
    }

    [Theory]
    [InlineData(1403, true)]
    [InlineData(1399, true)]
    [InlineData(1402, false)]
    [InlineData(1404, false)]
    public void IsLeapYear_matches_bcl_for_known_years(int year, bool expectedLeap)
    {
        Assert.Equal(expectedLeap, PersianCalendarConversion.IsLeapYear(year));
        Assert.Equal(expectedLeap ? 30 : 29, PersianCalendarConversion.GetDaysInMonth(year, 12));
    }

    [Fact]
    public void PersianDate_rejects_30_esfand_in_non_leap_year()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new PersianDate(1402, 12, 30));

        Assert.Equal("day", ex.ParamName);
    }

    [Fact]
    public void PersianDate_accepts_29_and_30_esfand_in_leap_year()
    {
        var day29 = new PersianDate(1403, 12, 29);
        var day30 = new PersianDate(1403, 12, 30);

        Assert.Equal(29, day29.Day);
        Assert.Equal(30, day30.Day);
    }

    [Theory]
    [InlineData(1403, 1, 31)]
    [InlineData(1403, 6, 31)]
    [InlineData(1403, 7, 30)]
    [InlineData(1403, 11, 30)]
    public void First_and_last_days_of_month_are_valid(int year, int month, int lastDay)
    {
        var first = new PersianDate(year, month, 1);
        var last = new PersianDate(year, month, lastDay);

        Assert.Equal(1, first.Day);
        Assert.Equal(lastDay, last.Day);
        Assert.Equal(lastDay, PersianCalendarConversion.GetDaysInMonth(year, month));
    }

    [Fact]
    public void First_day_of_next_month_follows_last_day_of_previous_month()
    {
        var endOfShahrivar = new PersianDate(1403, 6, 31);
        var startOfMehr = new PersianDate(1403, 7, 1);

        var endInstant = PersianCalendarConversion.StartOfPersianDayUtc(endOfShahrivar);
        var nextInstant = Instant.FromDateTimeOffset(endInstant.UtcDateTimeOffset.AddDays(1));

        Assert.Equal(startOfMehr, PersianCalendarConversion.ToPersianDate(nextInstant));
    }
}
