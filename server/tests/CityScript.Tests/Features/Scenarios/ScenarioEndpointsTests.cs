using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Routing;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Інтеграційні тести зрізів сценаріїв: генерація, перегляд, альтернативи, заміна; OSRM і LLM — фейки.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ScenarioEndpointsTests(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static readonly object CultureRequest = new
    {
        company = "Couple",
        interests = new[] { "Culture" },
        atmosphere = "Romantic",
        budgetPerPerson = 1500,
        durationHours = 4,
        start = new { districtCode = "podilskyi" },
        startAt = "2026-12-12T08:00:00Z",
    };

    [Fact]
    public async Task Generate_ReturnsThreeDifferentVariants_AndSavesThem()
    {
        await using var factory = await CreateSeededFactoryAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/scenarios/generate", CultureRequest);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<GenerateResponse>(Json);
        Assert.Null(body!.Notice);
        Assert.Equal(3, body.Variants.Count);
        Assert.All(body.Variants, v =>
        {
            Assert.Equal(4, v.Points.Count);
            Assert.False(v.RoutingIsApproximate);
            Assert.True(v.Route.Count >= 5);
            Assert.Contains(v.Points, p => p.Place.CategoryCode is "cafe" or "restaurant"); // ≥ 4 год — є «кухня»
            Assert.All(v.Points.Skip(1), p => Assert.InRange(p.WalkMinutesFromPrev, 0, 20));
            Assert.True(v.TotalCostUah <= 1500);
            Assert.Equal("Від «" + v.Points[0].Place.Name + "» до «" + v.Points[^1].Place.Name + "»", v.Title);
        });

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(3, await db.Scenarios.CountAsync(s => s.OwnerId == null));
        var log = await db.ScenarioRequests.SingleAsync();
        Assert.False(log.RoutingFallback);
        Assert.True(log.DurationMs >= 0);
    }

    [Fact]
    public async Task Generate_WithSeveralInterests_CoversEachOfThem()
    {
        await using var factory = await CreateSeededFactoryAsync();

        var body = await GenerateAsync(factory.CreateClient(), new
        {
            company = "Couple", interests = new[] { "Culture", "Nature" }, atmosphere = "Romantic", budgetPerPerson = 1500,
            durationHours = 4, start = new { districtCode = "podilskyi" }, startAt = "2026-12-12T08:00:00Z",
        });

        Assert.All(body.Variants, v =>
        {
            Assert.Contains(v.Points, p => p.Place.CategoryCode is "museum" or "gallery" or "theatre" or "arts_centre");
            Assert.Contains(v.Points, p => p.Place.CategoryCode == "park");
        });
    }

    [Fact]
    public async Task Generate_ZeroBudget_WithFoodInterest_StillBuildsFreeRoute()
    {
        await using var factory = await CreateSeededFactoryAsync();

        // Безкоштовних закладів харчування немає: обов'язкове покриття «їжі» раніше давало not_enough_places.
        var body = await GenerateAsync(factory.CreateClient(), new
        {
            company = "Friends", interests = new[] { "Food", "Nature" }, atmosphere = "Romantic", budgetPerPerson = 0,
            durationHours = 3, start = new { districtCode = "podilskyi" }, startAt = "2026-12-12T08:00:00Z",
        });

        Assert.NotEmpty(body.Variants);
        Assert.All(body.Variants, v => Assert.Equal(0, v.TotalCostUah));
    }

    [Fact]
    public async Task Generate_WinterEvening_HasNoParksOrViewpoints()
    {
        await using var factory = await CreateSeededFactoryAsync();

        // 15:00 UTC = 17:00 за Києвом у грудні; природа серед інтересів, але парки ввечері не пропонуються.
        var body = await GenerateAsync(factory.CreateClient(), new
        {
            company = "Couple", interests = new[] { "Culture", "Nature" }, atmosphere = "Romantic", budgetPerPerson = 1500,
            durationHours = 3, start = new { districtCode = "podilskyi" }, startAt = "2026-12-12T15:00:00Z",
        });

        Assert.NotEmpty(body.Variants);
        Assert.DoesNotContain(body.Variants.SelectMany(v => v.Points), p => p.Place.CategoryCode is "park" or "viewpoint");
    }

    [Fact]
    public async Task Generate_RejectsTooManyInterests()
    {
        await using var factory = await CreateSeededFactoryAsync();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/scenarios/generate", new
        {
            company = "Couple", interests = new[] { "Culture", "Nature", "History", "Food" }, atmosphere = "Romantic",
            budgetPerPerson = 1500, durationHours = 4, start = new { districtCode = "podilskyi" },
        });

        Assert.Contains(("interests", "out_of_range"), await ErrorFieldsAsync(response));
    }

    [Fact]
    public async Task Generate_UsesStraightLines_WhenOsrmIsDown()
    {
        await using var factory = await CreateSeededFactoryAsync(routing: new FakeRoutingClient(available: false));

        var body = await GenerateAsync(factory.CreateClient(), CultureRequest);

        Assert.NotEmpty(body.Variants);
        Assert.All(body.Variants, v => Assert.True(v.RoutingIsApproximate));
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<AppDbContext>().ScenarioRequests.SingleAsync()).RoutingFallback);
    }

    [Fact]
    public async Task Generate_ValidatesParameters()
    {
        await using var factory = await CreateSeededFactoryAsync();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/scenarios/generate", new
        {
            company = "Couple",
            interests = new[] { "Culture" },
            budgetPerPerson = 25000,
            durationHours = 0,
            start = new { lat = 48.0, lng = 30.5 },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = await ErrorFieldsAsync(response);
        Assert.Contains(("atmosphere", "not_null"), fields);
        Assert.Contains(("budgetPerPerson", "out_of_range"), fields);
        Assert.Contains(("durationHours", "out_of_range"), fields);
        Assert.Contains(("start", "outside_kyiv"), fields);
    }

    [Fact]
    public async Task Generate_RejectsStartOutsideDistricts_AndUnknownDistrict()
    {
        await using var factory = await CreateSeededFactoryAsync();
        var client = factory.CreateClient();

        // У bbox Києва, але поза полігонами районів.
        var outside = await client.PostAsJsonAsync("/api/scenarios/generate", WithStart(new { lat = 50.25, lng = 30.30 }));
        var unknown = await client.PostAsJsonAsync("/api/scenarios/generate", WithStart(new { districtCode = "atlantis" }));

        Assert.Contains(("start", "outside_kyiv"), await ErrorFieldsAsync(outside));
        Assert.Contains(("start.districtCode", "not_found"), await ErrorFieldsAsync(unknown));
    }

    [Fact]
    public async Task Generate_WantEventYes_PutsOneEventIntoEveryVariant()
    {
        await using var factory = await CreateSeededFactoryAsync();
        await AddEventAsync(factory, "Камерний концерт", new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc));

        var body = await GenerateAsync(factory.CreateClient(), WithWantEvent("Yes"));

        Assert.Null(body.Notice);
        Assert.All(body.Variants, v =>
        {
            var e = Assert.Single(v.Points, p => p.Place.Kind == "event");
            Assert.True(e.IsFixedTime);
            Assert.Equal(new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc), e.ArriveAt);
        });
    }

    [Fact]
    public async Task Generate_WantEventYes_AnchorsEventFromExtendedDistrictBuffer()
    {
        await using var factory = await CreateSeededFactoryAsync();
        await factory.AddDistrictAsync("shevchenkivskyi", 30.56, 50.44, 30.65, 50.48);
        var startsAt = new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Utc);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Місця Подолу закінчуються на 30.5155: кав'ярня за ≈ 1 км (звичайний буфер 1.75 км),
            // майданчик події за ≈ 2.1 км — лише в розширеному буфері подій (2.75 км).
            db.Locations.Add(new Location
            {
                Name = "Кав'ярня на межі", CategoryCode = "cafe", DistrictCode = "shevchenkivskyi",
                Point = KyivGeo.CreatePoint(50.46, 30.53), PriceLevel = 1, VisitMinutes = 45, Source = LocationSource.Manual,
            });
            var venue = new Location
            {
                Name = "Далека сцена", CategoryCode = "theatre", DistrictCode = "shevchenkivskyi",
                Point = KyivGeo.CreatePoint(50.46, 30.5455), PriceLevel = 2, VisitMinutes = 120, Source = LocationSource.Manual,
            };
            db.Locations.Add(venue);
            db.Events.Add(new Event
            {
                Title = "Концерт за буфером", Venue = venue, StartsAt = startsAt, EndsAt = startsAt.AddMinutes(90), PriceMin = 300,
                SourceId = SeedData.OsmSourceId, Status = EventStatus.Published, AtmosphereTags = ["romantic"], AtmosphereConfidence = 0.9f,
            });
            await db.SaveChangesAsync();
        }

        var body = await GenerateAsync(factory.CreateClient(), WithWantEvent("Yes"));

        Assert.Null(body.Notice);
        Assert.NotEmpty(body.Variants);
        Assert.All(body.Variants, v =>
        {
            var e = Assert.Single(v.Points, p => p.Place.Kind == "event");
            Assert.Equal(startsAt, e.ArriveAt);
            Assert.All(v.Points.Skip(1), p => Assert.InRange(p.WalkMinutesFromPrev, 0, 20));
        });
    }

    [Fact]
    public async Task Generate_WantEventYes_WithoutEvents_ReturnsNotice()
    {
        await using var factory = await CreateSeededFactoryAsync();

        var body = await GenerateAsync(factory.CreateClient(), WithWantEvent("Yes"));

        Assert.Equal("no_matching_events", body.Notice);
        Assert.NotEmpty(body.Variants);
        Assert.All(body.Variants.SelectMany(v => v.Points), p => Assert.Equal("location", p.Place.Kind));
    }

    [Fact]
    public async Task Generate_WantEventNo_NeverIncludesEvents()
    {
        await using var factory = await CreateSeededFactoryAsync();
        await AddEventAsync(factory, "Камерний концерт", new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc));

        var body = await GenerateAsync(factory.CreateClient(), WithWantEvent("No"));

        Assert.All(body.Variants.SelectMany(v => v.Points), p => Assert.Equal("location", p.Place.Kind));
    }

    [Fact]
    public async Task Generate_IsRateLimited()
    {
        await using var factory = await CreateSeededFactoryAsync(settings: new() { ["RateLimiting:GeneratePerMinute"] = "1" });
        var client = factory.CreateClient();

        var first = await client.PostAsJsonAsync("/api/scenarios/generate", CultureRequest);
        var second = await client.PostAsJsonAsync("/api/scenarios/generate", CultureRequest);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetScenario_ReturnsSavedVariant_Or404()
    {
        await using var factory = await CreateSeededFactoryAsync();
        var client = factory.CreateClient();
        var variant = (await GenerateAsync(client, CultureRequest)).Variants[0];

        var found = await client.GetFromJsonAsync<ScenarioDto>($"/api/scenarios/{variant.Id}", Json);
        var missing = await client.GetAsync($"/api/scenarios/{Guid.NewGuid()}");

        Assert.Equal(variant.Points.Select(p => p.Place.Id), found!.Points.Select(p => p.Place.Id));
        Assert.Equal([Interest.Culture], found.Params.Interests);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Alternatives_AndReplace_RecalculateTimeline()
    {
        await using var factory = await CreateSeededFactoryAsync();
        var client = factory.CreateClient();
        var variant = (await GenerateAsync(client, CultureRequest)).Variants[0];

        var alternatives = await client.GetFromJsonAsync<List<AlternativeDto>>(
            $"/api/scenarios/{variant.Id}/points/1/alternatives", Json);

        Assert.NotNull(alternatives);
        Assert.InRange(alternatives.Count, 1, 5);
        var inScenario = variant.Points.Select(p => p.Place.Id).ToHashSet();
        Assert.All(alternatives, a =>
        {
            Assert.DoesNotContain(a.Place.Id, inScenario);
            Assert.InRange(a.WalkMinutesFromPrev, 0, 20);
        });

        var replacement = alternatives[0].Place;
        var response = await client.PostAsJsonAsync($"/api/scenarios/{variant.Id}/points/1/replace", new { locationId = replacement.Id });
        var updated = await response.Content.ReadFromJsonAsync<ScenarioDto>(Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(replacement.Id, updated!.Points[1].Place.Id);
        Assert.Equal(variant.Points[0].Place.Id, updated.Points[0].Place.Id);
        Assert.Equal(updated.Points.Sum(p => p.EstCostUah), updated.TotalCostUah);
        for (var k = 1; k < updated.Points.Count; k++)
        {
            Assert.True(updated.Points[k].ArriveAt >= updated.Points[k - 1].ArriveAt.AddMinutes(updated.Points[k - 1].StayMinutes));
        }

        var duplicate = await client.PostAsJsonAsync($"/api/scenarios/{variant.Id}/points/0/replace", new { locationId = replacement.Id });
        Assert.Contains(("locationId", "duplicate"), await ErrorFieldsAsync(duplicate));

        var missingPoint = await client.GetAsync($"/api/scenarios/{variant.Id}/points/9/alternatives");
        Assert.Equal(HttpStatusCode.NotFound, missingPoint.StatusCode);
    }

    [Fact]
    public async Task Meta_ReturnsDictionariesAndQuestionnaire()
    {
        await using var factory = await CreateSeededFactoryAsync();

        using var json = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/api/meta"));
        var root = json.RootElement;

        Assert.Equal("podilskyi", root.GetProperty("districts")[0].GetProperty("code").GetString());
        Assert.Equal(SeedData.Categories.Length, root.GetProperty("categories").GetArrayLength());
        var questionnaire = root.GetProperty("questionnaire");
        Assert.Equal(6, questionnaire.GetProperty("interests").GetArrayLength());
        Assert.Equal(4, questionnaire.GetProperty("atmospheres").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, questionnaire.GetProperty("budgets")[4].GetProperty("value").ValueKind);
    }

    [Fact]
    public async Task GetLocation_ReturnsCard_ButHidesHidden()
    {
        await using var factory = await CreateSeededFactoryAsync();
        Guid visible, hidden;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            visible = (await db.Locations.FirstAsync(l => l.CategoryCode == "museum")).Id;
            var h = await db.Locations.FirstAsync(l => l.CategoryCode == "park");
            h.Status = LocationStatus.Rejected;
            await db.SaveChangesAsync();
            hidden = h.Id;
        }

        var client = factory.CreateClient();
        using var card = JsonDocument.Parse(await client.GetStringAsync($"/api/locations/{visible}"));
        var hiddenResponse = await client.GetAsync($"/api/locations/{hidden}");

        Assert.Equal("Музей", card.RootElement.GetProperty("category").GetProperty("name").GetString());
        Assert.Equal("placeholder", card.RootElement.GetProperty("photoSource").GetString());
        Assert.Equal(HttpStatusCode.NotFound, hiddenResponse.StatusCode);
    }

    [Fact]
    public async Task Generate_UsesOnlyPublishedLocations()
    {
        await using var factory = await CreateSeededFactoryAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Locations.Where(l => l.CategoryCode == "museum")
                .ExecuteUpdateAsync(u => u.SetProperty(l => l.Status, LocationStatus.Pending));
            await db.Locations.Where(l => l.CategoryCode == "gallery")
                .ExecuteUpdateAsync(u => u.SetProperty(l => l.Status, LocationStatus.Rejected));
        }

        var body = await GenerateAsync(factory.CreateClient(), CultureRequest);

        Assert.NotEmpty(body.Variants);
        Assert.All(body.Variants.SelectMany(v => v.Points), p => Assert.DoesNotContain(p.Place.CategoryCode, new[] { "museum", "gallery" }));
    }

    [Fact]
    public async Task GuestCleanup_DeletesOnlyOldUnsavedGuestScenarios()
    {
        await using var factory = await CreateSeededFactoryAsync();
        var variants = (await GenerateAsync(factory.CreateClient(), CultureRequest)).Variants;

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Scenarios.FindAsync(variants[0].Id);
        saved!.IsSaved = true;
        await db.SaveChangesAsync();

        var deleted = await GuestScenarioCleanup.DeleteExpiredAsync(db, DateTime.UtcNow.AddHours(25), CancellationToken.None);

        Assert.Equal(2, deleted);
        Assert.Equal(variants[0].Id, (await db.Scenarios.SingleAsync()).Id);
    }

    private async Task<ApiFactory> CreateSeededFactoryAsync(
        IRoutingClient? routing = null, Dictionary<string, string?>? settings = null)
    {
        var factory = new ApiFactory(postgres.ConnectionString, settings, services =>
        {
            services.AddSingleton(routing ?? new FakeRoutingClient());
            services.AddSingleton<ILlmClient>(FakeLlmClient.Failing());
        });
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        await SeedPlacesAsync(factory);
        return factory;
    }

    // Сітка місць навколо (50.46, 30.51) з кроком ~250 м: культура, кухня, природа, нічне життя.
    internal static async Task SeedPlacesAsync(ApiFactory factory)
    {
        string[] categories = ["museum", "gallery", "theatre", "arts_centre", "cafe", "restaurant", "park", "bar", "museum", "gallery", "cafe", "viewpoint"];
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var defaults = await db.Categories.ToDictionaryAsync(c => c.Code);
        for (var i = 0; i < categories.Length * 2; i++)
        {
            var category = defaults[categories[i % categories.Length]];
            var location = new Location
            {
                Name = $"{category.NameUk} {i}",
                CategoryCode = category.Code,
                DistrictCode = "podilskyi",
                Point = KyivGeo.CreatePoint(50.455 + i % 6 * 0.0022, 30.505 + i / 6 * 0.0035),
                PriceLevel = category.DefaultPriceLevel,
                VisitMinutes = category.DefaultVisitMinutes,
                Source = LocationSource.Manual,
                AtmosphereConfidence = 0.9f,
            };
            if (i % 3 == 0)
            {
                location.Tags.Add(new LocationTag { TagCode = "romantic", Confidence = 0.9f, Source = TagSource.Admin });
            }

            db.Locations.Add(location);
        }

        await db.SaveChangesAsync();
    }

    private static async Task AddEventAsync(ApiFactory factory, string title, DateTime startsAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var venue = await db.Locations.FirstAsync(l => l.CategoryCode == "theatre");
        db.Events.Add(new Event
        {
            Title = title,
            VenueId = venue.Id,
            StartsAt = startsAt,
            EndsAt = startsAt.AddMinutes(90),
            PriceMin = 300,
            SourceId = SeedData.OsmSourceId,
            Status = EventStatus.Published,
            AtmosphereTags = ["romantic"],
            AtmosphereConfidence = 0.9f,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<GenerateResponse> GenerateAsync(HttpClient client, object request)
    {
        var response = await client.PostAsJsonAsync("/api/scenarios/generate", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GenerateResponse>(Json))!;
    }

    private static async Task<List<(string Field, string Code)>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("errors").EnumerateArray()
            .Select(e => (e.GetProperty("field").GetString()!, e.GetProperty("code").GetString()!)).ToList();
    }

    private static object WithStart(object start) => new
    {
        company = "Couple", interests = new[] { "Culture" }, atmosphere = "Romantic", budgetPerPerson = 1500, durationHours = 4, start,
    };

    private static object WithWantEvent(string wantEvent) => new
    {
        company = "Couple", interests = new[] { "Culture" }, atmosphere = "Romantic", budgetPerPerson = 1500, durationHours = 4,
        wantEvent, start = new { districtCode = "podilskyi" }, startAt = "2026-12-12T08:00:00Z",
    };

    private sealed record GenerateResponse(List<ScenarioDto> Variants, string? Notice);

    private sealed record AlternativeDto(PlaceDto Place, int WalkMinutesFromPrev, int? WalkMinutesToNext, int EstCostUah, double Score);
}
