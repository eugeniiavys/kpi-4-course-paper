using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Щогодини видаляє незбережені гостьові сценарії, старші за 24 год (spec §3).</summary>
public sealed class GuestScenarioCleanup(IServiceScopeFactory scopes, ILogger<GuestScenarioCleanup> logger) : BackgroundService
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    /// <summary>Видаляє застарілі сценарії; журнал генерацій (<c>scenario_requests</c>) лишається для показників.</summary>
    public static Task<int> DeleteExpiredAsync(AppDbContext db, DateTime utcNow, CancellationToken ct) =>
        db.Scenarios
            .Where(s => s.OwnerId == null && !s.IsSaved && s.CreatedAt < utcNow - MaxAge)
            .ExecuteDeleteAsync(ct);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var deleted = await DeleteExpiredAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), DateTime.UtcNow, stoppingToken);
                if (deleted > 0)
                {
                    logger.LogInformation("Видалено {count} застарілих гостьових сценаріїв", deleted);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Очищення гостьових сценаріїв не вдалося");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
