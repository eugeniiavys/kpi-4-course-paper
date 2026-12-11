using CityScript.Api.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace CityScript.Tests.Infrastructure;

/// <summary>
/// Спільний для тестів контейнер PostgreSQL + PostGIS (Testcontainers, spec §8).
/// Піднімається один раз на колекцію тестів.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgis/postgis:17-3.5";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image)
        .WithDatabase("cityscript_test")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    /// <inheritdoc />
    public Task InitializeAsync() => _container.StartAsync();

    /// <inheritdoc />
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

/// <summary>Колекція інтеграційних тестів, що ділять один контейнер БД.</summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}

/// <summary>
/// Фабрика тестового застосунку з підміною рядка підключення до БД, налаштувань і сервісів
/// (зовнішні сервіси — лише фейки).
/// </summary>
/// <param name="configureServices">Підміна сервісів (напр. фейковий <c>ILlmClient</c>).</param>
public sealed class ApiFactory(
    string connectionString,
    IReadOnlyDictionary<string, string?>? settings = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Застосовує міграції й очищає дані, які створюють тести (довідники з міграцій лишаються).
    /// </summary>
    public async Task ResetDataAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        // sources.last_run_id посилається на source_runs: TRUNCATE … CASCADE стер би й seed-джерела.
        await db.Database.ExecuteSqlRawAsync("UPDATE sources SET last_run_id = NULL, next_run_at = NULL");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM source_runs");
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE metric_snapshots, moderation_items, users, scenario_requests, scenarios, location_tags, venue_aliases, events, raw_posts, locations, districts CASCADE");
    }

    /// <summary>Додає район-прямокутник (bbox у градусах) — для тестів, що залежать від полігонів.</summary>
    public async Task AddDistrictAsync(string code, double minLng, double minLat, double maxLng, double maxLat)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var wkt = FormattableString.Invariant(
            $"MULTIPOLYGON((({minLng} {minLat},{maxLng} {minLat},{maxLng} {maxLat},{minLng} {maxLat},{minLng} {minLat})))");
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO districts (code, name_uk, geom) VALUES ({code}, {code}, ST_GeomFromText({wkt}, 4326)::geography)");
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        // Планові запуски джерел у тестах не потрібні; ручні — без обмеження частоти.
        builder.UseSetting("Ingestion:SchedulerEnabled", "false");
        builder.UseSetting("RateLimiting:SourceRunPerMinute", "1000");
        builder.UseSetting("Metrics:WorkerEnabled", "false");
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        if (configureServices is not null)
        {
            builder.ConfigureServices(configureServices);
        }
    }
}
