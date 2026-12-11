using System.Text.Json;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Metrics.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Metrics.GetMetrics;

/// <summary>
/// Зріз «Показники якості» (UI-16, A-27): <c>GET /api/admin/metrics</c> — останній збережений зріз дев'яти показників
/// у трьох блоках і розбір низьких оцінок LLM-судді. Нічого не обчислює — лише читає <c>metric_snapshots</c>.
/// </summary>
public sealed class GetMetrics : IFeatureEndpoint
{
    public const int LowScoreMax = 3;

    public const int MaxLowJudgements = 20;

    public sealed record MetricDto(
        string Code,
        string Name,
        string Description,
        string Unit,
        double? Value,
        double Target,
        TargetDirection Direction,
        bool? MeetsTarget,
        int SampleSize);

    public sealed record BlockDto(MetricBlock Block, string Title, IReadOnlyList<MetricDto> Metrics);

    public sealed record CriterionDto(string Code, bool Ok, string Comment);

    public sealed record JudgementDto(Guid ScenarioId, string ScenarioTitle, int Score, string? Summary,
        IReadOnlyList<CriterionDto> Criteria, string Model, DateTime CreatedAt);

    public sealed record Response(DateTime? ComputedAt, int WindowDays, IReadOnlyList<BlockDto> Blocks,
        int JudgedCount, IReadOnlyList<JudgementDto> LowJudgements);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/metrics", (Handler handler, CancellationToken ct) => handler.HandleAsync(DateTime.UtcNow, ct))
            .RequireAdmin()
            .WithName("GetMetrics")
            .WithTags("Admin")
            .WithSummary("Показники якості: останній зріз")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Читає останній зріз і оцінки судді.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Показники за блоками; поки фонова задача не порахувала жодного зрізу — значення порожні.</summary>
        public async Task<Response> HandleAsync(DateTime now, CancellationToken ct)
        {
            var computedAt = await db.MetricSnapshots.MaxAsync(m => (DateTime?)m.ComputedAt, ct);
            var latest = computedAt is null
                ? []
                : await db.MetricSnapshots.AsNoTracking().Where(m => m.ComputedAt == computedAt).ToListAsync(ct);
            var byCode = latest.ToDictionary(m => m.MetricCode);

            var blocks = MetricCatalog.All.GroupBy(m => m.Block).Select(g => new BlockDto(g.Key, MetricCatalog.BlockTitle(g.Key),
                g.Select(m =>
                {
                    var s = byCode.GetValueOrDefault(m.Code);
                    return new MetricDto(m.Code, m.NameUk, m.Description, m.Unit, s?.Value, m.Target, m.Direction,
                        m.Meets(s?.Value), s?.SampleSize ?? 0);
                }).ToList())).ToList();

            // Остання оцінка кожного сценарію за вікно — та сама вибірка, що й у показнику релевантності.
            var since = now - MetricCatalog.Window;
            var judgements = await db.ScenarioJudgements.AsNoTracking()
                .Where(j => j.CreatedAt >= since)
                .GroupBy(j => j.ScenarioId)
                .Select(g => g.OrderByDescending(j => j.CreatedAt).First())
                .ToListAsync(ct);
            var low = judgements.Where(j => j.Score <= LowScoreMax)
                .OrderBy(j => j.Score).ThenByDescending(j => j.CreatedAt).Take(MaxLowJudgements).ToList();
            var lowIds = low.Select(j => j.ScenarioId).ToList();
            var titles = await db.Scenarios.AsNoTracking().Where(s => lowIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Title, ct);

            var lowDtos = low.Select(j => new JudgementDto(j.ScenarioId, titles.GetValueOrDefault(j.ScenarioId, "—"), j.Score,
                j.Summary, ParseCriteria(j.Reasons), j.Model, j.CreatedAt)).ToList();
            return new Response(computedAt, (int)MetricCatalog.Window.TotalDays, blocks, judgements.Count, lowDtos);
        }

        /// <summary>Критерії з <c>reasons</c>: <c>{"company": {"ok": true, "comment": "…"}, …}</c>.</summary>
        public static IReadOnlyList<CriterionDto> ParseCriteria(string reasons)
        {
            try
            {
                using var doc = JsonDocument.Parse(reasons);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return [];
                }

                return doc.RootElement.EnumerateObject()
                    .Where(p => p.Value.ValueKind == JsonValueKind.Object)
                    .Select(p => new CriterionDto(p.Name,
                        p.Value.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True,
                        p.Value.TryGetProperty("comment", out var c) ? c.GetString() ?? "" : ""))
                    .ToList();
            }
            catch (JsonException)
            {
                return [];
            }
        }
    }
}
