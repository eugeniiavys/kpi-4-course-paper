using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ratings.RateScenario;

/// <summary>
/// Зріз «Оцінити сценарій» (U-23, U-25, U-26): <c>PUT /api/scenarios/{id}/rating</c> — відповідність запиту 1–5
/// і необов'язковий коментар. Оцінює лише власник збереженого сценарію; повторний запит змінює оцінку.
/// </summary>
public sealed class RateScenario : IFeatureEndpoint
{
    public const int MaxCommentLength = 500;

    public sealed record Request(int? Score, string? Comment);

    /// <summary>Оцінка 1–5, коментар до 500 символів без нуль-байтів.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Score).NotNull().WithMessage("Оберіть оцінку")
                .InclusiveBetween(1, 5).WithErrorCode("out_of_range").WithMessage("Оцінка — від 1 до 5");
            RuleFor(r => r.Comment).Must(c => c is null || c.Trim().Length <= MaxCommentLength)
                .WithErrorCode("too_long").WithMessage($"Коментар — до {MaxCommentLength} символів");
            RuleFor(r => r.Comment).Must(c => c is null || !c.Contains('\0'))
                .WithErrorCode("invalid_chars").WithMessage("Коментар містить недопустимі символи");
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/scenarios/{id:guid}/rating", (Guid id, Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, request, ct))
            .WithValidation<Request>()
            .RequireAuthorization()
            .WithName("RateScenario")
            .WithTags("Ratings")
            .WithSummary("Оцінити власний збережений сценарій")
            .Produces<ScenarioRatingDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Створює або оновлює оцінку.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Поточна оцінка або 404 для чужого, неіснуючого, незбереженого чи прихованого сценарію.</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid userId, Request request, CancellationToken ct)
        {
            var own = await db.Scenarios.AnyAsync(s => s.Id == id && s.OwnerId == userId && s.IsSaved && !s.IsHiddenByAdmin, ct);
            if (!own)
            {
                return Results.NotFound();
            }

            var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
            var rating = await db.ScenarioRatings.FirstOrDefaultAsync(r => r.ScenarioId == id && r.UserId == userId, ct);
            if (rating is null)
            {
                rating = new ScenarioRating { ScenarioId = id, UserId = userId };
                db.ScenarioRatings.Add(rating);
            }

            rating.Relevance = (short)request.Score!.Value;
            rating.Comment = comment;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                // Два одночасні перші PUT: другий вставив той самий ключ — застосовуємо його як оновлення.
                db.ChangeTracker.Clear();
                rating = await db.ScenarioRatings.FirstAsync(r => r.ScenarioId == id && r.UserId == userId, ct);
                rating.Relevance = (short)request.Score!.Value;
                rating.Comment = comment;
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(ScenarioRatingDto.From(rating));
        }
    }
}
