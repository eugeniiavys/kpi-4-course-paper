using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Places;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.GetLocation;

/// <summary>Зріз «Картка локації» (G-11): <c>GET /api/locations/{id}</c>.</summary>
/// <remarks>
/// Фото — усі з <c>photo_paths</c> у збереженому порядку (порожній масив — клієнт показує заглушку).
/// Сайт і Instagram — з <c>source_url</c> (<see cref="LocationLinks"/>); для майданчика — найближчі опубліковані події.
/// </remarks>
public sealed class GetLocation : IFeatureEndpoint
{
    public sealed record NamedDto(string Code, string Name);

    public sealed record TagDto(string Code, string Name, float Confidence);

    public sealed record UpcomingEventDto(Guid Id, string Title, DateTime StartsAt, int? PriceMin, int? PriceMax, string? ImageUrl, string? TicketUrl, string? SourceUrl);

    public sealed record Response(
        Guid Id,
        string Name,
        string? Description,
        NamedDto Category,
        Interest Interest,
        string CategoryIcon,
        NamedDto District,
        string? Address,
        double Lat,
        double Lng,
        string? OpeningHours,
        short PriceLevel,
        int? AvgCheckUah,
        int VisitMinutes,
        IReadOnlyList<TagDto> Tags,
        IReadOnlyList<string> PhotoUrls,
        string PhotoSource,
        string? SourceUrl,
        string? WebsiteUrl,
        string? InstagramUrl,
        bool IsVenue,
        IReadOnlyList<UpcomingEventDto> UpcomingEvents);

    public const int UpcomingEventsLimit = 6;

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/locations/{id:guid}", (Guid id, Handler handler, CancellationToken ct) => handler.HandleAsync(id, ct))
            .WithName("GetLocation")
            .WithTags("Locations")
            .WithSummary("Картка локації")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Читає локацію з категорією, районом і тегами.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Картка або 404 (зокрема для прихованої).</summary>
        public async Task<IResult> HandleAsync(Guid id, CancellationToken ct)
        {
            var l = await db.Locations.AsNoTracking()
                .Include(x => x.Category).Include(x => x.District).Include(x => x.Tags).ThenInclude(t => t.Tag)
                .FirstOrDefaultAsync(x => x.Id == id && x.Status == LocationStatus.Published, ct);
            if (l is null)
            {
                return Results.NotFound();
            }

            var photos = LocationLinks.PhotoUrls(l);
            var photoSource = photos.Count == 0 ? "placeholder"
                : photos[0].Contains("/serper_", StringComparison.Ordinal) ? "serper" : "upload";
            var (website, instagram) = LocationLinks.From(l.SourceUrl);
            var now = DateTime.UtcNow;
            var events = l.IsVenue
                ? await db.Events.AsNoTracking()
                    .Where(e => e.VenueId == id && e.Status == EventStatus.Published && e.DuplicateOfId == null && e.StartsAt >= now)
                    .OrderBy(e => e.StartsAt).Take(UpcomingEventsLimit)
                    .Select(e => new UpcomingEventDto(e.Id, e.Title, DateTime.SpecifyKind(e.StartsAt, DateTimeKind.Utc), e.PriceMin, e.PriceMax,
                        e.ImageUrl, e.TicketUrl, e.SourceUrl))
                    .ToListAsync(ct)
                : [];
            return Results.Ok(new Response(
                l.Id, l.Name, l.Description,
                new NamedDto(l.CategoryCode, l.Category!.NameUk), l.Category.Interest, l.Category.Icon,
                new NamedDto(l.DistrictCode, l.District!.NameUk),
                l.Address, l.Point.Y, l.Point.X, l.OpeningHours, l.PriceLevel, l.AvgCheckUah, l.VisitMinutes,
                l.Tags.OrderByDescending(t => t.Confidence).Select(t => new TagDto(t.TagCode, t.Tag!.NameUk, t.Confidence)).ToList(),
                photos,
                photoSource,
                l.SourceUrl,
                website,
                instagram,
                l.IsVenue,
                events));
        }
    }
}
