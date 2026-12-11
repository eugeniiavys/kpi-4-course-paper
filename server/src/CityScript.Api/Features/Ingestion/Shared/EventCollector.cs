using System.Text.Json;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Виконує запуск джерела подій (spec §4.5): Telegram-канал або квитковий сайт. Сирі пости зберігаються
/// в <c>raw_posts</c> ідемпотентно за <c>external_id</c>; кожен пост розбирається в окремій транзакції (NFR-16).
/// Збій LLM лишає пост <c>Pending</c> з <c>attempts++</c> — його повторить наступний запуск (S-09, NFR-18).
/// </summary>
public sealed class EventCollector(
    AppDbContext db,
    TelegramChannelClient telegram,
    ConcertUaClient concertUa,
    EventExtractor extractor,
    EventIntake intake,
    IngestionOptions options,
    ILogger<EventCollector> logger)
{
    public const int LlmParallelism = 4;

    // Квиткові сайти продають і сертифікати «на рік уперед» — це не події для найближчого плану.
    public static readonly TimeSpan TicketHorizon = TimeSpan.FromDays(120);

    public const string DefaultFooterMarker = "Аффішер Києва підкаже";

    /// <summary>Налаштування Telegram-джерела з <c>sources.config</c>.</summary>
    public sealed record TelegramConfig(string Channel, int MaxPages = 3, int LookbackDays = 10, string? FooterMarker = null);

    /// <summary>Налаштування квиткового джерела з <c>sources.config</c>.</summary>
    public sealed record TicketConfig(string CatalogUrl, int MaxPages = 4);

    private sealed class Counters
    {
        public int Fetched;
        public int Created;
        public int Queued;
        public int Skipped;
        public int Ignored;
        public int Failed;
    }

    /// <summary>Виконує запуск <paramref name="runId"/> (у стані <c>Queued</c>); помилка пишеться в журнал, не кидається.</summary>
    public async Task<SourceRun> RunAsync(Guid runId, CancellationToken ct)
    {
        var run = await db.SourceRuns.Include(r => r.Source).SingleAsync(r => r.Id == runId, ct);
        var source = run.Source!;
        run.Status = SourceRunStatus.Running;
        run.StartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var counters = new Counters();
        string? error = null;
        var failed = false;
        try
        {
            switch (source.Kind)
            {
                case SourceKind.Telegram:
                    await RunTelegramAsync(source, ReadConfig<TelegramConfig>(source), run, counters, ct);
                    break;
                case SourceKind.TicketSite:
                    await RunTicketSiteAsync(source, ReadConfig<TicketConfig>(source), run, counters, ct);
                    break;
                default:
                    throw new InvalidOperationException($"Джерело типу {source.Kind} не збирає події");
            }

            if (counters.Failed > 0)
            {
                error = $"Не вдалося розібрати {counters.Failed} пост(ів) — їх буде повторено наступного запуску";
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Запуск джерела {source} не вдався", source.Name);
            error = ex.Message;
            failed = true;
        }

        db.ChangeTracker.Clear();
        run = await db.SourceRuns.SingleAsync(r => r.Id == runId, ct);
        run.Status = failed ? SourceRunStatus.Failed : SourceRunStatus.Succeeded;
        run.ItemsFetched = counters.Fetched;
        run.ItemsCreated = counters.Created;
        run.ItemsQueued = counters.Queued;
        run.ItemsSkipped = counters.Skipped;
        run.ItemsIgnored = counters.Ignored;
        run.ErrorText = error is { Length: > 4000 } ? error[..4000] : error;
        run.FinishedAt = DateTime.UtcNow;

        var src = await db.Sources.SingleAsync(s => s.Id == run.SourceId, ct);
        src.LastRunId = run.Id;
        src.NextRunAt = run.FinishedAt.Value.AddMinutes(src.IntervalMinutes);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Джерело {source}: {status}; отримано {fetched}, опубліковано {created}, у черзі {queued}, префільтр {skipped}, відсіяно LLM {ignored}",
            src.Name, run.Status, run.ItemsFetched, run.ItemsCreated, run.ItemsQueued, run.ItemsSkipped, run.ItemsIgnored);
        return run;
    }

    private static T ReadConfig<T>(Source source) =>
        JsonSerializer.Deserialize<T>(source.Config, EventIntake.Json)
        ?? throw new InvalidOperationException($"Некоректна конфігурація джерела {source.Name}");

    private async Task RunTelegramAsync(Source source, TelegramConfig config, SourceRun run, Counters counters, CancellationToken ct)
    {
        var footer = config.FooterMarker ?? DefaultFooterMarker;
        var posts = await telegram.FetchAsync(config.Channel, Math.Clamp(config.MaxPages, 1, 20),
            DateTime.UtcNow.AddDays(-Math.Clamp(config.LookbackDays, 1, 60)), ct);
        counters.Fetched = posts.Count;

        var known = await db.RawPosts.Where(p => p.SourceId == source.Id).Select(p => p.ExternalId).ToHashSetAsync(ct);
        foreach (var post in posts.Where(p => !known.Contains(p.ExternalId)))
        {
            var filter = PostPrefilter.Apply(post.Text, post.MediaUrls.Count > 0, footer);
            db.RawPosts.Add(new RawPost
            {
                SourceId = source.Id,
                ExternalId = post.ExternalId,
                PostedAt = post.PostedAt,
                Text = post.Text,
                MediaUrls = post.MediaUrls,
                Url = post.Url,
                ProcessingStatus = filter.SkipReason is null ? RawPostStatus.Pending : RawPostStatus.Skipped,
                SkipReason = filter.SkipReason,
            });
            if (filter.SkipReason is not null)
            {
                counters.Skipped++;
            }
        }

        await db.SaveChangesAsync(ct);
        await ProgressAsync(run, counters, ct);

        var tagCodes = await TagCodesAsync(ct);
        var pending = await db.RawPosts.AsNoTracking()
            .Where(p => p.SourceId == source.Id && p.ProcessingStatus == RawPostStatus.Pending)
            .OrderBy(p => p.PostedAt)
            .ToListAsync(ct);

        // Запити до LLM — паралельно невеликими групами; запис у БД — послідовно, по транзакції на пост.
        foreach (var group in pending.Chunk(LlmParallelism))
        {
            var analyses = await Task.WhenAll(group.Select(async post =>
            {
                var text = PostPrefilter.StripFooter(post.Text ?? "", footer);
                try
                {
                    return (Post: post, Analysis: await extractor.AnalyzePostAsync(text, post.PostedAt, post.MediaUrls.Count > 0, tagCodes, ct),
                        Error: (string?)null);
                }
                catch (LlmException ex)
                {
                    return (Post: post, Analysis: (EventExtractor.PostAnalysis?)null, Error: ex.Message);
                }
            }));

            foreach (var (post, analysis, llmError) in analyses)
            {
                if (analysis is null)
                {
                    await MarkAttemptFailedAsync(post.Id, llmError!, counters, ct);
                    continue;
                }

                await InTransactionAsync(post.Id, counters, async () =>
                {
                    var raw = await db.RawPosts.SingleAsync(p => p.Id == post.Id, ct);
                    raw.Attempts++;
                    await ApplyAnalysisAsync(source.Id, raw, analysis, counters, ct);
                }, ct);
            }

            await ProgressAsync(run, counters, ct);
        }
    }

    /// <summary>
    /// Застосовує відповідь LLM до поста: не подія / порожньо / усе в минулому / упевненість нижче
    /// <see cref="IngestionOptions.IgnoreBelowConfidence"/> → <c>Ignored</c> без подій і модерації.
    /// </summary>
    private async Task ApplyAnalysisAsync(Guid sourceId, RawPost raw, EventExtractor.PostAnalysis analysis, Counters counters, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var future = analysis.Events.Where(e => (e.EndsAtUtc ?? e.StartsAtUtc) > now).ToList();
        var confident = future.Where(e => e.Confidence >= options.IgnoreBelowConfidence).ToList();

        string? ignore = !analysis.IsRelevant ? analysis.SkipReason ?? "not_event"
            : analysis.Events.Count == 0 ? analysis.SkipReason ?? (analysis.RawEventCount > 0 ? "no_date" : "not_event")
            : future.Count == 0 ? "past_recap"
            : confident.Count == 0 ? "low_confidence"
            : null;
        if (ignore is not null)
        {
            raw.ProcessingStatus = RawPostStatus.Ignored;
            raw.SkipReason = ignore;
            counters.Ignored++;
            return;
        }

        foreach (var e in confident)
        {
            var withSource = e with { SourceUrl = raw.Url, ImageUrl = raw.MediaUrls.FirstOrDefault() };
            Count(await intake.AcceptAsync(withSource, sourceId, raw.Id, ct), counters);
        }

        raw.ProcessingStatus = RawPostStatus.Processed;
        raw.SkipReason = null;
        raw.LastError = null;
    }

    private async Task RunTicketSiteAsync(Source source, TicketConfig config, SourceRun run, Counters counters, CancellationToken ct)
    {
        var events = await concertUa.FetchAsync(config.CatalogUrl, Math.Clamp(config.MaxPages, 1, 30), ct);
        counters.Fetched = events.Count;

        var known = await db.RawPosts.Where(p => p.SourceId == source.Id).Select(p => p.ExternalId).ToHashSetAsync(ct);
        var now = DateTime.UtcNow;
        var fresh = new List<(TicketEvent Event, RawPost Raw)>();
        foreach (var e in events)
        {
            var key = ConcertUaClient.Key(e);
            if (key.Length > 200 || !known.Add(key))
            {
                continue;
            }

            var skip = TicketSkipReason(e, now);
            var raw = new RawPost
            {
                SourceId = source.Id,
                ExternalId = key,
                PostedAt = now,
                Text = JsonSerializer.Serialize(e, EventIntake.Json),
                MediaUrls = e.ImageUrl is null ? [] : [e.ImageUrl],
                Url = e.Url.Length > 1000 ? null : e.Url,
                ProcessingStatus = skip is null ? RawPostStatus.Pending : RawPostStatus.Skipped,
                SkipReason = skip,
            };
            db.RawPosts.Add(raw);
            if (skip is null)
            {
                fresh.Add((e, raw));
            }
            else
            {
                counters.Skipped++;
            }
        }

        await db.SaveChangesAsync(ct);
        await ProgressAsync(run, counters, ct);

        // Поля JSON-LD структуровані — LLM лише додає інтерес і теги атмосфери (пакетом по 20).
        var tagCodes = await TagCodesAsync(ct);
        var tags = await extractor.TagEventsAsync(fresh.Select(f => f.Event).ToList(), tagCodes, ct);

        for (var i = 0; i < fresh.Count; i++)
        {
            var (e, raw) = fresh[i];
            var t = tags.GetValueOrDefault(i);
            var extracted = new ExtractedEvent(
                e.Title.Length > 300 ? e.Title[..300] : e.Title, e.StartsAt.UtcDateTime, e.EndsAt?.UtcDateTime, e.VenueName,
                e.Address, e.PriceMin, t?.InterestCode, t?.AtmosphereTags ?? [], 1.0,
                Short(e.Url), Short(e.ImageUrl), Short(e.Url), null);

            await InTransactionAsync(raw.Id, counters, async () =>
            {
                var tracked = await db.RawPosts.SingleAsync(p => p.Id == raw.Id, ct);
                tracked.Attempts++;
                Count(await intake.AcceptAsync(extracted, source.Id, raw.Id, ct), counters);
                tracked.ProcessingStatus = RawPostStatus.Processed;
            }, ct);
        }
    }

    /// <summary>Чому подію квиткового сайту не беремо: онлайн, інше місто, скасована, минула чи надто далека.</summary>
    public static string? TicketSkipReason(TicketEvent e, DateTime utcNow)
    {
        if (e.IsOnline)
        {
            return "online_only";
        }

        if (e.Locality is { } city && !city.Contains("Київ", StringComparison.OrdinalIgnoreCase)
                                   && !city.Contains("Kyiv", StringComparison.OrdinalIgnoreCase))
        {
            return "other_city";
        }

        if (e.Status?.Contains("Cancelled", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "cancelled";
        }

        var start = e.StartsAt.UtcDateTime;
        if ((e.EndsAt?.UtcDateTime ?? start) < utcNow)
        {
            return "past";
        }

        return start > utcNow + TicketHorizon ? "far_future" : null;
    }

    private static string? Short(string? url) => url is { Length: <= 1000 } ? url : null;

    private static void Count(EventIntake.Outcome outcome, Counters counters)
    {
        if (outcome == EventIntake.Outcome.Published)
        {
            counters.Created++;
        }
        else if (outcome == EventIntake.Outcome.Queued)
        {
            counters.Queued++;
        }
    }

    private async Task InTransactionAsync(Guid rawPostId, Counters counters, Func<Task> work, CancellationToken ct)
    {
        var before = (counters.Created, counters.Queued, counters.Ignored);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await work();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            (counters.Created, counters.Queued, counters.Ignored) = before;
            logger.LogWarning(ex, "Пост {rawPostId} не оброблено", rawPostId);
            await MarkAttemptFailedAsync(rawPostId, ex.Message, counters, ct);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task MarkAttemptFailedAsync(Guid rawPostId, string error, Counters counters, CancellationToken ct)
    {
        var raw = await db.RawPosts.SingleAsync(p => p.Id == rawPostId, ct);
        raw.Attempts++;
        raw.LastError = error.Length > 2000 ? error[..2000] : error;
        if (raw.Attempts >= options.MaxAttempts)
        {
            raw.ProcessingStatus = RawPostStatus.Failed;
        }

        counters.Failed++;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task ProgressAsync(SourceRun run, Counters counters, CancellationToken ct)
    {
        await db.SourceRuns.Where(r => r.Id == run.Id).ExecuteUpdateAsync(r => r
            .SetProperty(x => x.ItemsFetched, counters.Fetched)
            .SetProperty(x => x.ItemsCreated, counters.Created)
            .SetProperty(x => x.ItemsQueued, counters.Queued)
            .SetProperty(x => x.ItemsSkipped, counters.Skipped)
            .SetProperty(x => x.ItemsIgnored, counters.Ignored), ct);
    }

    private async Task<List<string>> TagCodesAsync(CancellationToken ct) =>
        await db.AtmosphereTags.AsNoTracking().OrderBy(t => t.Code).Select(t => t.Code).ToListAsync(ct);
}
