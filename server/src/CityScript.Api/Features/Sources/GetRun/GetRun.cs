using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Sources.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Sources.GetRun;

/// <summary>Зріз «Стан запуску» (spec §4.10): <c>GET /api/admin/runs/{runId}</c> — клієнт опитує раз на 3 с.</summary>
public sealed class GetRun : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/runs/{id:guid}", (Guid id, Handler handler, CancellationToken ct) => handler.HandleAsync(id, ct))
            .RequireAdmin()
            .WithName("GetRun")
            .WithTags("Admin")
            .WithSummary("Стан і прогрес запуску джерела")
            .Produces<SourceRunDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Читає запуск.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Запуск або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, CancellationToken ct)
        {
            var run = await SourceRunDto.Project(db.SourceRuns.AsNoTracking().Where(r => r.Id == id)).FirstOrDefaultAsync(ct);
            return run is null ? Results.NotFound() : Results.Ok(run);
        }
    }
}
