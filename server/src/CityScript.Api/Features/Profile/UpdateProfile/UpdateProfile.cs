using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Features.Auth.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Profile.UpdateProfile;

/// <summary>Зріз «Редагування профілю» (U-03, звужено): <c>PATCH /api/profile</c> — змінює відображуване ім'я.</summary>
public sealed class UpdateProfile : IFeatureEndpoint
{
    public const int MaxDisplayNameLength = 100;

    public sealed record Request(string? DisplayName);

    /// <summary>Ім'я — 1–100 символів після обрізання пробілів, без керівних символів.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.DisplayName).Must(n => !string.IsNullOrWhiteSpace(n))
                .WithErrorCode("not_empty").WithMessage("Вкажіть ім'я");
            RuleFor(r => r.DisplayName).Must(n => n is null || n.Trim().Length <= MaxDisplayNameLength)
                .WithErrorCode("too_long").WithMessage($"Ім'я — до {MaxDisplayNameLength} символів");
            RuleFor(r => r.DisplayName).Must(n => n is null || !n.Any(char.IsControl))
                .WithErrorCode("invalid_chars").WithMessage("Ім'я містить недопустимі символи");
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPatch("/profile", (Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(user.UserId()!.Value, request, ct))
            .WithValidation<Request>()
            .RequireAuthorization()
            .WithName("UpdateProfile")
            .WithTags("Profile")
            .WithSummary("Змінити відображуване ім'я")
            .Produces<UserDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    /// <summary>Зберігає нове ім'я.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Оновлений профіль.</summary>
        public async Task<IResult> HandleAsync(Guid userId, Request request, CancellationToken ct)
        {
            var u = await db.Users.FirstAsync(x => x.Id == userId, ct);
            u.DisplayName = request.DisplayName!.Trim();
            await db.SaveChangesAsync(ct);
            return Results.Ok(UserDto.From(u));
        }
    }
}
