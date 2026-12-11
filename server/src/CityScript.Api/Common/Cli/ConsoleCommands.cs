using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.ImportOsm;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Common.Cli;

/// <summary>
/// Консольні команди для довгих операцій, що не виконуються в HTTP-запиті (spec §4.10):
/// <c>dotnet run --project src/CityScript.Api -- import-osm</c>, <c>tag-atmosphere</c> або <c>make-admin &lt;email&gt;</c>;
/// у Docker — <c>docker compose exec server dotnet CityScript.Api.dll import-osm</c>.
/// </summary>
public static class ConsoleCommands
{
    public const string ImportOsm = "import-osm";

    public const string TagAtmosphere = "tag-atmosphere";

    public const string MakeAdmin = "make-admin";

    /// <summary>Чи запущено застосунок як консольну команду.</summary>
    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] is ImportOsm or TagAtmosphere or MakeAdmin;

    /// <summary>Виконує команду й повертає код завершення процесу.</summary>
    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("CityScript.Cli");
        var ct = app.Lifetime.ApplicationStopping;

        if (args[0] == MakeAdmin)
        {
            // Адміністратора не можна призначити через API — лише з консолі сервера.
            var email = args.Length > 1 ? args[1] : "";
            var updated = await services.GetRequiredService<AppDbContext>().Users.Where(u => u.Email == email)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Role, UserRole.Admin)
                    .SetProperty(x => x.SecurityStamp, Auth.JwtTokens.NewStamp()), ct);
            logger.LogInformation(updated == 1 ? "Користувач {email} тепер адміністратор" : "Користувача {email} не знайдено", email);
            return updated == 1 ? 0 : 1;
        }

        if (args[0] == TagAtmosphere)
        {
            var result = await services.GetRequiredService<AtmosphereTagger>().TagPendingAsync(null, tagged =>
            {
                logger.LogInformation("Протеговано {count}", tagged);
                return Task.CompletedTask;
            }, ct);
            logger.LogInformation("Тегування: {tagged} протеговано, лишилось {remaining}", result.Tagged, result.Remaining);
            return result.Error is null ? 0 : 1;
        }

        var db = services.GetRequiredService<AppDbContext>();
        // Одночасно для джерела — лише один запуск (spec §4.10).
        if (await db.SourceRuns.AnyAsync(r => r.SourceId == SeedData.OsmSourceId
                                              && r.Status == SourceRunStatus.Running
                                              && r.StartedAt > DateTime.UtcNow.AddHours(-1), ct))
        {
            logger.LogError("Імпорт OSM уже виконується");
            return 2;
        }

        var run = new SourceRun { SourceId = SeedData.OsmSourceId, Status = SourceRunStatus.Queued, TriggeredBy = RunTrigger.Admin };
        db.SourceRuns.Add(run);
        await db.SaveChangesAsync(ct);

        var finished = await services.GetRequiredService<ImportOsm.Handler>().RunAsync(run.Id, ct);
        if (finished.ErrorText is not null)
        {
            logger.LogWarning("{error}", finished.ErrorText);
        }

        return finished.Status == SourceRunStatus.Succeeded ? 0 : 1;
    }
}
