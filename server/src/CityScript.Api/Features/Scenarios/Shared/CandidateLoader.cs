using CityScript.Api.Common.Geo;
using CityScript.Api.Common.OpeningHours;
using CityScript.Api.Common.Time;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Що й де шукати.</summary>
public sealed record CandidateQuery(
    GeoPoint Center,
    double RadiusMeters,
    DateTime WindowStartUtc,
    DateTime WindowEndUtc,
    bool IncludeEvents,
    IReadOnlySet<Guid> Exclude)
{
    /// <summary>Обраний район: кандидати — місця району й прикордонні з буфера; null — лише радіус.</summary>
    public string? DistrictCode { get; init; }

    /// <summary>Буфер району для подій; null — як для локацій (<see cref="CandidateLoader.DistrictBufferMeters"/>).</summary>
    public double? EventBufferMeters { get; init; }
}

/// <summary>Кандидати з БД (spec §4.1, крок 2): видимі локації й опубліковані події в радіусі, з балами.</summary>
public sealed class CandidateLoader(AppDbContext db)
{
    private const int DefaultEventMinutes = 120;

    /// <summary>Буфер сусідніх районів: не далі цієї відстані від якоїсь опублікованої локації обраного району.</summary>
    public const double DistrictBufferMeters = 1750;

    /// <summary>Розширений буфер для подій, коли користувач явно хоче подію (wantEvent = yes).</summary>
    public const double EventBufferMeters = 2750;

    /// <summary>
    /// Відсікає місця, недоречні для компанії, і ті, що з відомими годинами закриті весь час вікна;
    /// події — лише з квитком у межах бюджету.
    /// </summary>
    public async Task<List<Candidate>> LoadAsync(ScenarioParams p, CandidateQuery q, CancellationToken ct)
    {
        var center = KyivGeo.CreatePoint(q.Center.Lat, q.Center.Lng);
        var locations = await InDistrictOrBuffer(db.Locations.AsNoTracking()
                .Where(l => l.Status == LocationStatus.Published && l.Point.IsWithinDistance(center, q.RadiusMeters)), q.DistrictCode)
            .Select(l => new
            {
                l.Id,
                l.Name,
                l.Description,
                l.CategoryCode,
                l.Category!.Interest,
                l.Point,
                l.OpeningHours,
                l.PriceLevel,
                l.AvgCheckUah,
                l.VisitMinutes,
                l.Source,
                l.DistrictCode,
                Tags = l.Tags.Select(t => new { t.TagCode, t.Confidence }).ToList(),
            })
            .ToListAsync(ct);

        var result = new List<Candidate>();
        foreach (var l in locations)
        {
            if (q.Exclude.Contains(l.Id) || !Scoring.IsAllowed(p, l.CategoryCode, l.Name, l.Description))
            {
                continue;
            }

            var hours = OpeningHours.TryParse(l.OpeningHours);
            if (hours is not null && !IsOpenSometime(hours, q.WindowStartUtc, q.WindowEndUtc))
            {
                continue;
            }

            var cost = Scoring.EstimateCost(l.AvgCheckUah, l.PriceLevel);
            var tags = l.Tags.GroupBy(t => t.TagCode).ToDictionary(g => g.Key, g => g.Max(t => t.Confidence));
            result.Add(new Candidate
            {
                LocationId = l.Id,
                Name = l.Name,
                CategoryCode = l.CategoryCode,
                Interest = l.Interest,
                Point = new GeoPoint(l.Point.Y, l.Point.X),
                VisitMinutes = StayLimits.VisitMinutes(l.CategoryCode, l.VisitMinutes, p.DurationHours),
                MaxStayMinutes = StayLimits.MaxStayMinutes(l.CategoryCode, p.DurationHours),
                CostUah = cost,
                Hours = hours,
                Tags = tags.Where(t => t.Value >= 0.5f).OrderByDescending(t => t.Value).Select(t => t.Key).Take(4).ToList(),
                IsInSelectedDistrict = q.DistrictCode is null || l.DistrictCode == q.DistrictCode,
                Score = Scoring.Score(p, new ScoringInput(l.Interest, l.CategoryCode, tags, cost,
                    IsCurated: l.Source == LocationSource.Manual, IsEvent: false, HoursUnknown: hours is null, l.DistrictCode)),
            });
        }

        if (q.IncludeEvents)
        {
            result.AddRange(await LoadEventsAsync(p, q, center, ct));
        }

        return result;
    }

