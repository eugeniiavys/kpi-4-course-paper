using System.Data;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CityScript.Api.Features.Metrics.Shared;

/// <summary>
/// Обчислення дев'яти показників якості SQL-запитами по робочій БД (spec §1.2, §4.7) і запис зрізу в
/// <c>metric_snapshots</c>. Показники з журналів рахуються за останні <see cref="MetricCatalog.Window"/>,
/// повнота карток — за поточним станом довідника.
/// </summary>
public sealed class MetricsCalculator(AppDbContext db)
{
    /// <summary>Значення показника і кількість спостережень, з яких його пораховано.</summary>
    public sealed record Measurement(double? Value, int SampleSize);

    // Кожен запит повертає один рядок (value, n); value = NULL, якщо даних немає (ділення на NULLIF(…, 0)).
    private static readonly IReadOnlyDictionary<string, string> Queries = new Dictionary<string, string>
    {
        // Остання оцінка судді для кожного сценарію; релевантний — 4–5.
        [MetricCatalog.Relevance] = """
            SELECT 100.0 * avg((score >= 4)::int), count(*)
            FROM (SELECT DISTINCT ON (scenario_id) score FROM scenario_judgements
                  WHERE created_at >= @since ORDER BY scenario_id, created_at DESC) j
            """,
        // Лише згенеровані варіанти (не копії); бюджет null — «без обмежень».
        [MetricCatalog.ConstraintsMet] = """
            SELECT 100.0 * avg((
                       (s.params ->> 'budgetPerPerson' IS NULL OR s.total_cost_uah <= (s.params ->> 'budgetPerPerson')::int)
                       AND s.total_minutes <= (s.params ->> 'durationHours')::int * 60 * 1.1)::int),
                   count(*)
            FROM scenarios s
            WHERE s.request_id IS NOT NULL AND s.copied_from_id IS NULL AND s.created_at >= @since
            """,
        // Перша точка (position = 0) — перехід від старту, а не між точками.
        [MetricCatalog.AvgWalk] = """
            SELECT avg(p.walk_minutes_from_prev)::float8, count(*)
            FROM scenario_points p JOIN scenarios s ON s.id = p.scenario_id
            WHERE p.position > 0 AND s.request_id IS NOT NULL AND s.created_at >= @since
            """,
        [MetricCatalog.CardCompleteness] = """
            SELECT 100.0 * avg((coalesce(btrim(address), '') <> '' AND coalesce(btrim(opening_hours), '') <> ''
                                AND cardinality(photo_paths) > 0)::int),
                   count(*)
            FROM locations WHERE status = 'Published'
            """,
        // Розпізнані = опубліковані автоматично + потрапили в чергу; схвалені з черги події автоматичними не є.
        [MetricCatalog.AutoRecognized] = """
            WITH auto AS (
                SELECT count(*) AS n FROM events e
                WHERE e.created_at >= @since
                  AND NOT EXISTS (SELECT 1 FROM moderation_items m WHERE m.event_id = e.id)),
            queued AS (SELECT count(*) AS n FROM moderation_items WHERE created_at >= @since)
            SELECT 100.0 * auto.n / NULLIF(auto.n + queued.n, 0), (auto.n + queued.n)::int FROM auto, queued
            """,
        // Явні дублікати (duplicate_of_id) і ті, що проскочили перевірку: та сама назва (pg_trgm ≥ 0.5),
        // той самий майданчик і початок у межах години від раніше створеної події.
        [MetricCatalog.Duplicates] = """
            SELECT 100.0 * avg((e.duplicate_of_id IS NOT NULL OR EXISTS (
                       SELECT 1 FROM events o
                       WHERE o.id <> e.id AND (o.created_at, o.id) < (e.created_at, e.id)
                         AND o.status <> 'Hidden'
                         AND (o.venue_id = e.venue_id OR (o.venue_id IS NULL AND e.venue_id IS NULL
                              AND lower(coalesce(o.venue_name, '')) = lower(coalesce(e.venue_name, ''))))
                         AND abs(extract(epoch FROM o.starts_at - e.starts_at)) <= 3600
                         AND similarity(o.title, e.title) >= 0.5))::int),
                   count(*)
            FROM events e WHERE e.created_at >= @since
            """,
        [MetricCatalog.GenerationP95] = """
            SELECT percentile_cont(0.95) WITHIN GROUP (ORDER BY duration_ms) / 1000.0, count(*)
            FROM scenario_requests WHERE created_at >= @since
            """,
        // Запуски в черзі чи в роботі ще не мають результату.
        [MetricCatalog.SourceRunSuccess] = """
            SELECT 100.0 * avg((status = 'Succeeded')::int), count(*)
            FROM source_runs WHERE status IN ('Succeeded', 'Failed') AND created_at >= @since
            """,
        [MetricCatalog.RoutingAvailability] = """
            SELECT 100.0 * avg((NOT routing_fallback)::int), count(*)
            FROM scenario_requests WHERE created_at >= @since
            """,
    };

    /// <summary>Обчислює всі показники на момент <paramref name="now"/>, не зберігаючи.</summary>
    public async Task<IReadOnlyDictionary<string, Measurement>> MeasureAsync(DateTime now, CancellationToken ct)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }

        var result = new Dictionary<string, Measurement>();
        foreach (var metric in MetricCatalog.All)
        {
            await using var command = new NpgsqlCommand(Queries[metric.Code], connection);
            command.Parameters.AddWithValue("since", now - MetricCatalog.Window);
            await using var reader = await command.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            var value = reader.IsDBNull(0) ? (double?)null : Math.Round(Convert.ToDouble(reader.GetValue(0)), 2);
            var n = reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1));
            result[metric.Code] = new Measurement(value, n);
        }

        return result;
    }

    /// <summary>Обчислює показники й додає зріз (по рядку на показник) у <c>metric_snapshots</c>.</summary>
    public async Task<IReadOnlyList<MetricSnapshot>> ComputeAndSaveAsync(DateTime now, CancellationToken ct)
    {
        var measured = await MeasureAsync(now, ct);
        var snapshots = MetricCatalog.All.Select(m => new MetricSnapshot
        {
            MetricCode = m.Code,
            Value = measured[m.Code].Value,
            Target = m.Target,
            SampleSize = measured[m.Code].SampleSize,
            ComputedAt = now,
        }).ToList();
        db.MetricSnapshots.AddRange(snapshots);
        await db.SaveChangesAsync(ct);
        return snapshots;
    }
}
