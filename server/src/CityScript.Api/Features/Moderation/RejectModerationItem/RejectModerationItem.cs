using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Moderation.RejectModerationItem;

/// <summary>Зріз «Відхилити подію» (A-24): <c>POST /api/admin/moderation/{id}/reject</c> — подія не створюється.</summary>
public sealed class RejectModerationItem : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/moderation/{id:guid}/reject", (Guid id, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, ct))
            .RequireAdmin()
            .WithName("RejectModerationItem")
            .WithTags("Admin")
            .WithSummary("Відхилити подію з черги")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>Позначає елемент відхиленим.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204; 404 — немає елемента; 409 — уже розглянуто.</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid adminId, CancellationToken ct)
        {
            // Умовний UPDATE замість читання й запису: паралельний approve не буде перезаписано на Rejected.
            var now = DateTime.UtcNow;
            var updated = await db.ModerationItems
                .Where(m => m.Id == id && m.Status == ModerationStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(m => m.Status, ModerationStatus.Rejected)
                    .SetProperty(m => m.ResolvedById, adminId)
                    .SetProperty(m => m.ResolvedAt, now)
                    .SetProperty(m => m.UpdatedAt, now), ct);
            if (updated == 0)
            {
                return await db.ModerationItems.AnyAsync(m => m.Id == id, ct)
                    ? Results.Problem(type: "conflict", title: "Цей елемент уже розглянуто", statusCode: StatusCodes.Status409Conflict)
                    : Results.NotFound();
            }

            return Results.NoContent();
        }
    }
}
