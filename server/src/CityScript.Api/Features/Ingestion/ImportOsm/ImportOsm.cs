using System.Data;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CityScript.Api.Features.Ingestion.ImportOsm;

/// <summary>
/// Зріз «Імпорт локацій з OSM» (S-01, S-02, spec §4.4). Довга операція — ніколи не в HTTP-запиті:
/// запускається консольною командою <c>import-osm</c> (а в Етапі 7 — фоновим воркером через <c>Channel</c>).
/// </summary>
/// <remarks>
/// Upsert за (osm_type, osm_id); записи <c>source = Manual</c> не змінюються. OSM-об'єкт не імпортується
/// (уже наявний — переходить у <c>Rejected</c>), якщо не пройшов фільтр якості <see cref="OsmQuality"/> (§4.4c)
/// або поруч є ручна локація-дублікат (§4.4b): ≤ 100 м (для великих об'єктів — парків, оглядових майданчиків,
/// пам'яток — ≤ 300 м), нормалізована схожість назви ≥ 0.6 і та сама категорія.
/// Нові записи з wikidata — <c>Published</c>, решта — <c>Pending</c> до перевірки через Serper (§4.4d).
/// Після імпорту — пакетне тегування атмосфери (Haiku) для нових і змінених локацій.
/// </remarks>
public static class ImportOsm
{
    public const double ManualDuplicateRadiusMeters = 100;

    // OSM ставить точку великого об'єкта в центр полігона, а кураторську — біля входу (ботсад Фоміна: 111 м).
    public const double LargeObjectDuplicateRadiusMeters = 300;

    public static readonly string[] LargeObjectCategories = ["park", "viewpoint", "landmark"];

    public const double ManualDuplicateSimilarity = 0.6;

    private const int SaveChunk = 500;

    /// <summary>Виконує запуск імпорту OSM.</summary>
    public sealed class Handler(AppDbContext db, OverpassClient overpass, AtmosphereTagger tagger, ILogger<Handler> logger)
    {
        /// <summary>
        /// Виконує запуск <paramref name="runId"/> (запис <c>source_runs</c> у стані <c>Queued</c>):
        /// оновлює стан, лічильники й <c>next_run_at</c> джерела. Помилка не кидається назовні — пишеться в журнал запусків.
        /// </summary>
        public async Task<SourceRun> RunAsync(Guid runId, CancellationToken ct)
        {
            var run = await db.SourceRuns.Include(r => r.Source).SingleAsync(r => r.Id == runId, ct);
            run.Status = SourceRunStatus.Running;
            run.StartedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            try
            {
                if (!await db.Districts.AnyAsync(ct))
                {
                    throw new InvalidOperationException("Райони не завантажені: спершу запустіть scripts/kyiv_boundary.py");
                }

                var elements = await overpass.FetchAllAsync(ct);
                run.ItemsFetched = elements.Count;
                await db.SaveChangesAsync(ct);

                var hints = await UpsertAsync(elements, run, ct);

                // Тегуються всі непротеговані, зокрема кураторські без тегів, а не лише щойно імпортовані.
                var tagging = await tagger.TagPendingAsync(hints, async tagged =>
                {
                    logger.LogInformation("Тегування атмосфери: {count} локацій", tagged);
                    await Task.CompletedTask;
                }, ct);

                run.Status = SourceRunStatus.Succeeded;
                run.ErrorText = tagging.Error is null
                    ? null
                    : $"Імпорт завершено, але тегування відкладено ({tagging.Remaining} локацій): {tagging.Error}";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Імпорт OSM не вдався");
                db.ChangeTracker.Clear();
                db.Attach(run);
                run.Status = SourceRunStatus.Failed;
                run.ErrorText = ex.Message.Length > 4000 ? ex.Message[..4000] : ex.Message;
            }

            run.FinishedAt = DateTime.UtcNow;
            var source = await db.Sources.SingleAsync(s => s.Id == run.SourceId, ct);
            source.LastRunId = run.Id;
            source.NextRunAt = run.FinishedAt.Value.AddMinutes(source.IntervalMinutes);
            await db.SaveChangesAsync(ct);

            logger.LogInformation("Імпорт OSM: {status}, отримано {fetched}, створено/оновлено {created}",
                run.Status, run.ItemsFetched, run.ItemsCreated);
            return run;
        }

