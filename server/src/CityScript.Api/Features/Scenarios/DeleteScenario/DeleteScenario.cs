using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.DeleteScenario;

/// <summary>
/// Зріз «Видалення сценарію» (U-11): <c>DELETE /api/scenarios/{id}</c>. Підтвердження у вікні — на клієнті (NFR-08);
/// копії інших людей лишаються (<c>copied_from_id</c> → NULL).
/// </summary>
public sealed class DeleteScenario : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/scenarios/{id:guid}", (Guid id, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, ct))
            .RequireAuthorization()
            .WithName("DeleteScenario")
            .WithTags("Scenarios")
            .WithSummary("Видалити власний сценарій")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Видаляє сценарій разом з точками й маршрутом (CASCADE).</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 або 404, якщо сценарій не належить користувачу.</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid userId, CancellationToken ct)
        {
            var deleted = await db.Scenarios.Where(s => s.Id == id && s.OwnerId == userId).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
