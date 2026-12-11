using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.SaveScenario;

/// <summary>
/// Зріз «Збереження сценарію» (U-08, G-15): <c>POST /api/scenarios/{id}/save</c> — прив'язує згенерований
/// тимчасовий сценарій до користувача. Гість після реєстрації/входу викликає його з <c>pendingSaveScenarioId</c>.
/// </summary>
public sealed class SaveScenario : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/scenarios/{id:guid}/save", (Guid id, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, ct))
            .RequireAuthorization()
            .WithName("SaveScenario")
            .WithTags("Scenarios")
            .WithSummary("Зберегти згенерований сценарій собі")
            .Produces<ScenarioDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Ставить власника й <c>is_saved</c>.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>
        /// Збережений сценарій. Повторне збереження свого — без змін; чужий, прихований або тимчасовий,
        /// старший за 24 год, — 404.
        /// </summary>
        public async Task<IResult> HandleAsync(Guid id, Guid userId, CancellationToken ct)
        {
            var s = await db.Scenarios.FirstOrDefaultAsync(x => x.Id == id && !x.IsHiddenByAdmin, ct);
            if (s is null || (s.OwnerId is { } owner && owner != userId)
                          || (s.OwnerId is null && s.CreatedAt < DateTime.UtcNow - GuestScenarioCleanup.MaxAge))
            {
                return Results.NotFound();
            }

            if (s.OwnerId is null)
            {
                (s.OwnerId, s.IsSaved) = (userId, true);
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(await ScenarioReader.LoadDtoAsync(db, id, userId, ct));
        }
    }
}
