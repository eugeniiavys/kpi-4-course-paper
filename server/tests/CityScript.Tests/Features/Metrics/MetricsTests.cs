using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Metrics.GetMetrics;
using CityScript.Api.Features.Metrics.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Metrics;

/// <summary>
/// Показники якості (Етап 9): формули на тестових даних, умова перерахунку зрізу, доступ гість/користувач/адмін
/// до сторінки показників і експорту CSV.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MetricsTests(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Theory]
    [InlineData("/api/admin/metrics")]
    [InlineData("/api/admin/metrics.csv")]
    public async Task MetricsEndpoints_GuestGets401_UserGets403_AdminGets200(string url)
    {
        await using var factory = await CreateFactoryAsync();
        var (user, _) = await AuthHelpers.RegisterAsync(factory, "user@example.com");
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Calculator_ComputesFormulas_FromLogs()
    {
        await using var factory = await CreateFactoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Генерації: 1 с, 2 с, 3 с, 4 с; одна з фолбеком «по прямій».
        var requests = Enumerable.Range(1, 4)
            .Select(i => new ScenarioRequest { Params = "{}", DurationMs = i * 1000, RoutingFallback = i == 4 }).ToList();
        db.ScenarioRequests.AddRange(requests);
        await db.SaveChangesAsync();

        // Три сценарії: у бюджеті й часі; дорожчий за бюджет; без обмеження бюджету.
        var a = AddScenario(db, requests[0].Id, budget: 500, hours: 3, cost: 400, minutes: 190, walks: [10, 20, 30]);
        var b = AddScenario(db, requests[1].Id, budget: 300, hours: 3, cost: 450, minutes: 150, walks: [5, 15]);
        var c = AddScenario(db, requests[2].Id, budget: null, hours: 2, cost: 900, minutes: 120, walks: [8]);
        await db.SaveChangesAsync();

        db.ScenarioJudgements.AddRange(
            new ScenarioJudgement { ScenarioId = a.Id, Model = "judge", Score = 5 },
            new ScenarioJudgement { ScenarioId = b.Id, Model = "judge", Score = 4 },
            new ScenarioJudgement { ScenarioId = c.Id, Model = "judge", Score = 2 });
        db.SourceRuns.AddRange(
            new SourceRun { SourceId = SeedData.TelegramSourceId, Status = SourceRunStatus.Succeeded },
            new SourceRun { SourceId = SeedData.TelegramSourceId, Status = SourceRunStatus.Failed },
            new SourceRun { SourceId = SeedData.TelegramSourceId, Status = SourceRunStatus.Running });
        await db.SaveChangesAsync();

        var m = await scope.ServiceProvider.GetRequiredService<MetricsCalculator>().MeasureAsync(DateTime.UtcNow, default);

        Assert.Equal(66.67, m[MetricCatalog.Relevance].Value);
        Assert.Equal(3, m[MetricCatalog.Relevance].SampleSize);
        Assert.Equal(66.67, m[MetricCatalog.ConstraintsMet].Value);
        // Перша точка кожного сценарію — перехід від старту: (20 + 30 + 15) / 3.
        Assert.Equal(21.67, m[MetricCatalog.AvgWalk].Value);
        Assert.Equal(3.85, m[MetricCatalog.GenerationP95].Value);
        Assert.Equal(75, m[MetricCatalog.RoutingAvailability].Value);
        Assert.Equal(50, m[MetricCatalog.SourceRunSuccess].Value);
        Assert.Equal(2, m[MetricCatalog.SourceRunSuccess].SampleSize);
        // Подій немає — значення порожнє, а не 0 %; у тестових локацій немає адреси й фото.
        Assert.Null(m[MetricCatalog.Duplicates].Value);
        Assert.Null(m[MetricCatalog.AutoRecognized].Value);
        Assert.Equal(0, m[MetricCatalog.CardCompleteness].Value);
    }

    [Fact]
    public async Task Worker_IsDue_WhenNoSnapshot_StaleSnapshot_OrNewJudgements()
    {
        await using var factory = await CreateFactoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;

        Assert.True(await MetricsWorker.IsDueAsync(db, now, default));

        await scope.ServiceProvider.GetRequiredService<MetricsCalculator>().ComputeAndSaveAsync(now, default);
        Assert.False(await MetricsWorker.IsDueAsync(db, now.AddMinutes(5), default));
        Assert.True(await MetricsWorker.IsDueAsync(db, now.AddHours(1), default));

        var request = new ScenarioRequest { Params = "{}" };
        db.ScenarioRequests.Add(request);
        await db.SaveChangesAsync();
        var s = AddScenario(db, request.Id, budget: null, hours: 2, cost: 0, minutes: 60, walks: [5]);
        await db.SaveChangesAsync();
        db.ScenarioJudgements.Add(new ScenarioJudgement { ScenarioId = s.Id, Model = "judge", Score = 4 });
        await db.SaveChangesAsync();
        Assert.True(await MetricsWorker.IsDueAsync(db, now.AddMinutes(5), default));
    }

    [Fact]
    public async Task Admin_SeesLatestSnapshot_LowJudgements_AndExportsCsvForPeriod()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var request = new ScenarioRequest { Params = "{}", DurationMs = 2000 };
            db.ScenarioRequests.Add(request);
            await db.SaveChangesAsync();
            var s = AddScenario(db, request.Id, budget: 300, hours: 2, cost: 100, minutes: 100, walks: [5, 10]);
            await db.SaveChangesAsync();
            db.ScenarioJudgements.Add(new ScenarioJudgement
            {
                ScenarioId = s.Id, Model = "judge", Score = 2, Summary = "Забагато барів для сім'ї",
                Reasons = """{"company": {"ok": false, "comment": "бар"}, "budget": {"ok": true, "comment": ""}}""",
            });
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<MetricsCalculator>().ComputeAndSaveAsync(DateTime.UtcNow, default);
        }

        var metrics = (await admin.GetFromJsonAsync<GetMetrics.Response>("/api/admin/metrics", Json))!;
        Assert.NotNull(metrics.ComputedAt);
        Assert.Equal(3, metrics.Blocks.Count);
        Assert.Equal(9, metrics.Blocks.Sum(b => b.Metrics.Count));
        var relevance = metrics.Blocks.SelectMany(b => b.Metrics).Single(x => x.Code == MetricCatalog.Relevance);
        Assert.Equal(0, relevance.Value);
        Assert.False(relevance.MeetsTarget);
        var generation = metrics.Blocks.SelectMany(b => b.Metrics).Single(x => x.Code == MetricCatalog.GenerationP95);
        Assert.True(generation.MeetsTarget);
        var low = Assert.Single(metrics.LowJudgements);
        Assert.Equal(2, low.Score);
        Assert.Contains(low.Criteria, c => c is { Code: "company", Ok: false });

        var csv = await admin.GetAsync("/api/admin/metrics.csv");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var lines = (await csv.Content.ReadAsStringAsync()).Trim().Split('\n');
        Assert.Equal("metric,value,target,computed_at", lines[0]);
        Assert.Equal(10, lines.Length);
        Assert.Contains(lines, l => l.StartsWith("relevance,0,80,", StringComparison.Ordinal));

        var past = await admin.GetAsync("/api/admin/metrics.csv?from=2026-01-01&to=2026-01-31");
        Assert.Single((await past.Content.ReadAsStringAsync()).Trim().Split('\n'));

        var invalid = await admin.GetAsync("/api/admin/metrics.csv?from=2026-02-01&to=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private static Scenario AddScenario(AppDbContext db, Guid requestId, int? budget, int hours, int cost, int minutes, int[] walks)
    {
        var scenario = new Scenario
        {
            Title = "Тестовий сценарій",
            Params = JsonSerializer.Serialize(new { budgetPerPerson = budget, durationHours = hours }),
            StartPoint = KyivGeo.CreatePoint(50.45, 30.52),
            StartAt = DateTime.UtcNow,
            RequestId = requestId,
            TotalCostUah = cost,
            TotalMinutes = minutes,
        };
        var location = new Location
        {
            Name = "Точка", CategoryCode = "cafe", DistrictCode = "podilskyi", Point = KyivGeo.CreatePoint(50.46, 30.51), VisitMinutes = 45, Source = LocationSource.Manual,
        };
        db.Locations.Add(location);
        scenario.Points = walks.Select((w, i) => new ScenarioPoint
        {
            Position = i, Location = location, ArriveAt = DateTime.UtcNow, StayMinutes = 30, WalkMinutesFromPrev = w,
        }).ToList();
        db.Scenarios.Add(scenario);
        return scenario;
    }

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var factory = new ApiFactory(postgres.ConnectionString, configureServices: services => services.AddSingleton(FakeLlmClient.Failing()));
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        return factory;
    }
}
