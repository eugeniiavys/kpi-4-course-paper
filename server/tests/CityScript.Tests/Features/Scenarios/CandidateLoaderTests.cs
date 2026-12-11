using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Routing;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Пул кандидатів з обраним районом: місця району + прикордонні з PostGIS-буфера сусідніх (spec §4.1).</summary>
[Collection(PostgresCollection.Name)]
public sealed class CandidateLoaderTests(PostgresFixture postgres)
{
    // 08:00 UTC = 10:00 за Києвом.
    private static readonly DateTime Start = new(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SelectedDistrict_LoadsDistrictPlaces_AndBorderPlacesWithinBuffer()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, null, services =>
        {
            services.AddSingleton<IRoutingClient>(new FakeRoutingClient());
            services.AddSingleton<ILlmClient>(FakeLlmClient.Failing());
        });
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("solomianskyi", 30.40, 50.42, 30.50, 50.48);
        await factory.AddDistrictAsync("shevchenkivskyi", 30.50, 50.42, 30.60, 50.48);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        AddPlace(db, "Головний корпус", "solomianskyi", 50.45, 30.495);
        AddPlace(db, "Сквер за межею", "shevchenkivskyi", 50.45, 30.5007); // ≈ 400 м
        AddPlace(db, "Далекий музей", "shevchenkivskyi", 50.45, 30.55);    // ≈ 3.9 км — поза буфером
        await db.SaveChangesAsync();
        var loader = scope.ServiceProvider.GetRequiredService<CandidateLoader>();
        var p = new ScenarioParams(Company.Friends, [Interest.Architecture], Atmosphere.HiddenGem, null, 3,
            WantEvent.No, 50.45, 30.495, "solomianskyi", Start);
        var query = new CandidateQuery(new GeoPoint(50.45, 30.495), 10_000, Start, Start.AddHours(3), false, new HashSet<Guid>());

        var inDistrict = await loader.LoadAsync(p, query with { DistrictCode = "solomianskyi" }, CancellationToken.None);
        var anywhere = await loader.LoadAsync(p, query, CancellationToken.None);

        Assert.Equal(["Головний корпус", "Сквер за межею"], inDistrict.Select(c => c.Name).Order());
        Assert.True(inDistrict.Single(c => c.Name == "Головний корпус").IsInSelectedDistrict);
        Assert.False(inDistrict.Single(c => c.Name == "Сквер за межею").IsInSelectedDistrict);
        Assert.Equal(3, anywhere.Count);
        Assert.All(anywhere, c => Assert.True(c.IsInSelectedDistrict));
    }

    private static void AddPlace(AppDbContext db, string name, string district, double lat, double lng) =>
        db.Locations.Add(new Location
        {
            Name = name,
            CategoryCode = "architecture",
            DistrictCode = district,
            Point = KyivGeo.CreatePoint(lat, lng),
            VisitMinutes = 45,
            Source = LocationSource.Manual,
            Status = LocationStatus.Published,
        });
}
