using System.Text.Json;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.ListCatalog;

/// <summary>
/// Зріз «Каталог опублікованих сценаріїв» (G-16):
/// <c>GET /api/catalog/scenarios?sort=date|popular&amp;district=&amp;maxBudget=&amp;duration=&amp;interest=&amp;page=</c>.
/// Популярність (spec §4.6) = перегляди + 5 × копіювання; доданок оцінок з'явиться разом з оцінюванням.
/// </summary>
public sealed class ListCatalog : IFeatureEndpoint
{
    public const int PageSize = 12;

    /// <summary>Порядок каталогу; у запиті — <c>date</c> або <c>popular</c> (регістр не важливий).</summary>
    public enum Sort
    {
        Date,
        Popular,
    }

    public sealed record Response(IReadOnlyList<ScenarioCardDto> Items, int Total, int Page, int PageSize);

    /// <summary>
    /// Фільтри: район старту з анкети, найбільша загальна вартість (грн, 0 — безкоштовні), тривалість з анкети (год)
    /// та інтерес, обраний в анкеті.
    /// </summary>
    public sealed record Filter(Sort Sort, string? District, int? MaxBudget, int? Duration, Interest? Interest, int Page);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/catalog/scenarios", (string? sort, string? district, int? maxBudget, int? duration, string? interest, int? page,
                    Handler handler, CancellationToken ct) =>
                handler.HandleAsync(new Filter(
                    Enum.TryParse<Sort>(sort, ignoreCase: true, out var s) ? s : Sort.Date,
                    string.IsNullOrWhiteSpace(district) ? null : district.Trim(),
                    maxBudget is >= 0 ? maxBudget : null,
                    duration is > 0 ? duration : null,
                    Enum.TryParse<Interest>(interest, ignoreCase: true, out var i) && !int.TryParse(interest, out _) ? i : null,
                    Paging.Page(page)), ct))
            .WithName("ListCatalog")
            .WithTags("Scenarios")
            .WithSummary("Каталог опублікованих сценаріїв")
            .Produces<Response>();

    /// <summary>Сторінка каталогу.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Картки, загальна кількість і номер сторінки.</summary>
        public async Task<IResult> HandleAsync(Filter filter, CancellationToken ct)
        {
            var (sort, page) = (filter.Sort, filter.Page);
            var query = db.Scenarios.AsNoTracking().Where(s => s.IsInCatalog && s.PublicSlug != null && !s.IsHiddenByAdmin);
            // Відповіді анкети лежать у jsonb params (ScenarioJson: camelCase, enum — рядком) — фільтр через оператор @>.
            if (filter.District is { } district)
            {
                var json = JsonSerializer.Serialize(new { startDistrictCode = district });
                query = query.Where(s => EF.Functions.JsonContains(s.Params, json));
            }

            if (filter.Duration is { } hours)
            {
                var json = JsonSerializer.Serialize(new { durationHours = hours });
                query = query.Where(s => EF.Functions.JsonContains(s.Params, json));
            }

            if (filter.Interest is { } interest)
            {
                var json = JsonSerializer.Serialize(new { interests = new[] { interest.ToString() } });
                query = query.Where(s => EF.Functions.JsonContains(s.Params, json));
            }

            if (filter.MaxBudget is { } budget)
            {
                query = query.Where(s => s.TotalCostUah <= budget);
            }

            var total = await query.CountAsync(ct);
            query = sort == Sort.Popular
                ? query.OrderByDescending(s => s.ViewsCount + 5 * s.CopiesCount).ThenByDescending(s => s.PublishedAt)
                : query.OrderByDescending(s => s.PublishedAt);
            var items = await ScenarioCards.WithPlaces(query.Skip((page - 1) * PageSize).Take(PageSize)).ToListAsync(ct);
            return Results.Ok(new Response(items.Select(ScenarioCards.ToCard).ToList(), total, page, PageSize));
        }
    }
}
