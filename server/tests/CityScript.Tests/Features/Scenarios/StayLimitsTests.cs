using CityScript.Api.Features.Scenarios.Shared;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Адаптивне обмеження часу візиту за тривалістю сценарію.</summary>
public sealed class StayLimitsTests
{
    [Theory]
    [InlineData("museum", 90, 2, 45)]
    [InlineData("museum", 90, 3, 60)]
    [InlineData("museum", 90, 4, 75)]
    [InlineData("museum", 90, 5, 75)]
    [InlineData("museum", 90, 6, 90)]
    [InlineData("cafe", 40, 2, 40)]
    [InlineData("nightclub", 180, 2, 45)]
    [InlineData("theatre", 150, 2, 150)]
    [InlineData("cinema", 135, 3, 135)]
    public void VisitMinutes_IsCappedByDuration_ExceptTheatreAndCinema(string category, int visit, int hours, int expected) =>
        Assert.Equal(expected, StayLimits.VisitMinutes(category, visit, hours));

    [Fact]
    public void MaxStay_LimitsStretchingInShortScenarios()
    {
        Assert.Equal(60, StayLimits.MaxStayMinutes("park", 2));
        Assert.Equal(75, StayLimits.MaxStayMinutes("park", 5));
        Assert.Null(StayLimits.MaxStayMinutes("park", 6));
        Assert.Null(StayLimits.MaxStayMinutes("theatre", 2));
    }
}
