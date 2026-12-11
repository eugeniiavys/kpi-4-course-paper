using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Events.HideEvent;

/// <summary>
/// Зріз «Приховати подію без видалення» (A-11): <c>POST /api/admin/events/{id}/hide</c> і <c>…/unhide</c>.
/// Прихована подія (<c>Hidden</c>) не потрапляє в генератор; скасовані не змінюються.
/// </summary>
public sealed class HideEvent : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/events/{id:guid}/hide", (Guid id, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, EventStatus.Published, EventStatus.Hidden, ct))
            .RequireAdmin()
            .WithName("HideEvent")
            .WithTags("Admin")
            .WithSummary("Приховати подію")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapPost("/admin/events/{id:guid}/unhide", (Guid id, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, EventStatus.Hidden, EventStatus.Published, ct))
            .RequireAdmin()
            .WithName("UnhideEvent")
            .WithTags("Admin")
            .WithSummary("Повернути приховану подію")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Перемикає статус між Published і Hidden.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204; 404 — немає події; 409 — подія не в статусі <paramref name="from"/>.</summary>
        public async Task<IResult> HandleAsync(Guid id, EventStatus from, EventStatus to, CancellationToken ct)
        {
            var status = await db.Events.Where(e => e.Id == id).Select(e => (EventStatus?)e.Status).FirstOrDefaultAsync(ct);
            if (status is null)
            {
                return Results.NotFound();
            }

            if (status == to)
            {
                return Results.NoContent();
            }

            if (status != from)
            {
                return Results.Conflict();
            }

            await db.Events.Where(e => e.Id == id).ExecuteUpdateAsync(u => u
                .SetProperty(e => e.Status, to)
                .SetProperty(e => e.UpdatedAt, DateTime.UtcNow), ct);
            return Results.NoContent();
        }
    }
}
