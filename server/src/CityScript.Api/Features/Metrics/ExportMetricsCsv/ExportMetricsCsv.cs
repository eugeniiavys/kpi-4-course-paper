using System.Globalization;
using System.Text;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Time;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Metrics.ExportMetricsCsv;

/// <summary>
/// Зріз «Експорт показників у CSV» (A-28): <c>GET /api/admin/metrics.csv?from=2026-12-01&amp;to=2026-12-10</c> —
/// усі збережені зрізи за період (дати за київським часом, обидві включно) у форматі <c>metric,value,target,computed_at</c>.
/// </summary>
public sealed class ExportMetricsCsv : IFeatureEndpoint
{
    public const int MaxDays = 366;

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/metrics.csv", (DateOnly? from, DateOnly? to, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(from, to, DateTime.UtcNow, ct))
            .RequireAdmin()
            .WithName("ExportMetricsCsv")
            .WithTags("Admin")
            .WithSummary("Показники якості за період у CSV")
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Формує CSV зі зрізів за період.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Без дат — останні 30 днів; <paramref name="from"/> пізніше за <paramref name="to"/> — помилка валідації.</summary>
        public async Task<IResult> HandleAsync(DateOnly? from, DateOnly? to, DateTime utcNow, CancellationToken ct)
        {
            var today = DateOnly.FromDateTime(KyivTime.ToLocal(utcNow));
            var last = to ?? today;
            var first = from ?? last.AddDays(-29);
            if (first > last)
            {
                return ApiProblems.Validation([new FieldError("from", "invalid_range", "Початок періоду має бути не пізніше за кінець")]);
            }

            if (last.DayNumber - first.DayNumber >= MaxDays)
            {
                return ApiProblems.Validation([new FieldError("from", "out_of_range", "Період — не довше за рік")]);
            }

            var start = KyivTime.ToUtc(first.ToDateTime(TimeOnly.MinValue));
            var end = KyivTime.ToUtc(last.AddDays(1).ToDateTime(TimeOnly.MinValue));
            var rows = await db.MetricSnapshots.AsNoTracking()
                .Where(m => m.ComputedAt >= start && m.ComputedAt < end)
                .OrderBy(m => m.ComputedAt).ThenBy(m => m.MetricCode)
                .Select(m => new { m.MetricCode, m.Value, m.Target, m.ComputedAt })
                .ToListAsync(ct);

            var csv = new StringBuilder("metric,value,target,computed_at\n");
            foreach (var r in rows)
            {
                csv.Append(r.MetricCode).Append(',')
                    .Append(r.Value?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',')
                    .Append(r.Target.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(DateTime.SpecifyKind(r.ComputedAt, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            var name = FormattableString.Invariant($"metrics_{first:yyyy-MM-dd}_{last:yyyy-MM-dd}.csv");
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv; charset=utf-8", name);
        }
    }
}
