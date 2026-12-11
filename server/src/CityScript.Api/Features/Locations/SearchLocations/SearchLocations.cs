using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Places;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.SearchLocations;

/// <summary>
/// Зріз «Каталог локацій» (U-16, U-18, U-19, UI-12):
/// <c>GET /api/locations?query=&amp;categories=&amp;interest=&amp;districts=&amp;tags=&amp;price=&amp;sort=&amp;page=</c> —
/// лише опубліковані локації з фільтрами й пагінацією. Той самий ендпоінт шукає місце для додавання точки в сценарій.
/// </summary>
public sealed class SearchLocations : IFeatureEndpoint
{
    public const int PageSize = 18;

    private const float VisibleTagConfidence = 0.5f;

    /// <summary>Порядок видачі; у запиті — <c>recommended</c> (типово) або <c>name</c>.</summary>
    public enum Sort
    {
        Recommended,
        Name,
    }

    public sealed record Item(
        Guid Id,
        string Name,
        string CategoryCode,
        string CategoryName,
        string CategoryIcon,
        string DistrictCode,
        string DistrictName,
        string? Address,
        string? PhotoUrl,
        int PhotoCount,
        short PriceLevel,
        int? AvgCheckUah,
        IReadOnlyList<string> Tags,
        bool IsVenue);

    public sealed record Response(IReadOnlyList<Item> Items, int Total, int Page, int PageSize);

    /// <summary>Фільтри каталогу; кілька значень — повтором параметра (<c>?tags=a&amp;tags=b</c>) або через кому.</summary>
    public sealed record Filter(
        string? Query,
        IReadOnlyList<string> Categories,
        Interest? Interest,
        IReadOnlyList<string> Districts,
        IReadOnlyList<string> Tags,
        IReadOnlyList<short> Prices,
        Sort Sort,
        int Page);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/locations", (string? query, string[]? categories, string? interest, string[]? districts, string[]? tags,
                    string[]? price, string? sort, int? page, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(new Filter(
                    query,
                    Split(categories),
                    Enum.TryParse<Interest>(interest, ignoreCase: true, out var i) ? i : null,
                    Split(districts),
                    Split(tags),
                    Split(price).Select(p => short.TryParse(p, out var v) ? v : (short)-1).Where(v => v is >= 0 and <= 3).Distinct().ToList(),
                    Enum.TryParse<Sort>(sort, ignoreCase: true, out var s) ? s : Sort.Recommended,
                    Paging.Page(page)), ct))
            .WithName("SearchLocations")
            .WithTags("Locations")
            .WithSummary("Каталог опублікованих локацій: пошук, фільтри, пагінація")
            .Produces<Response>();

    /// <summary>Значення з повторюваних параметрів і списків через кому.</summary>
    public static IReadOnlyList<string> Split(string[]? values) => (values ?? [])
        .SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Distinct()
        .ToList();

    /// <summary>Будує запит із фільтрами й повертає сторінку.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>
        /// Сторінка результатів. Теги атмосфери — усі обрані (AND) з упевненістю ≥ 0.5; категорії, райони й ціни — будь-яке з обраних.
        /// «Рекомендовані» — спершу з власними фото й кураторські, далі за назвою (рейтингів немає — оцінювання поза скоупом).
        /// </summary>
        public async Task<IResult> HandleAsync(Filter filter, CancellationToken ct)
        {
            var q = db.Locations.AsNoTracking().Where(l => l.Status == LocationStatus.Published);
            if (!string.IsNullOrWhiteSpace(filter.Query))
            {
                var pattern = "%" + filter.Query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                q = q.Where(l => EF.Functions.ILike(l.Name, pattern, "\\") || (l.Address != null && EF.Functions.ILike(l.Address, pattern, "\\")));
            }

            if (filter.Categories.Count > 0)
            {
                q = q.Where(l => filter.Categories.Contains(l.CategoryCode));
            }

            if (filter.Interest is { } interest)
            {
                q = q.Where(l => l.Category!.Interest == interest);
            }

            if (filter.Districts.Count > 0)
            {
                q = q.Where(l => filter.Districts.Contains(l.DistrictCode));
            }

            foreach (var tag in filter.Tags)
            {
                q = q.Where(l => l.Tags.Any(t => t.TagCode == tag && t.Confidence >= VisibleTagConfidence));
            }

            if (filter.Prices.Count > 0)
            {
                q = q.Where(l => filter.Prices.Contains(l.PriceLevel));
            }

            var total = await q.CountAsync(ct);
            q = filter.Sort == Sort.Name
                ? q.OrderBy(l => l.Name).ThenBy(l => l.Id)
                : q.OrderByDescending(l => l.PhotoPaths.Count > 0)
                    .ThenByDescending(l => l.Source == LocationSource.Manual)
                    .ThenBy(l => l.Name).ThenBy(l => l.Id);
            var rows = await q.Include(l => l.Category).Include(l => l.District).Include(l => l.Tags)
                .Skip((filter.Page - 1) * PageSize).Take(PageSize)
                .AsSplitQuery()
                .ToListAsync(ct);
            var items = rows.Select(l =>
            {
                var photos = LocationLinks.PhotoUrls(l);
                return new Item(
                    l.Id, l.Name, l.CategoryCode, l.Category?.NameUk ?? l.CategoryCode, l.Category?.Icon ?? "map-pin",
                    l.DistrictCode, l.District?.NameUk ?? l.DistrictCode, l.Address,
                    photos.Count > 0 ? photos[0] : null, photos.Count, l.PriceLevel, l.AvgCheckUah,
                    l.Tags.Where(t => t.Confidence >= VisibleTagConfidence).OrderByDescending(t => t.Confidence).Select(t => t.TagCode).ToList(),
                    l.IsVenue);
            }).ToList();
            return Results.Ok(new Response(items, total, filter.Page, PageSize));
        }
    }
}
