using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure.Llm;
using FluentValidation;

namespace CityScript.Api.Features.Locations.SuggestLocationTags;

/// <summary>
/// Зріз «Запропонувати теги атмосфери» (A-10, spec §4.4a): <c>POST /api/admin/locations/suggest-tags</c> — Haiku за назвою,
/// категорією, описом і годинами. Працює і для ще не збереженої локації; результат лише підставляється у форму.
/// </summary>
public sealed class SuggestLocationTags : IFeatureEndpoint
{
    public sealed record Request(string? Name, string? CategoryCode, string? Description, string? OpeningHours);

    public sealed record Response(IReadOnlyList<string> Tags, float Confidence);

    /// <summary>Потрібні назва й категорія.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Name).NotEmpty().WithMessage("Спершу вкажіть назву").MaximumLength(300);
            RuleFor(r => r.CategoryCode).NotEmpty().WithMessage("Спершу оберіть категорію");
            RuleFor(r => r.Description).MaximumLength(4000);
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/locations/suggest-tags", (Request request, Handler handler, CancellationToken ct) => handler.HandleAsync(request, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("SuggestLocationTags")
            .WithTags("Admin")
            .WithSummary("Запропонувати теги атмосфери через LLM")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    /// <summary>Один виклик LLM через <see cref="AtmosphereTagger"/>.</summary>
    public sealed class Handler(AtmosphereTagger tagger, ILogger<Handler> logger)
    {
        /// <summary>Теги або 503, якщо LLM недоступний.</summary>
        public async Task<IResult> HandleAsync(Request request, CancellationToken ct)
        {
            try
            {
                var (codes, confidence) = await tagger.SuggestAsync(request.Name!.Trim(), request.CategoryCode!, request.Description,
                    request.OpeningHours, ct);
                return Results.Ok(new Response(codes, confidence));
            }
            catch (LlmException ex)
            {
                logger.LogWarning(ex, "Пропозиція тегів недоступна");
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, type: "llm_unavailable",
                    title: "Не вдалося отримати пропозицію — оберіть теги вручну");
            }
        }
    }
}