    /// <summary>Лише події (з тими ж фільтрами дати, бюджету, компанії й району), без локацій.</summary>
    public Task<List<Candidate>> LoadEventsAsync(ScenarioParams p, CandidateQuery q, CancellationToken ct) =>
        LoadEventsAsync(p, q, KyivGeo.CreatePoint(q.Center.Lat, q.Center.Lng), ct);

    private async Task<List<Candidate>> LoadEventsAsync(
        ScenarioParams p, CandidateQuery q, NetTopologySuite.Geometries.Point center, CancellationToken ct)
    {
        var buffer = q.EventBufferMeters ?? DistrictBufferMeters;
        var events = await db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.DuplicateOfId == null && e.Venue != null
                        && e.Venue.Status == LocationStatus.Published
                        && e.StartsAt >= q.WindowStartUtc && e.StartsAt < q.WindowEndUtc
                        && e.Venue.Point.IsWithinDistance(center, q.RadiusMeters)
                        && (p.BudgetPerPerson == null || e.PriceMin == null || e.PriceMin <= p.BudgetPerPerson)
                        && (q.DistrictCode == null || e.Venue.DistrictCode == q.DistrictCode
                            || db.Locations.Any(d => d.DistrictCode == q.DistrictCode && d.Status == LocationStatus.Published
                                                     && d.Point.IsWithinDistance(e.Venue.Point, buffer))))
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.StartsAt,
                e.EndsAt,
                e.PriceMin,
                e.Interest,
                e.AtmosphereTags,
                e.AtmosphereConfidence,
                VenueCategory = e.Venue!.CategoryCode,
                VenueName = e.Venue.Name,
                VenueDescription = e.Venue.Description,
                VenueInterest = e.Venue.Category!.Interest,
                e.Venue.Point,
                e.Venue.DistrictCode,
            })
            .ToListAsync(ct);

        return events
            .Where(e => !q.Exclude.Contains(e.Id) && Scoring.IsAllowed(p, e.VenueCategory, e.VenueName, e.VenueDescription))
            .Select(e =>
            {
                var interest = e.Interest ?? e.VenueInterest;
                var tags = e.AtmosphereTags.Distinct().ToDictionary(t => t, _ => e.AtmosphereConfidence ?? 0.7f);
                var cost = e.PriceMin ?? 0;
                var minutes = e.EndsAt is { } end ? (int)Math.Clamp((end - e.StartsAt).TotalMinutes, 30, 240) : DefaultEventMinutes;
                return new Candidate
                {
                    EventId = e.Id,
                    Name = e.Title,
                    CategoryCode = e.VenueCategory,
                    Interest = interest,
                    Point = new GeoPoint(e.Point.Y, e.Point.X),
                    VisitMinutes = minutes,
                    CostUah = cost,
                    FixedStartUtc = DateTime.SpecifyKind(e.StartsAt, DateTimeKind.Utc),
                    Tags = tags.Keys.Take(4).ToList(),
                    IsInSelectedDistrict = q.DistrictCode is null || e.DistrictCode == q.DistrictCode,
                    Score = Scoring.Score(p, new ScoringInput(interest, e.VenueCategory, tags, cost,
                        IsCurated: false, IsEvent: true, HoursUnknown: false, e.DistrictCode)),
                };
            })
            .ToList();
    }

    // Основні кандидати — у районі; прикордонні — з інших районів, не далі буфера від місць району (ST_DWithin).
    private IQueryable<Domain.Location> InDistrictOrBuffer(IQueryable<Domain.Location> query, string? districtCode) =>
        districtCode is null ? query : query.Where(l => l.DistrictCode == districtCode
            || db.Locations.Any(d => d.DistrictCode == districtCode && d.Status == LocationStatus.Published
                                     && d.Point.IsWithinDistance(l.Point, DistrictBufferMeters)));

    private static bool IsOpenSometime(OpeningHours hours, DateTime fromUtc, DateTime toUtc)
    {
        for (var t = fromUtc; t < toUtc; t = t.AddMinutes(15))
        {
            if (hours.IsOpenAt(KyivTime.ToLocal(t)))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Відбір пулу для OSRM <c>table</c> (≤ 60 кандидатів).</summary>
public static class CandidatePool
{
    public const int Size = 60;

    private const int MaxPerCategory = 12;

    private const int GuaranteedEvents = 10;

    private const int GuaranteedFood = 6;

    private const int GuaranteedPerInterest = 6;

    // Перша точка має бути в обраному районі — прикордонні кандидати не повинні витіснити всі місця району.
    private const int GuaranteedInDistrict = 10;

    // Попередній бал трохи штрафує далекі місця: у пул мають потрапити ті, до кого реально дійти.
    private const double DistancePenaltyPerKm = 0.05;

    // В OSM той самий парк часто є двічі (точка й контур) — інакше «різні» варіанти збігаються.
    private const double SameNameRadiusMeters = 150;

    /// <summary>Найкращі за попереднім балом з обмеженням на категорію; події й «кухня» — гарантовано, якщо потрібні.</summary>
    public static List<Candidate> Select(IReadOnlyList<Candidate> all, GeoPoint start, ScenarioParams p)
    {
        var ranked = new List<Candidate>();
        var kept = new List<(GeoPoint Point, HashSet<string> Words)>();
        foreach (var c in all
                     .OrderByDescending(c => c.Score - DistancePenaltyPerKm * start.DistanceMeters(c.Point) / 1000)
                     .ThenBy(c => c.Id))
        {
            if (!c.IsEvent)
            {
                var words = NameWords(c.Name);
                if (kept.Any(k => k.Point.DistanceMeters(c.Point) < SameNameRadiusMeters && IsSameName(k.Words, words)))
                {
                    continue;
                }

                kept.Add((c.Point, words));
            }

            ranked.Add(c);
        }

        var pool = new List<Candidate>();
        if (ranked.Any(c => !c.IsInSelectedDistrict))
        {
            pool.AddRange(ranked.Where(c => c.IsInSelectedDistrict && !c.IsEvent).Take(GuaranteedInDistrict));
        }

        if (p.WantEvent == WantEvent.Yes)
        {
            pool.AddRange(ranked.Where(c => c.IsEvent).Take(GuaranteedEvents));
        }

        if (p.RequiresFood)
        {
            pool.AddRange(ranked.Where(c => !c.IsEvent && c.Interest == Interest.Food && !pool.Contains(c)).Take(GuaranteedFood));
        }

        if (p.Interests.Count > 1)
        {
            // Інакше найсильніший інтерес витісняє інші з пулу, і покрити кожен обраний неможливо.
            foreach (var interest in p.Interests)
            {
                pool.AddRange(ranked.Where(c => c.Interest == interest && !pool.Contains(c)).Take(GuaranteedPerInterest));
            }
        }

        foreach (var c in ranked)
        {
            if (pool.Count >= Size)
            {
                break;
            }

            if (!pool.Contains(c) && pool.Count(x => x.CategoryCode == c.CategoryCode) < MaxPerCategory)
            {
                pool.Add(c);
            }
        }

        return pool;
    }

    // «Замок Річарда Левове Серце» і «Замок Річарда — Левине серце»: 3 з 4 слів спільні.
    // Одне спільне слово («Кафе …») — ще не дубль.
    private static bool IsSameName(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0)
        {
            return false;
        }

        var common = a.Intersect(b).Count();
        return a.SetEquals(b) || (common >= 2 && (double)common / Math.Min(a.Count, b.Count) >= 0.6);
    }

    private static HashSet<string> NameWords(string name) =>
        System.Text.RegularExpressions.Regex.Split(name.ToLowerInvariant(), @"[^\p{L}\p{N}]+")
            .Where(w => w.Length >= 3)
            .ToHashSet();
}
