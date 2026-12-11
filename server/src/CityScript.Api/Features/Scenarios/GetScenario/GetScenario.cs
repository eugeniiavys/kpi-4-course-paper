using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.GetScenario;

/// <summary>Зріз «Перегляд сценарію» (G-09…G-12): <c>GET /api/scenarios/{id}</c>.</summary>
/// <remarks>Доступ — <see cref="ScenarioAccess.CanView"/>: чужий збережений сценарій відповідає 404, як і неіснуючий.</remarks>
public sealed class GetScenario : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/scenarios/{id:guid}", (Guid id, ClaimsPrincipal user, Handler handler, CancellationToken ct) => handler.HandleAsync(id, user, ct))
            .WithName("GetScenario")
            .WithTags("Scenarios")
            .WithSummary("Сценарій: часова лінія, підсумки й маршрут")
            .Produces<ScenarioDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Читає сценарій.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>DTO сценарію або 404 (неіснуючий, чужий збережений або прихований адміністратором).</summary>
        public async Task<IResult> HandleAsync(Guid id, ClaimsPrincipal user, CancellationToken ct)
        {
            var scenario = await db.Scenarios.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
            if (scenario is null || !ScenarioAccess.CanView(scenario, user))
            {
                return Results.NotFound();
            }

            return Results.Ok(await ScenarioReader.LoadDtoAsync(db, id, user.UserId(), ct));
        }
    }
}
