using System.Security.Claims;
using System.Text.Json;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Geo;
using CityScript.Api.Common.RateLimiting;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Routing;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.GetPointAlternatives;

/// <summary>
/// Зріз «Альтернативи точки» (G-14, spec §4.2): <c>GET /api/scenarios/{id}/points/{position}/alternatives</c> —
/// до 5 місць за тими ж параметрами анкети, до яких ≤ 20 хв від попередньої точки й до наступної.
/// </summary>
public sealed class GetPointAlternatives : IFeatureEndpoint
{
    public const int MaxAlternatives = 5;

    private const int PoolSize = 25;

    // 20 хв пішки ≈ 1.7 км по вулицях; по прямій беремо з запасом.
    private const double SearchRadiusMeters = 1800;

    public sealed record Alternative(PlaceDto Place, int WalkMinutesFromPrev, int? WalkMinutesToNext, int EstCostUah, double Score);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/scenarios/{id:guid}/points/{position:int}/alternatives",
                (Guid id, int position, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                    handler.HandleAsync(id, position, user, ct))
            .RequireRateLimiting(RateLimitingSetup.ReplacePolicy)
            .WithName("GetPointAlternatives")
            .WithTags("Scenarios")
            .WithSummary("Альтернативи точки сценарію")
            .Produces<List<Alternative>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    /// <summary>Кандидати поруч → OSRM table від попередньої й до наступної точки → найкращі 5.</summary>
    public sealed class Handler(AppDbContext db, CandidateLoader loader, IRoutingClient routing, ILogger<Handler> logger)
    {
        /// <summary>Альтернативи або 404, якщо немає сценарію чи точки.</summary>
        public async Task<IResult> HandleAsync(Guid id, int position, ClaimsPrincipal user, CancellationToken ct)
        {
            var scenario = await ScenarioReader.FindAsync(db, id, ct);
            var points = scenario?.Points.OrderBy(p => p.Position).ToList();
            var current = points?.FirstOrDefault(p => p.Position == position);
            if (scenario is null || !ScenarioAccess.CanChangePoints(scenario, user) || current is null)
            {
                return Results.NotFound();
            }

            var p = JsonSerializer.Deserialize<ScenarioParams>(scenario.Params, ScenarioJson.Options)!;
            var index = points!.IndexOf(current);
            var prev = index == 0 ? new GeoPoint(scenario.StartPoint.Y, scenario.StartPoint.X) : TimelineCalculator.PointOf(points[index - 1]);
            GeoPoint? next = index + 1 < points.Count ? TimelineCalculator.PointOf(points[index + 1]) : null;
            var arrive = DateTime.SpecifyKind(current.ArriveAt, DateTimeKind.Utc);

            var exclude = points.Select(x => x.LocationId ?? x.EventId!.Value).ToHashSet();
            var all = await loader.LoadAsync(p, new CandidateQuery(prev, SearchRadiusMeters, arrive, arrive.AddMinutes(current.StayMinutes),
                IncludeEvents: false, exclude), ct);

            var budgetLeft = p.BudgetPerPerson - (scenario.TotalCostUah - current.EstCostUah);
            var others = points.Where(x => x != current).ToList();
            // Ті самі правила для закладів харчування, що й у генераторі: не першою, не поспіль, ліміт на 2 год.
            bool IsFood(ScenarioPoint x) => x.Location is { } l && Scoring.IsFoodPlace(l.CategoryCode, l.Category!.Interest, p.BarsAreFood);
            var foodBlocked = index == 0
                              || IsFood(points[index - 1])
                              || (index + 1 < points.Count && IsFood(points[index + 1]))
                              || others.Count(IsFood) >= p.MaxFoodStops;
            var greenBlocked = p.MaxGreenStops is { } maxGreen
                               && others.Count(x => x.Location is { } l && Scoring.IsGreenSpace(l.CategoryCode)) >= maxGreen;
            var pool = all
                .Where(c => !foodBlocked || !Scoring.IsFoodPlace(c.CategoryCode, c.Interest, p.BarsAreFood))
                .Where(c => budgetLeft is null || c.CostUah <= budgetLeft)
                .Where(c => others.Count(x => (x.Location?.CategoryCode ?? x.Event?.Venue?.CategoryCode) == c.CategoryCode) < 2)
                .Where(c => !greenBlocked || !Scoring.IsGreenSpace(c.CategoryCode))
                // Як у генераторі: візит закінчується щонайменше за 20 хв до закриття.
                .Where(c => StayLimits.FitsOpeningHours(c.Hours, arrive, c.VisitMinutes))
                .Where(c => c.IsEvent || Seasonality.IsSuitable(c.CategoryCode, arrive))
                .OrderByDescending(c => c.Score - 0.05 * prev.DistanceMeters(c.Point) / 1000)
                .Take(PoolSize)
                .ToList();
            if (pool.Count == 0)
            {
                return Results.Ok(new List<Alternative>());
            }

            var anchors = next is { } n ? new List<GeoPoint> { prev, n } : [prev];
            var matrix = await TableAsync([.. anchors, .. pool.Select(c => c.Point)], ct);
            var offset = anchors.Count;
            var ranked = pool
                .Select((c, i) => (Candidate: c,
                    FromPrev: matrix.Seconds[0, offset + i] / 60,
                    ToNext: next is null ? (double?)null : matrix.Seconds[offset + i, 1] / 60))
                .Where(x => x.FromPrev <= 20 && (x.ToNext is null || x.ToNext <= 20))
                .OrderByDescending(x => x.Candidate.Score - 0.02 * (x.FromPrev + (x.ToNext ?? 0)))
                .Take(MaxAlternatives)
                .ToList();

            var ids = ranked.Select(x => x.Candidate.LocationId!.Value).ToList();
            var locations = await db.Locations.AsNoTracking().Include(l => l.Category).Include(l => l.Tags)
                .Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
            return Results.Ok(ranked.Select(x => new Alternative(
                ScenarioReader.ToPlace(locations[x.Candidate.LocationId!.Value]),
                (int)Math.Round(x.FromPrev),
                x.ToNext is { } toNext ? (int)Math.Round(toNext) : null,
                x.Candidate.CostUah,
                Math.Round(x.Candidate.Score, 3))).ToList());
        }

        private async Task<RouteMatrix> TableAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
        {
            try
            {
                return await routing.TableAsync(points, ct);
            }
            catch (RoutingException ex)
            {
                logger.LogWarning("OSRM table недоступний, альтернативи по прямій: {reason}", ex.Message);
                return StraightLineRouting.Table(points);
            }
        }
    }
}
