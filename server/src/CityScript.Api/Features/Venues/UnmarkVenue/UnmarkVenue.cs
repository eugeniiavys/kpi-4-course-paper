using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Venues.UnmarkVenue;

/// <summary>
/// Зріз «Прибрати з довідника» (A-26): <c>DELETE /api/admin/venues/{id}</c> — локація лишається, але більше
/// не використовується для зіставлення подій; альтернативні назви зберігаються.
/// </summary>
public sealed class UnmarkVenue : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/admin/venues/{id:guid}", (Guid id, Handler handler, CancellationToken ct) => handler.HandleAsync(id, ct))
            .RequireAdmin()
            .WithName("UnmarkVenue")
            .WithTags("Admin")
            .WithSummary("Прибрати локацію з довідника майданчиків")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Ставить <c>is_venue = false</c>.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, CancellationToken ct)
        {
            var updated = await db.Locations.Where(l => l.Id == id && l.IsVenue)
                .ExecuteUpdateAsync(l => l.SetProperty(x => x.IsVenue, false).SetProperty(x => x.UpdatedAt, DateTime.UtcNow), ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
