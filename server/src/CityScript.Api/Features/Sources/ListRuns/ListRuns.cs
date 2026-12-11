using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Sources.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Sources.ListRuns;

/// <summary>Зріз «Журнал запусків» (A-18): <c>GET /api/admin/runs?sourceId=</c> — останні 50 запусків.</summary>
public sealed class ListRuns : IFeatureEndpoint
{
    public const int Limit = 50;

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/runs", (Guid? sourceId, Handler handler, CancellationToken ct) => handler.HandleAsync(sourceId, ct))
            .RequireAdmin()
            .WithName("ListRuns")
            .WithTags("Admin")
            .WithSummary("Журнал запусків джерел")
            .Produces<List<SourceRunDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Читає журнал.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Найновіші запуски (усіх джерел або одного).</summary>
        public Task<List<SourceRunDto>> HandleAsync(Guid? sourceId, CancellationToken ct) =>
            SourceRunDto.Project(db.SourceRuns.AsNoTracking()
                    .Where(r => sourceId == null || r.SourceId == sourceId)
                    .OrderByDescending(r => r.CreatedAt)
                    .Take(Limit))
                .ToListAsync(ct);
    }
}
