using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Events.ListAdminEvents;

/// <summary>
/// Зріз «Події для модерації» (A-11): <c>GET /api/admin/events?query=&amp;status=&amp;page=</c> — події будь-якого статусу,
/// спершу найближчі; минулі не показуються.
/// </summary>
public sealed class ListAdminEvents : IFeatureEndpoint
{
    public const int PageSize = 30;

    public sealed record Item(Guid Id, string Title, DateTime StartsAt, string? VenueName, EventStatus Status, string? SourceUrl);

    public sealed record Response(IReadOnlyList<Item> Items, int Total, int Page, int PageSize);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/events", (string? query, EventStatus? status, int? page, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(query, status, Paging.Page(page), ct))
            .RequireAdmin()
            .WithName("ListAdminEvents")
            .WithTags("Admin")
            .WithSummary("Майбутні події будь-якого статусу")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Сторінка подій.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Пошук за назвою події або майданчика.</summary>
        public async Task<Response> HandleAsync(string? query, EventStatus? status, int page, CancellationToken ct)
        {
            var from = DateTime.UtcNow.AddHours(-12);
            var q = db.Events.AsNoTracking().Where(e => (e.EndsAt ?? e.StartsAt) >= from && e.DuplicateOfId == null);
            if (!string.IsNullOrWhiteSpace(query))
            {
                var pattern = "%" + query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                q = q.Where(e => EF.Functions.ILike(e.Title, pattern, "\\")
                                 || EF.Functions.ILike(e.Venue != null ? e.Venue.Name : e.VenueName ?? "", pattern, "\\"));
            }

            if (status is not null)
            {
                q = q.Where(e => e.Status == status);
            }

            var total = await q.CountAsync(ct);
            var items = await q.OrderBy(e => e.StartsAt).ThenBy(e => e.Id)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .Select(e => new Item(e.Id, e.Title, e.StartsAt, e.Venue != null ? e.Venue.Name : e.VenueName, e.Status, e.SourceUrl))
                .ToListAsync(ct);
            return new Response(items, total, page, PageSize);
        }
    }
}
