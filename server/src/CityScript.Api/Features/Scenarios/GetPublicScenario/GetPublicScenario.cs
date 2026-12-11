using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.GetPublicScenario;

/// <summary>
/// Зріз «Публічний сценарій» (C-09, U-14): <c>GET /api/p/{slug}</c> — без автентифікації; кожен перегляд
/// не власником збільшує лічильник переглядів (для популярності, G-16).
/// </summary>
public sealed class GetPublicScenario : IFeatureEndpoint
{
    public sealed record Response(ScenarioDto Scenario, string AuthorName, DateTime PublishedAt, int ViewsCount, int CopiesCount);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/p/{slug}", (string slug, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(slug, user.UserId(), ct))
            .WithName("GetPublicScenario")
            .WithTags("Scenarios")
            .WithSummary("Опублікований сценарій за посиланням")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Читає сценарій за slug.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Сценарій з автором або 404 (знятий з публікації чи прихований).</summary>
        public async Task<IResult> HandleAsync(string slug, Guid? userId, CancellationToken ct)
        {
            var s = await db.Scenarios.AsNoTracking().FirstOrDefaultAsync(x => x.PublicSlug == slug && !x.IsHiddenByAdmin, ct);
            if (s is null)
            {
                return Results.NotFound();
            }

            var views = s.ViewsCount;
            if (s.OwnerId != userId)
            {
                await db.Scenarios.Where(x => x.Id == s.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.ViewsCount, x => x.ViewsCount + 1), ct);
                views++;
            }

            var author = await db.Users.Where(u => u.Id == s.OwnerId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
            return Results.Ok(new Response(await ScenarioReader.LoadDtoAsync(db, s.Id, userId, ct, withRating: false), author ?? "",
                DateTime.SpecifyKind(s.PublishedAt!.Value, DateTimeKind.Utc), views, s.CopiesCount));
        }
    }
}
