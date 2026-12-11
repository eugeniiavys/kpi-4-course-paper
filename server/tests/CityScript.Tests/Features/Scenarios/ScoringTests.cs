using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure.Routing;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Бал кандидата, кількість точок і фолбек маршрутизації.</summary>
public sealed class ScoringTests
{
    private static readonly IReadOnlyDictionary<string, float> NoTags = new Dictionary<string, float>();

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(5, 5)]
    [InlineData(6, 6)]
    [InlineData(8, 6)]
    [InlineData(12, 6)]
    public void PointCount_FollowsSpecFormula(int hours, int expected) =>
        Assert.Equal(expected, Params(duration: hours).PointCount);

    [Fact]
    public void Family_DoesNotGetBarsOrClubs_ButKeepsCinema()
    {
        var family = Params(company: Company.Family, interest: Interest.Nightlife);

        Assert.False(Scoring.IsAllowed(family, "bar"));
        Assert.False(Scoring.IsAllowed(family, "nightclub"));
        Assert.True(Scoring.IsAllowed(family, "cinema"));
        Assert.True(Scoring.IsAllowed(Params(company: Company.Friends), "bar"));
    }

    [Theory]
    [InlineData("Меморіал Вічної Слави", "monument", null)]
    [InlineData("Невідомому солдату", "monument", null)]
    [InlineData("Алея Героїв", "monument", null)]
    [InlineData("Склеп Качковських", "landmark", null)]
    [InlineData("Бабин Яр", "landmark", null)]
    [InlineData("Сквер пам'яті Святошинцям, що загинули в АТО", "park", null)]
    [InlineData("Леся Українка", "monument", "«Моги\u0301ла поетеси Лесі Українки» — пам'ятка історії")]
    [InlineData("Омега незламних", "monument", "Меморіальний знак \"Омега незламних\" на честь полеглих воїнів")]
    [InlineData("Дзеркальне поле", "monument", "Пам'ятник або меморіал у Шевченківському районі на алеї Праведників.")]
    public void RomanticAndInstagrammable_DoNotGetMournfulPlaces(string name, string category, string? description)
    {
        Assert.False(Scoring.IsAllowed(Params(atmosphere: Atmosphere.Romantic), category, name, description));
        Assert.False(Scoring.IsAllowed(Params(atmosphere: Atmosphere.Instagrammable), category, name, description));
        // Інші атмосфери меморіали не виключають: для історії й тихої прогулянки вони доречні.
        Assert.True(Scoring.IsAllowed(Params(atmosphere: Atmosphere.Introvert), category, name, description));
        Assert.True(Scoring.IsAllowed(Params(atmosphere: Atmosphere.HiddenGem), category, name, description));
    }

    [Theory]
    [InlineData("Липа Петра Могили", "landmark", "Ботанічна пам'ятка природи")]
    [InlineData("Музей Національного університету «Києво-Могилянська академія»", "museum", null)]
    [InlineData("Історико-меморіальний музей Михайла Грушевського", "museum", null)]
    [InlineData("Кіт Пантелеймон", "artwork", "Встановлено на добровільні пожертви киян у пам'ять про тварину, що загинула під час пожежі.")]
    [InlineData("Самеду Вургуну", "monument", "Пам'ятник або меморіал в Оболонському районі.")]
    [InlineData("Сквер Героїв Маріуполя", "park", null)]
    [InlineData("Монумент «Батьківщина-Мати»", "landmark", null)]
    public void RomanticAtmosphere_KeepsPlacesThatOnlyLookMournful(string name, string category, string? description) =>
        Assert.True(Scoring.IsAllowed(Params(atmosphere: Atmosphere.Romantic), category, name, description));

    [Fact]
    public void MatchingInterest_OutweighsMatchingAtmosphereOnly()
    {
        // Для пари романтика дає ще й company_fit — тут перевіряємо саму вагу інтересу проти атмосфери.
        var p = Params(company: Company.Solo, interest: Interest.Culture, atmosphere: Atmosphere.Romantic);
        var museum = Input(Interest.Culture, "museum");
        var romanticCafe = Input(Interest.Food, "cafe", new Dictionary<string, float> { ["romantic"] = 1f });

        Assert.True(Scoring.Score(p, museum) > Scoring.Score(p, romanticCafe));
    }

    [Fact]
    public void AtmosphereTag_RaisesScore_ByConfidence()
    {
        var p = Params(atmosphere: Atmosphere.HiddenGem);
        var plain = Scoring.Score(p, Input(Interest.Culture, "museum"));
        var gem = Scoring.Score(p, Input(Interest.Culture, "museum", new Dictionary<string, float> { ["hidden_gem"] = 0.8f }));

        Assert.Equal(0.25 * 0.8, gem - plain, 3);
    }

    [Fact]
    public void FreeBudget_GivesNoBudgetFitToPaidPlaces()
    {
        var p = Params(budget: 0);

        Assert.Equal(0.15, Scoring.Score(p, Input(Interest.Culture, "museum")) - Scoring.Score(p, Input(Interest.Culture, "museum", cost: 100)), 3);
    }

    [Fact]
    public void UnknownHours_LowerTheScore()
    {
        var p = Params();
        var known = Scoring.Score(p, Input(Interest.Culture, "museum"));
        var unknown = Scoring.Score(p, Input(Interest.Culture, "museum") with { HoursUnknown = true });

        Assert.Equal(known * Scoring.UnknownHoursFactor, unknown, 6);
    }

    [Fact]
    public void AnyChosenInterest_GetsFullInterestFit()
    {
        var p = Params() with { Interests = [Interest.Culture, Interest.Nature] };

        Assert.Equal(Scoring.Score(p, Input(Interest.Culture, "museum")), Scoring.Score(p, Input(Interest.Nature, "park")), 6);
        Assert.True(Scoring.Score(p, Input(Interest.Nature, "park")) > Scoring.Score(p, Input(Interest.History, "landmark")));
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(4, 2)]
    [InlineData(6, 3)]
    [InlineData(8, 4)]
    public void MaxFoodStops_IsOnePerTwoHours(int hours, int expected) =>
        Assert.Equal(expected, Params(duration: hours).MaxFoodStops);

    [Fact]
    public void Bars_AreFood_UnlessNightlifeIsChosen()
    {
        Assert.True(Params().BarsAreFood);
        Assert.False((Params() with { Interests = [Interest.Culture, Interest.Nightlife] }).BarsAreFood);
        Assert.True(Scoring.IsFoodPlace("bar", Interest.Nightlife, barsAreFood: true));
        Assert.False(Scoring.IsFoodPlace("bar", Interest.Nightlife, barsAreFood: false));
        Assert.True(Scoring.IsFoodPlace("cafe", Interest.Food, barsAreFood: false));
        Assert.False(Scoring.IsFoodPlace("cinema", Interest.Nightlife, barsAreFood: true));
    }

    [Fact]
    public void EstimateCost_PrefersAverageCheck()
    {
        Assert.Equal(350, Scoring.EstimateCost(350, 3));
        Assert.Equal(0, Scoring.EstimateCost(null, 0));
        Assert.Equal(500, Scoring.EstimateCost(null, 2));
    }

    [Fact]
    public void StraightLine_UsesDetourAndWalkingSpeed()
    {
        var a = new GeoPoint(50.45, 30.52);
        var b = new GeoPoint(50.459, 30.52); // ≈ 1 км на північ

        var matrix = StraightLineRouting.Table([a, b]);

        Assert.True(matrix.IsApproximate);
        Assert.InRange(matrix.Meters[0, 1], 1290, 1310);
        Assert.InRange(matrix.Seconds[0, 1], 1290 / (4.5 / 3.6), 1310 / (4.5 / 3.6));
        Assert.Equal(0, matrix.Seconds[0, 0]);
    }

    private static ScenarioParams Params(Company company = Company.Couple, Interest interest = Interest.Culture,
        Atmosphere atmosphere = Atmosphere.Romantic, int? budget = 1500, int duration = 4) =>
        new(company, [interest], atmosphere, budget, duration, WantEvent.Any, 50.45, 30.52, null, DateTime.UtcNow);

    private static ScoringInput Input(Interest interest, string category, IReadOnlyDictionary<string, float>? tags = null, int cost = 0) =>
        new(interest, category, tags ?? NoTags, cost, IsCurated: false, IsEvent: false, HoursUnknown: false, DistrictCode: null);
}
