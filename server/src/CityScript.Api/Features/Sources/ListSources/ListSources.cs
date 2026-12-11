using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Features.Sources.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Sources.ListSources;

/// <summary>Зріз «Джерела» (A-14): <c>GET /api/admin/sources</c> — джерела з останнім запуском і часом наступного.</summary>
public sealed class ListSources : IFeatureEndpoint
{
    public sealed record Item(
        Guid Id,
        SourceKind Kind,
        string Name,
        bool IsEnabled,
        int IntervalMinutes,
        DateTime? NextRunAt,
        bool IsRunning,
        SourceRunDto? LastRun,
        int PendingModeration);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/sources", (Handler handler, CancellationToken ct) => handler.HandleAsync(ct))
            .RequireAdmin()
            .WithName("ListSources")
            .WithTags("Admin")
            .WithSummary("Джерела даних і їхні останні запуски")
            .Produces<List<Item>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Читає джерела.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Усі джерела в порядку створення.</summary>
        public async Task<List<Item>> HandleAsync(CancellationToken ct)
        {
            var sources = await db.Sources.AsNoTracking().OrderBy(s => s.CreatedAt).ThenBy(s => s.Name).ToListAsync(ct);
            var lastRuns = await SourceRunDto.Project(db.SourceRuns.AsNoTracking()
                    .Where(r => db.SourceRuns.Where(x => x.SourceId == r.SourceId).Max(x => x.CreatedAt) == r.CreatedAt))
                .ToListAsync(ct);
            var pending = await db.ModerationItems.Where(m => m.Status == ModerationStatus.Pending)
                .GroupBy(m => m.SourceId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

            return sources.Select(s =>
            {
                var last = lastRuns.FirstOrDefault(r => r.SourceId == s.Id);
                return new Item(s.Id, s.Kind, s.Name, s.IsEnabled, s.IntervalMinutes,
                    s.NextRunAt is { } next ? DateTime.SpecifyKind(next, DateTimeKind.Utc) : null,
                    last?.Status is SourceRunStatus.Queued or SourceRunStatus.Running, last, pending.GetValueOrDefault(s.Id));
            }).ToList();
        }
    }
}
