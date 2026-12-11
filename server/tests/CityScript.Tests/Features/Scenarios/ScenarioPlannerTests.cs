using CityScript.Api.Common.Geo;
using CityScript.Api.Common.OpeningHours;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure.Routing;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Генератор маршрутів (spec §4.1, кроки 5–6) на фіксованій матриці часу — без БД і OSRM.</summary>
public sealed class ScenarioPlannerTests
{
    // 08:00 UTC = 10:00 за Києвом (грудень, UTC+2).
    private static readonly DateTime Start = new(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void BuildsThreeVariants_ThatDifferByAtLeastHalfOfPoints()
    {
        var candidates = Enumerable.Range(0, 12)
            .Select(i => Place($"Музей {i}", $"cat{i % 6}", Interest.Culture, 0.9 - i * 0.01)).ToList();

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 4));

        Assert.Equal(3, routes.Count);
        Assert.All(routes, r => Assert.Equal(4, r.Stops.Count));
        for (var a = 0; a < routes.Count; a++)
        {
            for (var b = a + 1; b < routes.Count; b++)
            {
                var common = routes[a].Stops.Select(s => s.Candidate).Intersect(routes[b].Stops.Select(s => s.Candidate)).Count();
                Assert.True(common <= 2, $"варіанти {a} і {b} мають {common} спільних точок");
            }
        }
    }

    [Fact]
    public void NeverWalksMoreThan20MinutesBetweenPoints()
    {
        var candidates = Enumerable.Range(0, 8).Select(i => Place($"М{i}", $"c{i}", Interest.Culture, 0.5)).ToList();
        candidates[0] = candidates[0] with { Score = 1.0 }; // найкраще місце, але до нього 25 хв звідусіль
        var matrix = Uniform(candidates.Count, 6, (i, j) => i == 1 || j == 1 ? 25 : null);

        var routes = ScenarioPlanner.BuildVariants(candidates, matrix, Options(points: 4));

        Assert.NotEmpty(routes);
        Assert.All(routes.SelectMany(r => r.Stops), s => Assert.True(s.WalkSeconds <= 20 * 60));
        Assert.DoesNotContain(routes.SelectMany(r => r.Stops), s => s.Candidate == 0);
    }

    [Fact]
    public void RespectsBudget_AndCategoryLimit()
    {
        var candidates = new List<Candidate>
        {
            Place("Дорогий ресторан", "restaurant", Interest.Food, 1.0, cost: 900),
            Place("Музей A", "museum", Interest.Culture, 0.8, cost: 100),
            Place("Музей B", "museum", Interest.Culture, 0.8, cost: 100),
            Place("Музей C", "museum", Interest.Culture, 0.8, cost: 100),
            Place("Галерея", "gallery", Interest.Culture, 0.6, cost: 0),
            Place("Парк", "park", Interest.Nature, 0.4, cost: 0),
        };

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 4, budget: 500));

        Assert.NotEmpty(routes);
        Assert.All(routes, r =>
        {
            Assert.True(r.TotalCost <= 500);
            Assert.True(r.Stops.Count(s => candidates[s.Candidate].CategoryCode == "museum") <= 2);
        });
    }

    [Fact]
    public void IncludesFood_WhenRequired()
    {
        var candidates = Enumerable.Range(0, 8).Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.9)).ToList();
        candidates.Add(Place("Кав'ярня", "cafe", Interest.Food, 0.2, cost: 150));
        candidates.Add(Place("Їдальня", "restaurant", Interest.Food, 0.2, cost: 250));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 4, requireFood: true));

        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.Contains(r.Stops, s => candidates[s.Candidate].Interest == Interest.Food));
    }

    [Fact]
    public void SkipsPlacesClosedDuringVisit()
    {
        var candidates = Enumerable.Range(0, 6).Select(i => Place($"М{i}", $"c{i}", Interest.Culture, 0.5)).ToList();
        candidates.Add(Place("Вечірній бар", "bar", Interest.Culture, 1.0, hours: "Mo-Su 18:00-23:00"));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 3));

        Assert.DoesNotContain(routes.SelectMany(r => r.Stops), s => candidates[s.Candidate].Name == "Вечірній бар");
    }

    [Fact]
    public void RequiredEvent_IsInEveryVariant_AtItsFixedTime()
    {
        var candidates = Enumerable.Range(0, 10).Select(i => Place($"М{i}", $"c{i}", Interest.Culture, 0.7)).ToList();
        var concertStart = Start.AddMinutes(90);
        candidates.Add(Event("Концерт", concertStart));
        candidates.Add(Event("Лекція", Start.AddMinutes(100)));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 4, requireEvent: true));

        Assert.Equal(3, routes.Count);
        Assert.All(routes, r =>
        {
            var stop = Assert.Single(r.Stops, s => candidates[s.Candidate].IsEvent);
            Assert.Equal(candidates[stop.Candidate].FixedStartUtc, stop.StartUtc);
            Assert.True(stop.ArriveUtc <= stop.StartUtc);
            Assert.True(stop.StartUtc - stop.ArriveUtc <= TimeSpan.FromMinutes(30));
        });
    }

    [Fact]
    public void FallsBackToFewerPoints_WhenNotEnoughReachable()
    {
        var candidates = Enumerable.Range(0, 4).Select(i => Place($"М{i}", $"c{i}", Interest.Culture, 0.5)).ToList();
        // До кандидатів 2 і 3 — понад 20 хв звідусіль: повний маршрут із 4 точок не скласти.
        var matrix = Uniform(candidates.Count, 5, (i, j) => i >= 3 || j >= 3 ? 30 : null);

        var route = ScenarioPlanner.BuildVariants(candidates, matrix, Options(points: 4), variants: 1).Single();

        Assert.Equal(2, route.Stops.Count);
    }

    [Fact]
    public void StretchesStays_ToFillChosenDuration_WithoutExceedingIt()
    {
        var candidates = Enumerable.Range(0, 6).Select(i => Place($"М{i}", $"c{i}", Interest.Culture, 0.5, visit: 40)).ToList();

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 3, minutes: 240), variants: 1).Single();

        Assert.True(route.Stops.All(s => s.StayMinutes > 40));
        Assert.True(route.EndUtc <= Start.AddMinutes(240));
    }

    [Fact]
    public void IsDeterministic()
    {
        var candidates = Enumerable.Range(0, 15).Select(i => Place($"М{i}", $"c{i % 5}", Interest.Culture, 0.5 + i % 3 * 0.1)).ToList();
        var matrix = Uniform(candidates.Count, 4, (i, j) => (i * 7 + j * 3) % 11 + 2);

        var first = ScenarioPlanner.BuildVariants(candidates, matrix, Options(points: 4));
        var second = ScenarioPlanner.BuildVariants(candidates, matrix, Options(points: 4));

        Assert.Equal(first.Select(r => r.Stops.Select(s => s.Candidate)), second.Select(r => r.Stops.Select(s => s.Candidate)));
    }

    [Theory]
    [InlineData(120, 2)]
    [InlineData(240, 4)]
    [InlineData(360, 5)]
    public void FoodPlaces_AtMostOnePerTwoHours_NeverFirstOrInARow(int minutes, int points)
    {
        // Заклади харчування мають найвищий бал — без правил маршрут складався б із самих кав'ярень.
        var candidates = Enumerable.Range(0, 8).Select(i => Place($"Кав'ярня {i}", i % 2 == 0 ? "cafe" : "restaurant", Interest.Food, 1.0)).ToList();
        candidates.AddRange(Enumerable.Range(0, 3).Select(i => Place($"Бар {i}", "bar", Interest.Nightlife, 1.0)));
        candidates.AddRange(Enumerable.Range(0, 8).Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.4)));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points, minutes: minutes));

        Assert.NotEmpty(routes);
        Assert.All(routes, r =>
        {
            var food = r.Stops.Select(s => IsFood(candidates[s.Candidate])).ToList();
            Assert.Equal(points, food.Count);
            Assert.InRange(food.Count(f => f), 1, minutes / 120);
            Assert.False(food[0], "заклад харчування першою точкою");
            Assert.DoesNotContain(food.Zip(food.Skip(1)), pair => pair.First && pair.Second);
        });
    }

    [Fact]
    public void Bars_AreNotLimited_WhenNightlifeIsChosen()
    {
        var candidates = Enumerable.Range(0, 6).Select(i => Place($"Бар {i}", i < 3 ? "bar" : "pub", Interest.Nightlife, 1.0)).ToList();
        candidates.AddRange(Enumerable.Range(0, 4).Select(i => Place($"Сквер {i}", $"g{i}", Interest.Nature, 0.2)));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 4, minutes: 240) with { BarsAreFood = false }, variants: 1).Single();

        Assert.True(route.Stops.Count(s => candidates[s.Candidate].Interest == Interest.Nightlife) >= 3);
    }

    [Fact]
    public void EveryChosenInterest_IsRepresented()
    {
        var candidates = Enumerable.Range(0, 10).Select(i => Place($"Музей {i}", $"c{i}", Interest.Culture, 0.9)).ToList();
        candidates.Add(Place("Парк", "park", Interest.Nature, 0.3));
        candidates.Add(Place("Сквер", "square", Interest.Nature, 0.3));
        candidates.Add(Place("Пам'ятник", "monument", Interest.History, 0.25));
        candidates.Add(Place("Брама", "landmark", Interest.History, 0.25));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 4) with { CoverInterests = [Interest.Culture, Interest.Nature, Interest.History] });

        Assert.Equal(3, routes.Count);
        Assert.All(routes, r =>
        {
            var interests = r.Stops.Select(s => candidates[s.Candidate].Interest).ToHashSet();
            Assert.Superset(new HashSet<Interest> { Interest.Culture, Interest.Nature, Interest.History }, interests);
        });
    }

    [Fact]
    public void CoversAsManyInterestsAsSlotsAllow()
    {
        var candidates = new List<Candidate>
        {
            Place("Музей", "museum", Interest.Culture, 0.9),
            Place("Парк", "park", Interest.Nature, 0.3),
            Place("Брама", "landmark", Interest.History, 0.3),
        };

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 2, minutes: 120) with { CoverInterests = [Interest.Culture, Interest.Nature, Interest.History] }, variants: 1).Single();

        Assert.Equal(2, route.Stops.Select(s => candidates[s.Candidate].Interest).Distinct().Count());
    }

    [Theory]
    [InlineData(240, 4, 2)]
    [InlineData(360, 5, 2)]
    public void FoodPlace_GoesToTheEnd_OrMiddleOfLongScenario(int minutes, int points, int earliest)
    {
        var candidates = Enumerable.Range(0, 8).Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.6)).ToList();
        candidates.Add(Place("Кав'ярня", "cafe", Interest.Food, 0.6));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points, requireFood: true, minutes: minutes), variants: 1).Single();

        var foodIndex = route.Stops.ToList().FindIndex(s => candidates[s.Candidate].CategoryCode == "cafe");
        Assert.True(foodIndex >= earliest, $"кав'ярня на позиції {foodIndex}");
    }

    [Fact]
    public void ColdSeasonEvening_SkipsParksAndViewpoints()
    {
        // 15:00 UTC = 17:00 за Києвом, грудень: парки й оглядові майданчики — найкращі за балом, але вже темно.
        var evening = new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);
        var candidates = new List<Candidate>
        {
            Place("Парк", "park", Interest.Nature, 1.0),
            Place("Оглядовий майданчик", "viewpoint", Interest.Architecture, 1.0),
            Place("Музей", "museum", Interest.Culture, 0.5),
            Place("Галерея", "gallery", Interest.Culture, 0.5),
            Place("Театр", "theatre", Interest.Culture, 0.5),
        };

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            new BuildOptions(evening, 180, null, 3, false, false), variants: 1);

        var route = Assert.Single(routes);
        Assert.DoesNotContain(route.Stops, s => candidates[s.Candidate].CategoryCode is "park" or "viewpoint");
    }

    [Theory]
    [InlineData(2026, 12, 12, 8, true)]   // грудень, 10:00 за Києвом — ще світло
    [InlineData(2026, 12, 12, 15, false)] // грудень, 17:00
    [InlineData(2026, 3, 20, 16, false)]  // березень, 18:00
    [InlineData(2026, 7, 10, 16, true)]   // липень, 19:00 — тепло й світло
    public void Seasonality_AllowsOutdoorPlaces_OnlyBeforeWinterEvening(int year, int month, int day, int utcHour, bool allowed)
    {
        var at = new DateTime(year, month, day, utcHour, 0, 0, DateTimeKind.Utc);

        Assert.Equal(allowed, Seasonality.IsSuitable("park", at));
        Assert.True(Seasonality.IsSuitable("museum", at));
    }

    [Fact]
    public void UncoveredInterestBonus_PicksSecondInterest_WhileItIsStillOpen()
    {
        // Зоопарк відкритий лише до полудня. Без бонусу beam після першого музею заповнюють пари сильніших музеїв,
        // а на останньому кроці зоопарк уже зачинено — обраний інтерес лишився б непокритим (маршруту немає).
        var candidates = Enumerable.Range(0, 10).Select(i => Place($"Музей {i}", $"m{i}", Interest.Culture, 0.8)).ToList();
        candidates.Add(Place("Зоопарк", "zoo", Interest.Nature, 0.5, hours: "Mo-Su 10:00-12:00"));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 3, minutes: 180) with { CoverInterests = [Interest.Culture, Interest.Nature] }, variants: 1).Single();

        // Без бонусу планувальник відступив би до маршруту з 2 точок.
        Assert.Equal(3, route.Stops.Count);
        Assert.Contains(route.Stops, s => candidates[s.Candidate].Interest == Interest.Nature);
    }

    [Fact]
    public void BorderRoute_StartsInSelectedDistrict_AndCrossesIntoNeighbour()
    {
        // Сусідній район — за 400 м (5 хв) від першої точки; найкраща за балом точка маршруту саме там.
        var candidates = new List<Candidate>
        {
            Place("Головний корпус", "architecture", Interest.Architecture, 0.6),
            Place("Парк за межею району", "park", Interest.Nature, 0.9) with { IsInSelectedDistrict = false },
        };
        var matrix = Uniform(candidates.Count, 5, (i, j) => (i, j) is (1, 2) or (2, 1) ? 400.0 / 75 : null);

        var route = ScenarioPlanner.BuildVariants(candidates, matrix, Options(points: 2, minutes: 120), variants: 1).Single();

        Assert.Equal(2, route.Stops.Count);
        Assert.True(candidates[route.Stops[0].Candidate].IsInSelectedDistrict);
        Assert.False(candidates[route.Stops[1].Candidate].IsInSelectedDistrict);
        Assert.Equal(400, route.Stops[1].WalkMeters, precision: 0);
    }

    [Fact]
    public void NeverStartsOutsideSelectedDistrict()
    {
        var candidates = Enumerable.Range(0, 6)
            .Select(i => Place($"Чужий музей {i}", $"m{i}", Interest.Culture, 1.0) with { IsInSelectedDistrict = false }).ToList();
        candidates.Add(Place("Скромна галерея району", "gallery", Interest.Culture, 0.2));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 3, minutes: 180));

        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.Equal("Скромна галерея району", candidates[r.Stops[0].Candidate].Name));
        Assert.Empty(ScenarioPlanner.BuildVariants(candidates.Take(6).ToList(), Uniform(6, 5), Options(points: 3, minutes: 180)));
    }

    [Fact]
    public void LongCrossDistrictWalk_IsPenalized()
    {
        // Однакові місця сусіднього району: до одного 6 хв, до іншого 18 хв — beam бере ближче.
        var candidates = new List<Candidate>
        {
            Place("Старт району", "architecture", Interest.Architecture, 0.8),
            Place("Близький сусід", "gallery", Interest.Culture, 0.8) with { IsInSelectedDistrict = false },
            Place("Далекий сусід", "museum", Interest.Culture, 0.85) with { IsInSelectedDistrict = false },
        };
        var matrix = Uniform(candidates.Count, 5, (i, j) => (i, j) switch
        {
            (1, 2) or (2, 1) => 6,
            (1, 3) or (3, 1) => 18,
            _ => null,
        });

        var route = ScenarioPlanner.BuildVariants(candidates, matrix, Options(points: 2, minutes: 120), variants: 1).Single();

        Assert.Equal("Близький сусід", candidates[route.Stops[1].Candidate].Name);
    }

    [Fact]
    public void LongRoute_FillsChosenDuration_AndIncludesFood()
    {
        // 4 год, 3 точки за формулою, короткі візити (30 хв, подовження до 45): трьох точок замало — < 75 % часу.
        // Кухню не вимагаємо явно (requireFood: false): її має привести бонус за їжу на довгому маршруті з бюджетом.
        var candidates = Enumerable.Range(0, 8)
            .Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.9, visit: 30)).ToList();
        // Типовий розрив балів: «їжа» не серед інтересів → interest_fit 0.15 замість 1 (−0.3 до балу).
        candidates.Add(Place("Кав'ярня", "cafe", Interest.Food, 0.6, visit: 40, cost: 150));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 3, budget: 600, minutes: 240), variants: 1);

        var route = Assert.Single(routes);
        var minutes = (route.EndUtc - Start).TotalMinutes;
        Assert.InRange(minutes, 0.75 * 240, 240);
        Assert.Contains(route.Stops, s => IsFood(candidates[s.Candidate]));
    }

    [Fact]
    public void ZeroBudget_GetsNoFoodBonus()
    {
        var candidates = Enumerable.Range(0, 8)
            .Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.9, visit: 30)).ToList();
        candidates.Add(Place("Безкоштовна вода", "cafe", Interest.Food, 0.4, visit: 40));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 4, budget: 0, minutes: 240), variants: 1).Single();

        Assert.DoesNotContain(route.Stops, s => IsFood(candidates[s.Candidate]));
    }

    [Fact]
    public void SeveralInterests_AtMostOneParkPerRoute()
    {
        // Парки й природні місця — найкращі за балом, але обрано ще й культуру: зелена точка лише одна.
        var candidates = new List<Candidate>
        {
            Place("Парк 1", "park", Interest.Nature, 1.0),
            Place("Парк 2", "park", Interest.Nature, 1.0),
            Place("Сквер", "park", Interest.Nature, 0.95),
            Place("Урочище", "nature", Interest.Nature, 0.95),
        };
        candidates.AddRange(Enumerable.Range(0, 6).Select(i => Place($"Музей {i}", $"m{i}", Interest.Culture, 0.5)));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 4, minutes: 240) with { CoverInterests = [Interest.Nature, Interest.Culture], MaxGreenStops = 1 });

        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.Single(r.Stops, s => Scoring.IsGreenSpace(candidates[s.Candidate].CategoryCode)));
    }

    [Fact]
    public void OnlyNatureChosen_KeepsSeveralParks()
    {
        Assert.Null(Params([Interest.Nature]).MaxGreenStops);
        Assert.Equal(1, Params([Interest.Nature, Interest.Culture]).MaxGreenStops);
        Assert.Equal(1, Params([Interest.History]).MaxGreenStops);
    }

    [Theory]
    [InlineData(300, 5)]
    [InlineData(360, 6)]
    public void LongRoute_GetsSecondDistinctFoodStop_AtLeastTwoHoursAfterFirst(int minutes, int points)
    {
        var candidates = Enumerable.Range(0, 8).Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.6)).ToList();
        candidates.Add(Place("Кав'ярня", "cafe", Interest.Food, 0.5, cost: 150));
        candidates.Add(Place("Бістро", "restaurant", Interest.Food, 0.5, cost: 400));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points, budget: 1000, requireFood: true, minutes: minutes), variants: 1).Single();

        var food = route.Stops.Where(s => IsFood(candidates[s.Candidate])).ToList();
        Assert.Equal(2, food.Count);
        Assert.NotEqual(candidates[food[0].Candidate].CategoryCode, candidates[food[1].Candidate].CategoryCode);
        Assert.True(food[1].StartUtc - food[0].StartUtc >= TimeSpan.FromHours(2));
        Assert.True(route.TotalCost <= 1000);
    }

    [Fact]
    public void ShortRoute_OrZeroBudget_KeepsSingleFoodStop()
    {
        var candidates = Enumerable.Range(0, 8).Select(i => Place($"Пам'ятка {i}", $"h{i}", Interest.History, 0.6)).ToList();
        candidates.Add(Place("Кав'ярня", "cafe", Interest.Food, 0.5, cost: 150));
        candidates.Add(Place("Бістро", "restaurant", Interest.Food, 0.5, cost: 400));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 4, budget: 1000, requireFood: true, minutes: 240), variants: 1).Single();

        Assert.Single(route.Stops, s => IsFood(candidates[s.Candidate]));
    }

    [Fact]
    public void PlaceClosingTenMinutesAfterVisit_IsSkipped()
    {
        // Старт 10:00 за Києвом, перехід 5 хв, візит 45 хв: кінець о 10:50, а музей зачиняється об 11:00 — запас < 20 хв.
        var candidates = Enumerable.Range(0, 6).Select(i => Place($"М{i}", $"c{i}", Interest.Culture, 0.5)).ToList();
        candidates.Add(Place("Музей до 11:00", "museum", Interest.Culture, 1.0, hours: "Mo-Su 09:00-11:00"));

        var routes = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5), Options(points: 3, minutes: 180));

        Assert.NotEmpty(routes);
        Assert.DoesNotContain(routes.SelectMany(r => r.Stops), s => candidates[s.Candidate].Name == "Музей до 11:00");
    }

    [Fact]
    public void ClosingBuffer_IsTwentyMinutes_AndIgnoredForAlwaysOpenOrUnknownHours()
    {
        var hours = OpeningHours.TryParse("Mo-Su 09:00-11:00");
        var at10 = Start; // 10:00 за Києвом

        Assert.False(StayLimits.FitsOpeningHours(hours, at10, 50)); // до закриття 10 хв
        Assert.True(StayLimits.FitsOpeningHours(hours, at10, 40));  // рівно 20 хв
        Assert.True(StayLimits.FitsOpeningHours(OpeningHours.TryParse("24/7"), at10, 600));
        Assert.True(StayLimits.FitsOpeningHours(null, at10, 600));
    }

    [Fact]
    public void RequiredEvent_ShortensPreviousStay_ToMakeItOnTime()
    {
        // Одна точка перед подією: 90 хв візиту + 10 хв переходу = 100 хв, а подія — через 80 хв після старту.
        var candidates = new List<Candidate> { Place("Музей", "museum", Interest.Culture, 0.8, visit: 90) };
        var concert = Start.AddMinutes(80);
        candidates.Add(Event("Концерт", concert));

        var route = ScenarioPlanner.BuildVariants(candidates, Uniform(candidates.Count, 5),
            Options(points: 2, requireEvent: true, minutes: 240), variants: 1).Single();

        var stop = Assert.Single(route.Stops, s => candidates[s.Candidate].IsEvent);
        Assert.Equal(concert, stop.StartUtc);
        Assert.InRange(route.Stops[0].StayMinutes, 60, 89);
    }

    private static ScenarioParams Params(IReadOnlyList<Interest> interests) =>
        new(Company.Solo, interests, Atmosphere.HiddenGem, null, 4, WantEvent.Any, 50.45, 30.52, null, Start);

    private static bool IsFood(Candidate c) => Scoring.IsFoodPlace(c.CategoryCode, c.Interest, barsAreFood: true);

    private static BuildOptions Options(int points, int? budget = null, bool requireFood = false, bool requireEvent = false, int minutes = 300) =>
        new(Start, minutes, budget, points, requireFood, requireEvent);

    private static Candidate Place(string name, string category, Interest interest, double score,
        int visit = 45, int cost = 0, string? hours = null) => new()
    {
        LocationId = Guid.NewGuid(),
        Name = name,
        CategoryCode = category,
        Interest = interest,
        Score = score,
        VisitMinutes = visit,
        CostUah = cost,
        Hours = OpeningHours.TryParse(hours),
        Point = new GeoPoint(50.45, 30.52),
    };

    private static Candidate Event(string name, DateTime startsAt) => new()
    {
        EventId = Guid.NewGuid(),
        Name = name,
        CategoryCode = "theatre",
        Interest = Interest.Culture,
        Score = 0.5,
        VisitMinutes = 90,
        FixedStartUtc = startsAt,
        Point = new GeoPoint(50.45, 30.52),
    };

    // Індекс 0 — старт; override(i, j) повертає хвилини для окремих пар (null — типове значення).
    private static RouteMatrix Uniform(int candidates, double minutes, Func<int, int, double?>? @override = null)
    {
        var n = candidates + 1;
        var seconds = new double[n, n];
        var meters = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var m = i == j ? 0 : @override?.Invoke(i, j) ?? minutes;
                seconds[i, j] = m * 60;
                meters[i, j] = m * 75;
            }
        }

        return new RouteMatrix(seconds, meters, IsApproximate: false);
    }
}
