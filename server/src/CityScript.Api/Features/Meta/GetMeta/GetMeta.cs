using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Questionnaire;
using CityScript.Api.Features.Scenarios.GenerateScenarios;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Meta;

/// <summary>Зріз «Довідники для клієнта» (UI-09): <c>GET /api/meta</c> — райони, категорії, теги й варіанти анкети.</summary>
public sealed class GetMeta : IFeatureEndpoint
{
    public sealed record DistrictDto(string Code, string Name);

    public sealed record CategoryDto(string Code, string Name, Interest Interest, string Icon);

    public sealed record TagDto(string Code, string Name, bool InQuestionnaire);

    public sealed record QuestionnaireDto(
        IReadOnlyList<QuestionnaireOption<Company>> Companies,
        IReadOnlyList<QuestionnaireOption<Interest>> Interests,
        int MaxInterests,
        IReadOnlyList<QuestionnaireOption<Atmosphere>> Atmospheres,
        IReadOnlyList<QuestionnaireOption<int?>> Budgets,
        IReadOnlyList<QuestionnaireOption<int>> Durations,
        IReadOnlyList<QuestionnaireOption<WantEvent>> WantEvents);

    public sealed record Response(
        IReadOnlyList<DistrictDto> Districts,
        IReadOnlyList<CategoryDto> Categories,
        IReadOnlyList<TagDto> AtmosphereTags,
        QuestionnaireDto Questionnaire);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/meta", (Handler handler, CancellationToken ct) => handler.HandleAsync(ct))
            .WithName("GetMeta")
            .WithTags("Meta")
            .WithSummary("Довідники й варіанти анкети")
            .Produces<Response>();

    /// <summary>Читає довідники з БД.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Повертає довідники; варіанти анкети — з <see cref="QuestionnaireOptions"/>.</summary>
        public async Task<Response> HandleAsync(CancellationToken ct)
        {
            var districts = await db.Districts.AsNoTracking().OrderBy(d => d.NameUk)
                .Select(d => new DistrictDto(d.Code, d.NameUk)).ToListAsync(ct);
            var categories = await db.Categories.AsNoTracking().OrderBy(c => c.Interest).ThenBy(c => c.NameUk)
                .Select(c => new CategoryDto(c.Code, c.NameUk, c.Interest, c.Icon)).ToListAsync(ct);
            var tags = await db.AtmosphereTags.AsNoTracking().OrderByDescending(t => t.InQuestionnaire).ThenBy(t => t.NameUk)
                .Select(t => new TagDto(t.Code, t.NameUk, t.InQuestionnaire)).ToListAsync(ct);

            return new Response(districts, categories, tags, new QuestionnaireDto(
                QuestionnaireOptions.Companies, QuestionnaireOptions.Interests, GenerateScenarios.MaxInterests, QuestionnaireOptions.Atmospheres,
                QuestionnaireOptions.Budgets, QuestionnaireOptions.Durations, QuestionnaireOptions.WantEvents));
        }
    }
}
