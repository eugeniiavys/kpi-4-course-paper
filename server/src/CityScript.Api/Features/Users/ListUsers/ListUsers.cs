using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Users.ListUsers;

/// <summary>
/// Зріз «Список користувачів» (A-02, A-03): <c>GET /api/admin/users?query=&amp;role=&amp;page=</c> — лише перегляд,
/// пошук за ім'ям або email, фільтр за роллю. Блокування й видалення не передбачено.
/// </summary>
public sealed class ListUsers : IFeatureEndpoint
{
    public const int PageSize = 30;

    public sealed record Item(Guid Id, string Email, string DisplayName, UserRole Role, DateTime CreatedAt, int SavedCount, int PublishedCount);

    public sealed record Response(IReadOnlyList<Item> Items, int Total, int Page, int PageSize);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/users", (string? query, UserRole? role, int? page, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(query, role, Paging.Page(page), ct))
            .RequireAdmin()
            .WithName("ListUsers")
            .WithTags("Admin")
            .WithSummary("Зареєстровані користувачі")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Сторінка користувачів, спершу нові.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Користувачі з кількістю збережених і опублікованих сценаріїв.</summary>
        public async Task<Response> HandleAsync(string? query, UserRole? role, int page, CancellationToken ct)
        {
            var q = db.Users.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query))
            {
                var pattern = "%" + query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                q = q.Where(u => EF.Functions.ILike(u.Email, pattern, "\\") || EF.Functions.ILike(u.DisplayName, pattern, "\\"));
            }

            if (role is not null)
            {
                q = q.Where(u => u.Role == role);
            }

            var total = await q.CountAsync(ct);
            var items = await q.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .Select(u => new Item(u.Id, u.Email, u.DisplayName, u.Role, u.CreatedAt,
                    db.Scenarios.Count(s => s.OwnerId == u.Id && s.IsSaved),
                    db.Scenarios.Count(s => s.OwnerId == u.Id && s.PublicSlug != null)))
                .ToListAsync(ct);
            return new Response(items, total, page, PageSize);
        }
    }
}
