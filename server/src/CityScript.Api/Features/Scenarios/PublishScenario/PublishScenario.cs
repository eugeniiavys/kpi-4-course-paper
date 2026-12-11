using System.Security.Claims;
using System.Security.Cryptography;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.PublishScenario;

/// <summary>
/// Зріз «Публікація» (U-12, U-14): <c>POST /api/scenarios/{id}/publish</c> — публічне посилання <c>/p/{slug}</c>
/// і, за бажанням, показ у загальному каталозі. Повторний виклик лише змінює прапорець каталогу.
/// </summary>
public sealed class PublishScenario : IFeatureEndpoint
{
    private const string SlugAlphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    private const int SlugLength = 10;

    public sealed record Request(bool? InCatalog);

    public sealed record Response(string Slug, bool InCatalog, DateTime PublishedAt);

    /// <summary>Прапорець каталогу обов'язковий.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.InCatalog).NotNull().WithMessage("Вкажіть, чи показувати сценарій у каталозі");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/scenarios/{id:guid}/publish", (Guid id, Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, request, ct))
            .WithValidation<Request>()
            .RequireAuthorization()
            .WithName("PublishScenario")
            .WithTags("Scenarios")
            .WithSummary("Опублікувати сценарій за посиланням і/або в каталозі")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Створює slug, якщо його ще немає.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Посилання й стан каталогу або 404 для чужого сценарію.</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid userId, Request request, CancellationToken ct)
        {
            var s = await db.Scenarios.FirstOrDefaultAsync(x => x.Id == id && x.OwnerId == userId && !x.IsHiddenByAdmin, ct);
            if (s is null)
            {
                return Results.NotFound();
            }

            if (s.PublicSlug is null)
            {
                string slug;
                do
                {
                    slug = RandomNumberGenerator.GetString(SlugAlphabet, SlugLength);
                }
                while (await db.Scenarios.AnyAsync(x => x.PublicSlug == slug, ct));

                (s.PublicSlug, s.PublishedAt) = (slug, DateTime.UtcNow);
            }

            s.IsInCatalog = request.InCatalog!.Value;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new Response(s.PublicSlug, s.IsInCatalog, DateTime.SpecifyKind(s.PublishedAt!.Value, DateTimeKind.Utc)));
        }
    }
}
