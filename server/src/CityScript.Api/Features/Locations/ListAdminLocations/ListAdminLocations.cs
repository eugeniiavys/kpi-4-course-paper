using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.ListAdminLocations;

/// <summary>
/// Зріз «Локації за статусом» (spec §4.4d): <c>GET /api/admin/locations?status=&amp;query=&amp;page=</c> —
/// усі локації з фільтром Pending / Published / Rejected і пошуком за назвою чи адресою.
/// </summary>
public sealed class ListAdminLocations : IFeatureEndpoint
{
    public const int PageSize = 30;

    public sealed record Item(
        Guid Id,
        string Name,
        string CategoryName,
        string DistrictName,
        string? Address,
        LocationStatus Status,
        LocationSource Source,
        bool IsVenue,
        string? PhotoUrl,
        DateTime UpdatedAt);

    public sealed record Counts(int Pending, int Published, int Rejected);

    public sealed record Response(IReadOnlyList<Item> Items, int Total, int Page, int PageSize, Counts Counts);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/locations", (LocationStatus? status, string? query, int? page, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(status, query, Paging.Page(page), ct))
            .RequireAdmin()
            .WithName("ListAdminLocations")
            .WithTags("Admin")
            .WithSummary("Локації за статусом з пошуком")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Сторінка локацій і лічильники за статусами (з урахуванням пошуку).</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Спершу нещодавно змінені.</summary>
        public async Task<Response> HandleAsync(LocationStatus? status, string? query, int page, CancellationToken ct)
        {
            var q = db.Locations.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query))
            {
                var pattern = "%" + query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                q = q.Where(l => EF.Functions.ILike(l.Name, pattern, "\\") || EF.Functions.ILike(l.Address ?? "", pattern, "\\"));
            }

            var byStatus = await q.GroupBy(l => l.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            int CountOf(LocationStatus s) => byStatus.FirstOrDefault(x => x.Key == s)?.Count ?? 0;
            var counts = new Counts(CountOf(LocationStatus.Pending), CountOf(LocationStatus.Published), CountOf(LocationStatus.Rejected));

            if (status is not null)
            {
                q = q.Where(l => l.Status == status);
            }

            var total = status is null ? byStatus.Sum(x => x.Count) : CountOf(status.Value);
            var items = await q.OrderByDescending(l => l.UpdatedAt).ThenBy(l => l.Id)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .Select(l => new Item(l.Id, l.Name, l.Category!.NameUk, l.District!.NameUk, l.Address, l.Status, l.Source, l.IsVenue,
                    l.PhotoPaths.Count > 0 ? "/uploads/" + l.PhotoPaths[0] : null, l.UpdatedAt))
                .ToListAsync(ct);
            return new Response(items, total, page, PageSize, counts);
        }
    }
}
