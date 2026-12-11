using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.ImportOsm;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Фоновий воркер збору даних (spec §4.10): виконує запуски з <see cref="SourceRunQueue"/> по одному
/// й раз на хвилину ставить у чергу планові запуски джерел, у яких настав <c>next_run_at</c>.
/// </summary>
/// <remarks>
/// Після перезапуску сервера «завислі» записи <c>Running</c> старші за годину позначаються <c>Failed</c>,
/// а записи <c>Queued</c> знову ставляться в канал.
/// </remarks>
public sealed class SourceRunWorker(
    IServiceScopeFactory scopes,
    SourceRunQueue queue,
    IngestionOptions options,
    ILogger<SourceRunWorker> logger) : BackgroundService
{
    public static readonly TimeSpan StaleRunAge = TimeSpan.FromHours(1);

    private static readonly TimeSpan SchedulerTick = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);

        var scheduler = options.SchedulerEnabled ? ScheduleLoopAsync(stoppingToken) : Task.CompletedTask;

        await foreach (var runId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ExecuteRunAsync(runId, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Запуск {runId} завершився неочікуваною помилкою", runId);
            }
        }

        await scheduler;
    }

    /// <summary>Виконує один запуск: OSM — імпорт локацій, Telegram і квитковий сайт — збір подій.</summary>
    private async Task ExecuteRunAsync(Guid runId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        var kind = await db.SourceRuns.Where(r => r.Id == runId && r.Status == SourceRunStatus.Queued)
            .Select(r => (SourceKind?)r.Source!.Kind)
            .FirstOrDefaultAsync(ct);
        if (kind is null)
        {
            return;
        }

        if (kind == SourceKind.Osm)
        {
            await services.GetRequiredService<ImportOsm.ImportOsm.Handler>().RunAsync(runId, ct);
        }
        else
        {
            await services.GetRequiredService<EventCollector>().RunAsync(runId, ct);
        }
    }

    private async Task RecoverAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var staleBefore = DateTime.UtcNow - StaleRunAge;
            await db.SourceRuns
                .Where(r => r.Status == SourceRunStatus.Running && r.StartedAt < staleBefore)
                .ExecuteUpdateAsync(r => r.SetProperty(x => x.Status, SourceRunStatus.Failed)
                    .SetProperty(x => x.FinishedAt, DateTime.UtcNow)
                    .SetProperty(x => x.ErrorText, "Перервано перезапуском сервера"), ct);

            foreach (var id in await db.SourceRuns.Where(r => r.Status == SourceRunStatus.Queued)
                         .OrderBy(r => r.CreatedAt).Select(r => r.Id).ToListAsync(ct))
            {
                queue.Enqueue(id);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Не вдалося відновити черги запусків після старту");
        }
    }

    private async Task ScheduleLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(SchedulerTick);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var due = await db.Sources
                    .Where(s => s.IsEnabled && s.NextRunAt != null && s.NextRunAt <= DateTime.UtcNow)
                    .Select(s => s.Id)
                    .ToListAsync(ct);
                foreach (var sourceId in due)
                {
                    var run = await queue.CreateAndEnqueueAsync(db, sourceId, RunTrigger.Schedule, ct);
                    if (run is not null)
                    {
                        logger.LogInformation("Плановий запуск джерела {sourceId}: {runId}", sourceId, run.Id);
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Планувальник запусків джерел: помилка");
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}
