using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.ListAdminScenarios;

/// <summary>
/// Зріз «Опубліковані сценарії для модерації» (A-07): <c>GET /api/admin/scenarios?query=&amp;hidden=&amp;page=</c> —
/// усі опубліковані сценарії, зокрема приховані адміністратором.
/// </summary>
public sealed class ListAdminScenarios : IFeatureEndpoint
{
    public const int PageSize = 30;

    public sealed record Item(
        Guid Id,
        string Title,
        string? OwnerEmail,
        string PublicSlug,
        DateTime? PublishedAt,
        bool IsInCatalog,
        int ViewsCount,
        bool IsHiddenByAdmin,
        string? HiddenReason);

    public sealed record Response(IReadOnlyList<Item> Items, int Total, int Page, int PageSize);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/scenarios", (string? query, bool? hidden, int? page, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(query, hidden, Paging.Page(page), ct))
            .RequireAdmin()
            .WithName("ListAdminScenarios")
            .WithTags("Admin")
            .WithSummary("Опубліковані сценарії (зокрема приховані)")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Сторінка сценаріїв, спершу нові.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Пошук за назвою або email автора.</summary>
        public async Task<Response> HandleAsync(string? query, bool? hidden, int page, CancellationToken ct)
        {
            var q = from s in db.Scenarios.AsNoTracking()
                    where s.PublicSlug != null
                    join u in db.Users on s.OwnerId equals u.Id into owners
                    from u in owners.DefaultIfEmpty()
                    select new { s, Email = u == null ? null : u.Email };
            if (!string.IsNullOrWhiteSpace(query))
            {
                var pattern = "%" + query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                q = q.Where(x => EF.Functions.ILike(x.s.Title, pattern, "\\") || EF.Functions.ILike(x.Email ?? "", pattern, "\\"));
            }

            if (hidden is not null)
            {
                q = q.Where(x => x.s.IsHiddenByAdmin == hidden);
            }

            var total = await q.CountAsync(ct);
            var items = await q.OrderByDescending(x => x.s.PublishedAt).ThenBy(x => x.s.Id)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .Select(x => new Item(x.s.Id, x.s.Title, x.Email, x.s.PublicSlug!, x.s.PublishedAt, x.s.IsInCatalog, x.s.ViewsCount,
                    x.s.IsHiddenByAdmin, x.s.HiddenReason))
                .ToListAsync(ct);
            return new Response(items, total, page, PageSize);
        }
    }
}
