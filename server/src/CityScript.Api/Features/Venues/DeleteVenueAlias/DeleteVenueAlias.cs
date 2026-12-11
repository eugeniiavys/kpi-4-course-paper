using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Venues.DeleteVenueAlias;

/// <summary>Зріз «Видалити альтернативну назву» (A-26): <c>DELETE /api/admin/venues/{id}/aliases/{aliasId}</c>.</summary>
public sealed class DeleteVenueAlias : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/admin/venues/{id:guid}/aliases/{aliasId:guid}", (Guid id, Guid aliasId, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, aliasId, ct))
            .RequireAdmin()
            .WithName("DeleteVenueAlias")
            .WithTags("Admin")
            .WithSummary("Видалити альтернативну назву майданчика")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Видаляє аліас.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid aliasId, CancellationToken ct)
        {
            var deleted = await db.VenueAliases.Where(a => a.Id == aliasId && a.LocationId == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
