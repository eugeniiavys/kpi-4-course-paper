using System.Text.Json;
using CityScript.Api.Common.Places;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.Shared;

public sealed record LatLngDto(double Lat, double Lng);

/// <summary>
/// Місце точки: локація або подія (тоді <see cref="LocationId"/> — її майданчик). <see cref="PhotoUrls"/>, сайт і Instagram —
/// локації чи майданчика події, щоб «Детальніше» працювало так само, як у каталозі.
/// </summary>
public sealed record PlaceDto(
    string Kind,
    Guid Id,
    Guid? LocationId,
    string Name,
    string CategoryCode,
    string CategoryName,
    string CategoryIcon,
    string? Address,
    LatLngDto Point,
    string? PhotoUrl,
    IReadOnlyList<string> Tags,
    short PriceLevel,
    string? OpeningHours,
    string? SourceUrl,
    string? TicketUrl,
    DateTime? StartsAt,
    IReadOnlyList<string> PhotoUrls,
    string? WebsiteUrl,
    string? InstagramUrl);

public sealed record ScenarioPointDto(
    Guid Id,
    int Position,
    DateTime ArriveAt,
    int StayMinutes,
    int WalkMinutesFromPrev,
    int WalkMetersFromPrev,
    int EstCostUah,
    bool IsFixedTime,
    PlaceDto Place);

public sealed record ScenarioDto(
    Guid Id,
    string Title,
    string? AtmosphereText,
    DateTime StartAt,
    LatLngDto Start,
    int TotalMinutes,
    int TotalCostUah,
    int TotalWalkMinutes,
    int TotalWalkMeters,
    bool RoutingIsApproximate,
    bool IsSaved,
    bool IsMine,
    string? PublicSlug,
    bool IsInCatalog,
    ScenarioParams Params,
    IReadOnlyList<ScenarioPointDto> Points,
    IReadOnlyList<double[]> Route,
    ScenarioRatingDto? MyRating = null);

/// <summary>Оцінка сценарію поточним користувачем (лише власнику; гостю й на <c>/p/{slug}</c> — null).</summary>
public sealed record ScenarioRatingDto(int Score, string? Comment, DateTime UpdatedAt)
{
    /// <summary>DTO з сутності.</summary>
    public static ScenarioRatingDto From(ScenarioRating r) =>
        new(r.Relevance, r.Comment, DateTime.SpecifyKind(r.UpdatedAt, DateTimeKind.Utc));
}

/// <summary>Читає сценарії разом із точками, місцями й маршрутом і перетворює на DTO.</summary>
public static class ScenarioReader
{
    private const float VisibleTagConfidence = 0.5f;

    /// <summary>Сценарій з усім потрібним для DTO (або null).</summary>
    public static Task<Scenario?> FindAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        WithDetails(db.Scenarios).FirstOrDefaultAsync(s => s.Id == id, ct);

    /// <summary>
    /// Кілька сценаріїв у порядку <paramref name="ids"/>; <paramref name="userId"/> — для ознаки «мій» і оцінки власника
    /// (без оцінки — <paramref name="withRating"/> = false, як на публічній сторінці).
    /// </summary>
    public static async Task<List<ScenarioDto>> LoadDtosAsync(
        AppDbContext db, IReadOnlyList<Guid> ids, Guid? userId, CancellationToken ct, bool withRating = true)
    {
        var scenarios = await WithDetails(db.Scenarios.AsNoTracking()).Where(s => ids.Contains(s.Id)).ToListAsync(ct);
        var ratings = userId is null || !withRating
            ? []
            : await db.ScenarioRatings.AsNoTracking().Where(r => r.UserId == userId && ids.Contains(r.ScenarioId)).ToListAsync(ct);
        return ids.Select(id =>
        {
            var s = scenarios.First(x => x.Id == id);
            var rating = s.OwnerId == userId ? ratings.FirstOrDefault(r => r.ScenarioId == id) : null;
            return ToDto(s, userId, rating);
        }).ToList();
    }

    /// <summary>Один сценарій як DTO.</summary>
    public static async Task<ScenarioDto> LoadDtoAsync(AppDbContext db, Guid id, Guid? userId, CancellationToken ct, bool withRating = true) =>
        (await LoadDtosAsync(db, [id], userId, ct, withRating))[0];

    /// <summary>Сценарій з усім потрібним для DTO за публічним посиланням (або null).</summary>
    public static Task<Scenario?> FindBySlugAsync(AppDbContext db, string slug, CancellationToken ct) =>
        WithDetails(db.Scenarios).FirstOrDefaultAsync(s => s.PublicSlug == slug && !s.IsHiddenByAdmin, ct);

