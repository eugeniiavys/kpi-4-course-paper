using System.Threading.Channels;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Черга запусків джерел (spec §4.10): ендпоінт або планувальник створює <c>source_runs</c> у стані
/// <c>Queued</c> і кладе його id у <see cref="Channel{T}"/>; виконує <see cref="SourceRunWorker"/>.
/// </summary>
public sealed class SourceRunQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();

    /// <summary>Читач каналу для воркера.</summary>
    public ChannelReader<Guid> Reader => _channel.Reader;

    /// <summary>Ставить уже створений запуск у чергу.</summary>
    public void Enqueue(Guid runId) => _channel.Writer.TryWrite(runId);

    /// <summary>
    /// Створює запуск джерела й ставить його в чергу. Повертає null, якщо для джерела вже є
    /// незавершений запуск (одночасно — лише один, spec §4.10).
    /// </summary>
    public async Task<SourceRun?> CreateAndEnqueueAsync(AppDbContext db, Guid sourceId, RunTrigger trigger, CancellationToken ct)
    {
        var staleBefore = DateTime.UtcNow - SourceRunWorker.StaleRunAge;
        var busy = await db.SourceRuns.AnyAsync(r => r.SourceId == sourceId
            && (r.Status == SourceRunStatus.Queued
                || (r.Status == SourceRunStatus.Running && r.StartedAt > staleBefore)), ct);
        if (busy)
        {
            return null;
        }

        var run = new SourceRun { SourceId = sourceId, Status = SourceRunStatus.Queued, TriggeredBy = trigger };
        db.SourceRuns.Add(run);
        await db.SaveChangesAsync(ct);
        Enqueue(run.Id);
        return run;
    }
}
