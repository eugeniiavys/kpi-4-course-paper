using System.Text.Json;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.ImportOsm;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Ingestion;

/// <summary>
/// Інтеграційні тести зрізу <see cref="ImportOsm"/>: Overpass — з кешу (без мережі), LLM — фейк.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ImportOsmTests(PostgresFixture postgres) : IDisposable
{
    private readonly string _cacheDir = Directory.CreateTempSubdirectory("overpass-test").FullName;

    [Fact]
    public async Task Import_IsIdempotent_FiltersQuality_SkipsManualDuplicates_AndTagsNewPlaces()
    {
        var llm = FakeLlmClient.TagEveryPlace("cozy");
        await using var factory = CreateFactory(llm);
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        await AddManualLocationAsync(factory, "Кав'ярня Сенс", 50.4600, 30.5100);

        WriteCache(
            Node(1, 50.4601, 30.5101, ("amenity", "cafe"), ("name", "Кав'ярня Сенс"), ("wikidata", "Q1")), // ручний дублікат (~13 м)
            Node(2, 50.4700, 30.5200, ("amenity", "bar"), ("name", "Бар Тест"), ("wikidata", "Q2")),
            Node(3, 50.3000, 30.7000, ("amenity", "cafe"), ("name", "Поза районом"), ("wikidata", "Q3")),
            Way(4, 50.4500, 30.5000, ("leisure", "park"), ("name", "Парк Тест")),
            Fresh(5, 50.4612, 30.5100, ("amenity", "cafe"), ("name", "Кав'ярня Сенс"), ("website", "https://sens.ua"),
                ("opening_hours", "Mo-Su 09:00-21:00")), // та сама назва, але за ~130 м
            Node(6, 50.4602, 30.5100, ("historic", "memorial"), ("name", "Сенс")), // поруч, але інша категорія
            Fresh(7, 50.4650, 30.5150, ("disused:amenity", "cafe"), ("amenity", "cafe"), ("name", "Закрита"),
                ("wikidata", "Q7")),
            Node(8, 50.4660, 30.5160, ("amenity", "bar"), ("name", "Бар Весёлый"), ("wikidata", "Q8")),
            Node(9, 50.4670, 30.5170, ("amenity", "cafe"), ("name", "Стара кава"), ("website", "https://x.ua"),
                ("phone", "+380"))); // без timestamp ≥ 2023 і без wikidata

        var first = await RunImportAsync(factory);

        Assert.Equal(SourceRunStatus.Succeeded, first.Status);
        Assert.Null(first.ErrorText);
        Assert.Equal(9, first.ItemsFetched);
        Assert.Equal(4, first.ItemsCreated);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var osm = await db.Locations.Include(l => l.Tags).Where(l => l.Source == LocationSource.Osm).OrderBy(l => l.OsmId).ToListAsync();
            Assert.Equal(["Бар Тест", "Парк Тест", "Кав'ярня Сенс", "Сенс"], osm.Select(l => l.Name));
            Assert.Equal(["bar", "park", "cafe", "monument"], osm.Select(l => l.CategoryCode));
            Assert.Equal([LocationStatus.Published, LocationStatus.Pending, LocationStatus.Pending, LocationStatus.Pending],
                osm.Select(l => l.Status));
            Assert.Equal(FreshAt, osm[2].OsmUpdatedAt);
            Assert.Equal((short)2, osm[2].OsmCompleteness);
            Assert.All(osm, l => Assert.Equal("podilskyi", l.DistrictCode));
            Assert.All(osm, l => Assert.Equal(0.8f, l.AtmosphereConfidence));
            Assert.All(osm, l => Assert.Equal("cozy", Assert.Single(l.Tags).TagCode));

            // Точка: довгота — X, широта — Y.
            Assert.Equal(30.52, osm[0].Point.X, 6);
            Assert.Equal(50.47, osm[0].Point.Y, 6);

            var manual = await db.Locations.Include(l => l.Tags).SingleAsync(l => l.Source == LocationSource.Manual);
            Assert.All(manual.Tags, t => Assert.Equal(TagSource.Admin, t.Source));

            var source = await db.Sources.SingleAsync(s => s.Id == SeedData.OsmSourceId);
            Assert.Equal(first.Id, source.LastRunId);
            Assert.True(source.NextRunAt > DateTime.UtcNow.AddDays(59));
        }

        Assert.Equal(1, llm.Calls);

        var second = await RunImportAsync(factory);
        Assert.Equal(SourceRunStatus.Succeeded, second.Status);
        Assert.Equal(0, second.ItemsCreated);
        Assert.Equal(1, llm.Calls);

        WriteCache(Node(2, 50.4700, 30.5200, ("amenity", "bar"), ("name", "Бар Новий"), ("wikidata", "Q2")));
        var third = await RunImportAsync(factory);
        Assert.Equal(1, third.ItemsCreated);
        Assert.Equal(2, llm.Calls);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(4, await db.Locations.CountAsync(l => l.Source == LocationSource.Osm));
            var renamed = await db.Locations.Include(l => l.Tags).SingleAsync(l => l.OsmId == 2);
            Assert.Equal("Бар Новий", renamed.Name);
            Assert.Equal(0.8f, renamed.AtmosphereConfidence);
            Assert.Equal("cozy", Assert.Single(renamed.Tags).TagCode);
        }
    }

    [Fact]
    public async Task Import_RejectsAlreadyImportedPlace_WhenManualDuplicateAppears()
    {
        await using var factory = CreateFactory(FakeLlmClient.TagEveryPlace("cozy"));
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        WriteCache(Node(20, 50.4700, 30.5200, ("amenity", "theatre"), ("name", "Національний академічний театр імені Тест"),
            ("wikidata", "Q20")));
        await RunImportAsync(factory);

        await AddManualLocationAsync(factory, "Театр імені Тест", 50.4702, 30.5200, "theatre");
        await RunImportAsync(factory);

        Assert.Equal(LocationStatus.Rejected, await StatusAsync(factory, 20));
    }

    [Fact]
    public async Task ManualPlace_OfOtherCategoryNearby_IsNotADuplicate()
    {
        await using var factory = CreateFactory(FakeLlmClient.TagEveryPlace("cozy"));
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        await AddManualLocationAsync(factory, "Театр імені Тест", 50.4702, 30.5200, "theatre");
        WriteCache(Node(21, 50.4700, 30.5200, ("amenity", "cafe"), ("name", "Театр імені Тест"), ("wikidata", "Q21")));

        await RunImportAsync(factory);

        Assert.Equal(LocationStatus.Published, await StatusAsync(factory, 21));
    }

    [Fact]
    public async Task LargeObject_IsADuplicateWithin300m_ButSmallPlaceOnlyWithin100m()
    {
        await using var factory = CreateFactory(FakeLlmClient.TagEveryPlace("cozy"));
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        // ≈ 220 м на північ: центр полігона саду далеко від кураторської точки біля входу.
        await AddManualLocationAsync(factory, "Ботанічний сад імені Тест", 50.4720, 30.5200, "park");
        await AddManualLocationAsync(factory, "Кава Тест", 50.4720, 30.5300, "cafe");
        WriteCache(
            Node(22, 50.4700, 30.5200, ("leisure", "garden"), ("name", "Ботанічний сад імені Олександра Тест"), ("wikidata", "Q22")),
            Node(23, 50.4700, 30.5300, ("amenity", "cafe"), ("name", "Кава Тест"), ("wikidata", "Q23")));

        await RunImportAsync(factory);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Locations.AnyAsync(l => l.OsmId == 22));
        }

        Assert.Equal(LocationStatus.Published, await StatusAsync(factory, 23));
    }

    [Fact]
    public async Task Status_FollowsOsmChanges_ButNeverRevivesRejected()
    {
        await using var factory = CreateFactory(FakeLlmClient.TagEveryPlace("cozy"));
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        object[] Cafe(params (string, string)[] extra) =>
            [Fresh(30, 50.4700, 30.5200, [("amenity", "cafe"), ("name", "Кава"), ("website", "https://k.ua"), ("phone", "+380"), .. extra])];

        WriteCache(Cafe());
        await RunImportAsync(factory);
        Assert.Equal(LocationStatus.Pending, await StatusAsync(factory, 30));

        WriteCache(Cafe(("wikidata", "Q30")));
        await RunImportAsync(factory);
        Assert.Equal(LocationStatus.Published, await StatusAsync(factory, 30));

        WriteCache(Cafe(("wikidata", "Q30"), ("disused:amenity", "cafe")));
        await RunImportAsync(factory);
        Assert.Equal(LocationStatus.Rejected, await StatusAsync(factory, 30));

        WriteCache(Cafe(("wikidata", "Q30")));
        await RunImportAsync(factory);
        Assert.Equal(LocationStatus.Rejected, await StatusAsync(factory, 30));
    }

    [Fact]
    public async Task Import_WhenLlmUnavailable_SavesPlacesAndLeavesThemForLaterTagging()
    {
        await using var factory = CreateFactory(FakeLlmClient.Failing());
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        WriteCache(Node(10, 50.4700, 30.5200, ("amenity", "cafe"), ("name", "Кава"), ("wikidata", "Q10")));

        var run = await RunImportAsync(factory);

        Assert.Equal(SourceRunStatus.Succeeded, run.Status);
        Assert.Contains("тегування відкладено", run.ErrorText);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var location = await db.Locations.SingleAsync();
        Assert.Null(location.AtmosphereConfidence);
    }

    [Fact]
    public async Task Import_WithoutDistricts_FailsWithClearMessage()
    {
        await using var factory = CreateFactory(FakeLlmClient.TagEveryPlace("cozy"));
        await factory.ResetDataAsync();
        WriteCache();

        var run = await RunImportAsync(factory);

        Assert.Equal(SourceRunStatus.Failed, run.Status);
        Assert.Contains("kyiv_boundary.py", run.ErrorText);
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_cacheDir, recursive: true);

    private ApiFactory CreateFactory(ILlmClient llm) => new(
        postgres.ConnectionString,
        new Dictionary<string, string?>
        {
            ["Overpass:UseCache"] = "true",
            ["Overpass:CacheDir"] = _cacheDir,
        },
        services => services.AddSingleton(llm));

    private static async Task<SourceRun> RunImportAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var run = new SourceRun { SourceId = SeedData.OsmSourceId, Status = SourceRunStatus.Queued, TriggeredBy = RunTrigger.Admin };
        db.SourceRuns.Add(run);
        await db.SaveChangesAsync();
        return await scope.ServiceProvider.GetRequiredService<ImportOsm.Handler>().RunAsync(run.Id, CancellationToken.None);
    }

    private static async Task AddManualLocationAsync(ApiFactory factory, string name, double lat, double lng, string category = "cafe")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Locations.Add(new Location
        {
            Name = name,
            Address = "вул. Тестова, 1",
            CategoryCode = category,
            DistrictCode = "podilskyi",
            Point = KyivGeo.CreatePoint(lat, lng),
            Source = LocationSource.Manual,
            VisitMinutes = 45,
            AtmosphereConfidence = 1,
            Tags = [new LocationTag { TagCode = "introvert", Confidence = 1, Source = TagSource.Admin }],
        });
        await db.SaveChangesAsync();
    }

    // Усі елементи — у групі food_nightlife; решта груп порожні (кеш має бути для кожної, інакше піде запит у мережу).
    private void WriteCache(params object[] elements)
    {
        foreach (var group in OverpassClient.Groups.Keys)
        {
            var content = group == "food_nightlife" ? elements : [];
            File.WriteAllText(Path.Combine(_cacheDir, group + ".json"), JsonSerializer.Serialize(new { elements = content }));
        }
    }

    private static readonly DateTime FreshAt = new(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static async Task<LocationStatus> StatusAsync(ApiFactory factory, long osmId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Locations.SingleAsync(l => l.OsmId == osmId)).Status;
    }

    // Змінений в OSM після 2023 р. (out meta → timestamp).
    private static object Fresh(long id, double lat, double lon, params (string Key, string Value)[] tags) =>
        new { type = "node", id, lat, lon, timestamp = FreshAt, tags = tags.ToDictionary(t => t.Key, t => t.Value) };

    private static object Node(long id, double lat, double lon, params (string Key, string Value)[] tags) =>
        new { type = "node", id, lat, lon, tags = tags.ToDictionary(t => t.Key, t => t.Value) };

    private static object Way(long id, double lat, double lon, params (string Key, string Value)[] tags) =>
        new { type = "way", id, center = new { lat, lon }, tags = tags.ToDictionary(t => t.Key, t => t.Value) };
}
