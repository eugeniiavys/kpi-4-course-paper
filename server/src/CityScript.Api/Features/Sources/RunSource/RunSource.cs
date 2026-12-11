using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.RateLimiting;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Sources.RunSource;

/// <summary>
/// Зріз «Ручний запуск джерела» (A-17, spec §4.10): <c>POST /api/admin/sources/{id}/run</c> не виконує роботу
/// в запиті — створює <c>source_runs</c> (<c>Queued</c>), ставить id у <c>Channel</c> і повертає
/// <c>202 Accepted</c> + <c>{runId}</c>. Якщо запуск уже йде — <c>409 Conflict</c>.
/// </summary>
public sealed class RunSource : IFeatureEndpoint
{
    public sealed record Response(Guid RunId);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/sources/{id:guid}/run", (Guid id, Handler handler, CancellationToken ct) => handler.HandleAsync(id, ct))
            .RequireAdmin()
            .RequireRateLimiting(RateLimitingSetup.SourceRunPolicy)
            .WithName("RunSource")
            .WithTags("Admin")
            .WithSummary("Поставити джерело в чергу на збір")
            .Produces<Response>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>Створює запуск і ставить його в чергу воркера.</summary>
    public sealed class Handler(AppDbContext db, SourceRunQueue queue)
    {
        /// <summary>202 з id запуску, 404 — немає джерела, 409 — уже виконується.</summary>
        public async Task<IResult> HandleAsync(Guid id, CancellationToken ct)
        {
            if (!await db.Sources.AnyAsync(s => s.Id == id, ct))
            {
                return Results.NotFound();
            }

            var run = await queue.CreateAndEnqueueAsync(db, id, RunTrigger.Admin, ct);
            return run is null
                ? Results.Problem(type: "conflict", title: "Джерело вже збирається — дочекайтеся завершення",
                    statusCode: StatusCodes.Status409Conflict)
                : Results.Accepted($"/api/admin/runs/{run.Id}", new Response(run.Id));
        }
    }
}