    /// <summary>DTO сценарію.</summary>
    public static ScenarioDto ToDto(Scenario s, Guid? userId, ScenarioRating? rating = null)
    {
        var points = s.Points.OrderBy(p => p.Position).Select(ToDto).ToList();
        return new ScenarioDto(
            s.Id,
            s.Title,
            s.AtmosphereText,
            AsUtc(s.StartAt),
            new LatLngDto(s.StartPoint.Y, s.StartPoint.X),
            s.TotalMinutes,
            s.TotalCostUah,
            points.Sum(p => p.WalkMinutesFromPrev),
            points.Sum(p => p.WalkMetersFromPrev),
            s.RoutingIsApproximate,
            s.IsSaved,
            s.OwnerId is not null && s.OwnerId == userId,
            s.PublicSlug,
            s.IsInCatalog,
            JsonSerializer.Deserialize<ScenarioParams>(s.Params, ScenarioJson.Options)!,
            points,
            s.Route is null ? [] : JsonSerializer.Deserialize<GeoJsonLine>(s.Route.Polyline, ScenarioJson.Options)!.Coordinates,
            rating is null ? null : ScenarioRatingDto.From(rating));
    }

    /// <summary>URL першого власного фото або null (тоді клієнт показує заглушку).</summary>
    public static string? PhotoUrl(Location l) => LocationLinks.PhotoUrls(l).FirstOrDefault();

    /// <summary>DTO місця-локації.</summary>
    public static PlaceDto ToPlace(Location l)
    {
        var photos = LocationLinks.PhotoUrls(l);
        var (website, instagram) = LocationLinks.From(l.SourceUrl);
        return new PlaceDto(
            "location", l.Id, l.Id, l.Name, l.CategoryCode, l.Category?.NameUk ?? l.CategoryCode, l.Category?.Icon ?? "map-pin",
            l.Address, new LatLngDto(l.Point.Y, l.Point.X), photos.FirstOrDefault(), VisibleTags(l.Tags.Select(t => (t.TagCode, t.Confidence))),
            l.PriceLevel, l.OpeningHours, l.SourceUrl, null, null, photos, website, instagram);
    }

    private static ScenarioPointDto ToDto(ScenarioPoint p) => new(
        p.Id, p.Position, AsUtc(p.ArriveAt), p.StayMinutes, p.WalkMinutesFromPrev, p.WalkMetersFromPrev, p.EstCostUah,
        p.IsFixedTime, p.Event is { } e ? ToPlace(e) : ToPlace(p.Location!));

    private static PlaceDto ToPlace(Event e)
    {
        var venue = e.Venue!;
        var photos = LocationLinks.PhotoUrls(venue);
        var (website, instagram) = LocationLinks.From(venue.SourceUrl);
        return new PlaceDto(
            "event", e.Id, venue.Id, e.Title, venue.CategoryCode, venue.Category?.NameUk ?? venue.CategoryCode,
            venue.Category?.Icon ?? "ticket", venue.Address, new LatLngDto(venue.Point.Y, venue.Point.X),
            e.ImageUrl ?? photos.FirstOrDefault(), e.AtmosphereTags, venue.PriceLevel, null, e.SourceUrl, e.TicketUrl, AsUtc(e.StartsAt),
            photos, website, instagram);
    }

    private static IReadOnlyList<string> VisibleTags(IEnumerable<(string Code, float Confidence)> tags) =>
        tags.Where(t => t.Confidence >= VisibleTagConfidence).OrderByDescending(t => t.Confidence).Select(t => t.Code).ToList();

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static IQueryable<Scenario> WithDetails(IQueryable<Scenario> query) => query
        .Include(s => s.Route)
        .Include(s => s.Points).ThenInclude(p => p.Location!).ThenInclude(l => l.Category)
        .Include(s => s.Points).ThenInclude(p => p.Location!).ThenInclude(l => l.Tags)
        .Include(s => s.Points).ThenInclude(p => p.Event!).ThenInclude(e => e.Venue!).ThenInclude(v => v.Category)
        .AsSplitQuery();
}

/// <summary>GeoJSON LineString у <c>scenario_route.polyline</c>.</summary>
public sealed record GeoJsonLine(string Type, IReadOnlyList<double[]> Coordinates)
{
    /// <summary>Лінія з координат [lng, lat].</summary>
    public static GeoJsonLine From(IReadOnlyList<double[]> coordinates) => new("LineString", coordinates);
}

/// <summary>Налаштування JSON для полів <c>jsonb</c> сценарію.</summary>
public static class ScenarioJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
