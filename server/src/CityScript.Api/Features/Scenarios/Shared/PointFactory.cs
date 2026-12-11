using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>
/// Заповнює точку сценарію даними локації або події: тривалість, вартість, бал відповідності.
/// Спільне для заміни точки (G-13) і редагування (U-11).
/// </summary>
public static class PointFactory
{
    /// <summary>Опублікована локація з категорією й тегами або null.</summary>
    public static Task<Location?> FindLocationAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        db.Locations.Include(l => l.Category).Include(l => l.Tags)
            .FirstOrDefaultAsync(l => l.Id == id && l.Status == LocationStatus.Published, ct);

    /// <summary>Опублікована подія з майданчиком або null.</summary>
    public static Task<Event?> FindEventAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        db.Events.Include(x => x.Venue!).ThenInclude(v => v.Category)
            .FirstOrDefaultAsync(x => x.Id == id && x.Status == EventStatus.Published && x.Venue != null, ct);

    /// <summary>Робить точку візитом у локацію.</summary>
    public static void SetLocation(ScenarioPoint point, Location location, ScenarioParams p)
    {
        var cost = Scoring.EstimateCost(location.AvgCheckUah, location.PriceLevel);
        (point.LocationId, point.Location, point.EventId, point.Event) = (location.Id, location, null, null);
        point.IsFixedTime = false;
        point.StayMinutes = StayLimits.VisitMinutes(location.CategoryCode, location.VisitMinutes, p.DurationHours);
        point.EstCostUah = cost;
        point.MatchScore = (float)Scoring.Score(p, new ScoringInput(location.Category!.Interest, location.CategoryCode,
            location.Tags.ToDictionary(t => t.TagCode, t => t.Confidence), cost,
            location.Source == LocationSource.Manual, IsEvent: false,
            Common.OpeningHours.OpeningHours.TryParse(location.OpeningHours) is null, location.DistrictCode));
    }

    /// <summary>Робить точку подією з фіксованим часом початку.</summary>
    public static void SetEvent(ScenarioPoint point, Event e, ScenarioParams p)
    {
        (point.EventId, point.Event, point.LocationId, point.Location) = (e.Id, e, null, null);
        point.IsFixedTime = true;
        point.StayMinutes = e.EndsAt is { } end ? (int)Math.Clamp((end - e.StartsAt).TotalMinutes, 30, 240) : 120;
        point.EstCostUah = e.PriceMin ?? 0;
        point.MatchScore = (float)Scoring.Score(p, new ScoringInput(e.Interest ?? e.Venue!.Category!.Interest,
            e.Venue!.CategoryCode, e.AtmosphereTags.Distinct().ToDictionary(t => t, _ => e.AtmosphereConfidence ?? 0.7f),
            point.EstCostUah, IsCurated: false, IsEvent: true, HoursUnknown: false, e.Venue.DistrictCode));
    }
}