        private async Task<Dictionary<Guid, string>> UpsertAsync(IReadOnlyList<OsmElement> elements, SourceRun run, CancellationToken ct)
        {
            var candidates = elements
                .GroupBy(e => (e.Type, e.Id))
                .Select(g => g.First())
                .Where(e => e.Tags is not null && e.PointLat is not null && e.PointLng is not null
                            && KyivGeo.IsInBounds(e.PointLat.Value, e.PointLng.Value)
                            && OsmMapper.MapCategory(e.Tags) is not null)
                .Select(e =>
                {
                    // Відкинуті теж ідуть далі: уже імпортований запис треба перевести в Rejected.
                    var rejection = OsmQuality.Check(e.Tags!, e.Timestamp);
                    return (Element: e, Rejection: rejection, Place: rejection is null ? OsmMapper.Map(e.Tags) : null);
                })
                .ToList();

            var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Code, ct);
            var geo = await ResolveDistrictsAsync(candidates
                .Select(c => (c.Element.PointLat!.Value, c.Element.PointLng!.Value, c.Place?.Name ?? "",
                    c.Place?.CategoryCode ?? ""))
                .ToList(), ct);
            var existing = await db.Locations
                .Where(l => l.Source == LocationSource.Osm)
                .Include(l => l.Tags)
                .ToDictionaryAsync(l => (l.OsmType!, l.OsmId!.Value), ct);

            var hints = new Dictionary<Guid, string>();
            int created = 0, updated = 0, skippedOutside = 0, skippedManual = 0, rejectedExisting = 0, pending = 0;
            var filtered = new Dictionary<OsmRejection, int>();

            for (var i = 0; i < candidates.Count; i++)
            {
                var (element, rejection, place) = candidates[i];
                var (district, manualDuplicate) = geo[i];
                if (district is null)
                {
                    skippedOutside++;
                    continue;
                }

                var key = (element.Type, element.Id);
                existing.TryGetValue(key, out var location);
                if (rejection is not null || manualDuplicate)
                {
                    if (rejection is { } reason)
                    {
                        filtered[reason] = filtered.GetValueOrDefault(reason) + 1;
                    }
                    else if (location is null)
                    {
                        skippedManual++;
                    }

                    // Нового не створюємо, а вже імпортований відкидаємо, не видаляючи (на нього можуть посилатися сценарії).
                    if (location is not null && location.Status != LocationStatus.Rejected)
                    {
                        location.Status = LocationStatus.Rejected;
                        rejectedExisting++;
                        pending++;
                    }

                    continue;
                }

                var tags = element.Tags!;
                var completeness = OsmQuality.Completeness(tags);

                var category = categories[place!.CategoryCode];
                var point = KyivGeo.CreatePoint(element.PointLat!.Value, element.PointLng!.Value);

                if (location is null)
                {
                    location = new Location
                    {
                        Id = Guid.NewGuid(),
                        OsmType = element.Type,
                        OsmId = element.Id,
                        Name = place.Name,
                        CategoryCode = place.CategoryCode,
                        DistrictCode = district,
                        Point = point,
                        Source = LocationSource.Osm,
                        Status = OsmQuality.InitialStatus(tags),
                        OsmUpdatedAt = element.Timestamp,
                        OsmCompleteness = completeness,
                        PriceLevel = category.DefaultPriceLevel,
                        VisitMinutes = category.DefaultVisitMinutes,
                    };
                    Apply(location, place);
                    db.Locations.Add(location);
                    existing[key] = location;
                    created++;
                }
                else
                {
                    // Зміна суті місця — привід перетегувати атмосферу.
                    var meaningfulChange = location.Name != place.Name
                        || location.CategoryCode != place.CategoryCode
                        || location.Description != place.Description;
                    var changed = meaningfulChange
                        || location.Address != place.Address
                        || location.OpeningHours != place.OpeningHours
                        || location.SourceUrl != place.Website
                        || location.CommonsImage != place.CommonsImage
                        || location.DistrictCode != district
                        || !location.Point.EqualsExact(point, 1e-7);
                    // Відкинуте (перевіркою Serper чи вручну) не повертаємо; pending з новою wikidata — публікуємо.
                    var publish = location.Status == LocationStatus.Pending
                                  && OsmQuality.InitialStatus(tags) == LocationStatus.Published;
                    var metaChanged = location.OsmUpdatedAt != element.Timestamp || location.OsmCompleteness != completeness;
                    if (!changed && !publish && !metaChanged)
                    {
                        continue;
                    }

                    if (publish)
                    {
                        location.Status = LocationStatus.Published;
                    }

                    location.OsmUpdatedAt = element.Timestamp;
                    location.OsmCompleteness = completeness;
                    if (!changed)
                    {
                        updated++;
                        if (++pending >= SaveChunk)
                        {
                            await db.SaveChangesAsync(ct);
                            pending = 0;
                        }

                        continue;
                    }

                    if (location.CategoryCode != place.CategoryCode)
                    {
                        location.PriceLevel = category.DefaultPriceLevel;
                        location.VisitMinutes = category.DefaultVisitMinutes;
                    }

                    location.Name = place.Name;
                    location.CategoryCode = place.CategoryCode;
                    location.DistrictCode = district;
                    location.Point = point;
                    Apply(location, place);
                    if (meaningfulChange)
                    {
                        location.Tags.RemoveAll(t => t.Source == TagSource.Llm);
                        location.AtmosphereConfidence = null;
                    }

                    updated++;
                }

                hints[location.Id] = place.Hint;
                if (++pending >= SaveChunk)
                {
                    await db.SaveChangesAsync(ct);
                    pending = 0;
                }
            }

