using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.ListMyScenarios;

/// <summary>
/// Зріз «Мої сценарії» (U-09, U-10): <c>GET /api/scenarios/mine?search=&amp;published=&amp;sort=</c> —
/// пошук за назвою, фільтр за станом публікації, сортування за датою створення.
/// </summary>
public sealed class ListMyScenarios : IFeatureEndpoint
{
    /// <summary>Порядок списку; у запиті — <c>newest</c> або <c>oldest</c> (регістр не важливий).</summary>
    public enum Sort
    {
        Newest,
        Oldest,
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/scenarios/mine", (string? search, bool? published, string? sort, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(user.UserId()!.Value, search, published,
                    Enum.TryParse<Sort>(sort, ignoreCase: true, out var s) ? s : Sort.Newest, ct))
            .RequireAuthorization()
            .WithName("ListMyScenarios")
            .WithTags("Scenarios")
            .WithSummary("Список власних збережених сценаріїв")
            .Produces<List<ScenarioCardDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    /// <summary>Читає сценарії користувача.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Картки сценаріїв.</summary>
        public async Task<IResult> HandleAsync(Guid userId, string? search, bool? published, Sort sort, CancellationToken ct)
        {
            var query = db.Scenarios.AsNoTracking().Where(s => s.OwnerId == userId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = "%" + EscapeLike(search.Trim()) + "%";
                query = query.Where(s => EF.Functions.ILike(s.Title, pattern, "\\"));
            }

            if (published is { } p)
            {
                query = p ? query.Where(s => s.PublicSlug != null) : query.Where(s => s.PublicSlug == null);
            }

            query = sort == Sort.Oldest ? query.OrderBy(s => s.CreatedAt) : query.OrderByDescending(s => s.CreatedAt);
            var scenarios = await ScenarioCards.WithPlaces(query).ToListAsync(ct);
            return Results.Ok(scenarios.Select(ScenarioCards.ToCard).ToList());
        }

        private static string EscapeLike(string value) =>
            value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    }
}
