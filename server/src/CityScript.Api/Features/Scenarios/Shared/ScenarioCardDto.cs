using CityScript.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Коротка картка сценарію для списків «Мої сценарії» і каталогу опублікованих.</summary>
public sealed record ScenarioCardDto(
    Guid Id,
    string Title,
    string? AtmosphereText,
    DateTime CreatedAt,
    DateTime? PublishedAt,
    DateTime StartAt,
    int TotalMinutes,
    int TotalCostUah,
    IReadOnlyList<string> PlaceNames,
    string? CoverPhotoUrl,
    string CoverIcon,
    string? PublicSlug,
    bool IsInCatalog,
    int ViewsCount,
    int CopiesCount);

/// <summary>Побудова <see cref="ScenarioCardDto"/>.</summary>
public static class ScenarioCards
{
    /// <summary>Точки з місцями — достатньо для назв і обкладинки.</summary>
    public static IQueryable<Scenario> WithPlaces(IQueryable<Scenario> query) => query
        .Include(s => s.Points).ThenInclude(p => p.Location!).ThenInclude(l => l.Category)
        .Include(s => s.Points).ThenInclude(p => p.Event!).ThenInclude(e => e.Venue!).ThenInclude(v => v.Category)
        .AsSplitQuery();

    /// <summary>Картка: обкладинка — перше фото серед точок.</summary>
    public static ScenarioCardDto ToCard(Scenario s)
    {
        var places = s.Points.OrderBy(p => p.Position).Select(p => (Location: p.Location ?? p.Event?.Venue, p.Event)).ToList();
        var cover = places.Select(x => x.Event?.ImageUrl ?? (x.Location is { } l ? ScenarioReader.PhotoUrl(l) : null)).FirstOrDefault(u => u is not null);
        return new ScenarioCardDto(
            s.Id,
            s.Title,
            s.AtmosphereText,
            Utc(s.CreatedAt),
            s.PublishedAt is { } at ? Utc(at) : null,
            Utc(s.StartAt),
            s.TotalMinutes,
            s.TotalCostUah,
            places.Select(x => x.Event?.Title ?? x.Location?.Name ?? "").ToList(),
            cover,
            places.FirstOrDefault().Location?.Category?.Icon ?? "map-pin",
            s.PublicSlug,
            s.IsInCatalog,
            s.ViewsCount,
            s.CopiesCount);
    }

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