            run.ItemsCreated = created + updated;
            await db.SaveChangesAsync(ct);
            logger.LogInformation(
                "OSM upsert: нових {created}, оновлено {updated}, поза Києвом {outside}, дублікати ручних {manual}, " +
                "відфільтровано {filtered}, переведено в Rejected {rejected}",
                created, updated, skippedOutside, skippedManual,
                string.Join(", ", filtered.Select(f => $"{f.Key}: {f.Value}")), rejectedExisting);
            return hints;
        }

        private static void Apply(Location location, OsmPlace place)
        {
            location.Address = place.Address;
            location.OpeningHours = place.OpeningHours;
            location.Description = place.Description;
            location.SourceUrl = place.Website;
            location.CommonsImage = place.CommonsImage;
        }

        /// <summary>
        /// Одним SQL-запитом: район кожної точки (ST_Contains) і чи є в радіусі 100 м (великі об'єкти — 300 м) ручна локація тієї ж категорії
        /// зі схожою назвою або альтернативною назвою з <c>venue_aliases</c>.
        /// </summary>
        private async Task<List<(string? District, bool ManualDuplicate)>> ResolveDistrictsAsync(
            List<(double Lat, double Lng, string Name, string Category)> points, CancellationToken ct)
        {
            var result = Enumerable.Repeat<(string?, bool)>((null, false), points.Count).ToList();
            if (points.Count == 0)
            {
                return result;
            }

            const string sql = """
                SELECT i.idx, d.code,
                       EXISTS (
                           SELECT 1
                           FROM locations m
                           CROSS JOIN LATERAL (
                               -- Нормалізована схожість: «Театр імені Івана Франка» ⊂ «Національний … театр імені Івана Франка».
                               SELECT max(greatest(similarity(n, lower(i.name)),
                                                   word_similarity(n, lower(i.name)),
                                                   word_similarity(lower(i.name), n))) AS nsim
                               FROM (SELECT lower(m.name) AS n
                                     UNION ALL
                                     SELECT lower(a.alias::text) FROM venue_aliases a WHERE a.location_id = m.id) names
                           ) s
                           WHERE m.source = 'Manual' AND m.status <> 'Rejected'
                             AND m.category_code = i.category
                             AND ST_DWithin(m.point, ST_SetSRID(ST_MakePoint(i.lng, i.lat), 4326)::geography,
                                            CASE WHEN i.category = ANY(@large_categories) THEN @large_radius ELSE @radius END)
                             AND s.nsim >= @similarity
                       ) AS manual_duplicate
                FROM unnest(@lngs, @lats, @names, @categories) WITH ORDINALITY AS i(lng, lat, name, category, idx)
                LEFT JOIN LATERAL (
                    SELECT code FROM districts
                    WHERE ST_Contains(geom::geometry, ST_SetSRID(ST_MakePoint(i.lng, i.lat), 4326))
                    LIMIT 1
                ) d ON true
                """;

            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(ct);
            }

            await using var command = new NpgsqlCommand(sql, connection);
            command.CommandTimeout = 300;
            // NetTopologySuite: спочатку довгота, потім широта.
            command.Parameters.AddWithValue("lngs", points.Select(p => p.Lng).ToArray());
            command.Parameters.AddWithValue("lats", points.Select(p => p.Lat).ToArray());
            command.Parameters.AddWithValue("names", points.Select(p => p.Name).ToArray());
            command.Parameters.AddWithValue("categories", points.Select(p => p.Category).ToArray());
            command.Parameters.AddWithValue("radius", ManualDuplicateRadiusMeters);
            command.Parameters.AddWithValue("large_radius", LargeObjectDuplicateRadiusMeters);
            command.Parameters.AddWithValue("large_categories", LargeObjectCategories);
            command.Parameters.AddWithValue("similarity", ManualDuplicateSimilarity);

            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var index = (int)reader.GetInt64(0) - 1;
                result[index] = (reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetBoolean(2));
            }

            return result;
        }
    }
}
