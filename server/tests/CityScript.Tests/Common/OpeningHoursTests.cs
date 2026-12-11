using CityScript.Api.Common.OpeningHours;

namespace CityScript.Tests.Common;

/// <summary>Тести парсера <see cref="OpeningHours"/> (базова підмножина OSM, spec §4.4).</summary>
public sealed class OpeningHoursTests
{
    // 2026-12-07 — понеділок.
    private static DateTime At(DayOfWeek day, int hour, int minute = 0) =>
        new DateTime(2026, 12, 7, hour, minute, 0).AddDays(((int)day + 6) % 7);

    [Fact]
    public void TwentyFourSeven_IsAlwaysOpen()
    {
        var hours = OpeningHours.TryParse("24/7")!;

        Assert.True(hours.IsAlwaysOpen);
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Sunday, 3)));
    }

    [Fact]
    public void DayRange_WithSingleInterval()
    {
        var hours = OpeningHours.TryParse("Mo-Fr 08:00-22:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Monday, 8)));
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Friday, 21, 59)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Friday, 22)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Saturday, 12)));
    }

    [Fact]
    public void DayList_WithSpaceAfterComma()
    {
        var hours = OpeningHours.TryParse("Mo-Fr 08:00-19:00; Sa, Su 10:00-19:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Sunday, 10)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Saturday, 19, 30)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Monday, 7)));
    }

    [Fact]
    public void SeveralRules_LaterRuleOverridesDays()
    {
        var hours = OpeningHours.TryParse("Mo-Su 10:00-22:00; Su off")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Saturday, 12)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Sunday, 12)));
    }

    [Fact]
    public void DayList_AndSeveralIntervals()
    {
        var hours = OpeningHours.TryParse("Mo-Fr 10:00-14:00,15:00-19:00; Sa,Su 11:00-17:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Tuesday, 13)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Tuesday, 14, 30)));
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Tuesday, 15)));
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Sunday, 16)));
    }

    [Fact]
    public void CommaBeforeDaySelector_StartsNewRule()
    {
        var hours = OpeningHours.TryParse("Mo-Fr 08:00-20:00, Sa 10:00-18:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Saturday, 11)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Saturday, 19)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Sunday, 11)));
    }

    [Fact]
    public void OvernightInterval_ContinuesIntoNextDay()
    {
        var hours = OpeningHours.TryParse("Fr,Sa 18:00-02:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Friday, 23)));
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Saturday, 1, 30)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Saturday, 2)));
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Sunday, 1)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Monday, 1)));
    }

    [Fact]
    public void DayRange_WrapsAroundWeek()
    {
        var hours = OpeningHours.TryParse("Fr-Mo 12:00-20:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Sunday, 13)));
        Assert.True(hours.IsOpenAt(At(DayOfWeek.Monday, 13)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Wednesday, 13)));
    }

    [Fact]
    public void TimesWithoutDays_ApplyToEveryDay()
    {
        var hours = OpeningHours.TryParse("09:00-24:00")!;

        Assert.True(hours.IsOpenAt(At(DayOfWeek.Wednesday, 23, 59)));
        Assert.False(hours.IsOpenAt(At(DayOfWeek.Wednesday, 8)));
    }

    [Fact]
    public void IsOpenDuring_RequiresWholeVisit()
    {
        var hours = OpeningHours.TryParse("Mo-Su 10:00-18:00")!;

        Assert.True(hours.IsOpenDuring(At(DayOfWeek.Monday, 16), TimeSpan.FromMinutes(120)));
        Assert.False(hours.IsOpenDuring(At(DayOfWeek.Monday, 17), TimeSpan.FromMinutes(90)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mo-Fr 09:00-18:00; PH off")]
    [InlineData("sunrise-sunset")]
    [InlineData("Jan-Mar Mo-Fr 10:00-16:00")]
    [InlineData("Mo-Fr 10:00+")]
    [InlineData("Mo-Fr 09:00-18:00 \"за домовленістю\"")]
    [InlineData("Mo-Fr")]
    public void UnsupportedSyntax_MeansUnknownHours(string? value)
    {
        Assert.Null(OpeningHours.TryParse(value));
    }
}
