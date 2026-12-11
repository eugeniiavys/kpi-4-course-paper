using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.UnpublishScenario;

/// <summary>
/// Зріз «Зняти з публікації» (U-12): <c>POST /api/scenarios/{id}/unpublish</c> — старе посилання перестає працювати,
/// сценарій зникає з каталогу.
/// </summary>
public sealed class UnpublishScenario : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/scenarios/{id:guid}/unpublish", (Guid id, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, ct))
            .RequireAuthorization()
            .WithName("UnpublishScenario")
            .WithTags("Scenarios")
            .WithSummary("Зняти сценарій з публікації")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Очищає slug і прапорець каталогу.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 або 404 для чужого сценарію.</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid userId, CancellationToken ct)
        {
            var updated = await db.Scenarios.Where(s => s.Id == id && s.OwnerId == userId)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.PublicSlug, (string?)null)
                    .SetProperty(s => s.PublishedAt, (DateTime?)null)
                    .SetProperty(s => s.IsInCatalog, false)
                    .SetProperty(s => s.UpdatedAt, DateTime.UtcNow), ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
