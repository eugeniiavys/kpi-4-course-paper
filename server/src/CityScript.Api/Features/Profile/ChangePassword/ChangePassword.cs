using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Auth.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Profile.ChangePassword;

/// <summary>
/// Зріз «Зміна пароля»: <c>POST /api/profile/change-password</c>. Після зміни оновлюється <c>security_stamp</c>,
/// тож усі раніше видані токени стають недійсними, а у відповіді — новий токен для поточної сесії.
/// </summary>
public sealed class ChangePassword : IFeatureEndpoint
{
    public sealed record Request(string? CurrentPassword, string? NewPassword, string? ConfirmPassword);

    /// <summary>Чинний пароль обов'язковий; новий — за правилами реєстрації й збігається з підтвердженням.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.CurrentPassword).NotEmpty().WithMessage("Вкажіть чинний пароль");
            RuleFor(r => r.NewPassword).StrongPassword();
            RuleFor(r => r.ConfirmPassword).Equal(r => r.NewPassword)
                .WithErrorCode("mismatch").WithMessage("Паролі не збігаються");
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/profile/change-password", (Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(user.UserId()!.Value, request, ct))
            .WithValidation<Request>()
            .RequireAuthorization()
            .WithName("ChangePassword")
            .WithTags("Profile")
            .WithSummary("Змінити пароль")
            .Produces<AuthResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    /// <summary>Перевіряє чинний пароль і зберігає хеш нового.</summary>
    public sealed class Handler(AppDbContext db, JwtTokens tokens, IPasswordHasher<User> hasher)
    {
        /// <summary>Новий токен або помилка поля <c>currentPassword</c>.</summary>
        public async Task<IResult> HandleAsync(Guid userId, Request request, CancellationToken ct)
        {
            var u = await db.Users.FirstAsync(x => x.Id == userId, ct);
            if (hasher.VerifyHashedPassword(u, u.PasswordHash, request.CurrentPassword!) == PasswordVerificationResult.Failed)
            {
                return ApiProblems.Validation([new FieldError("currentPassword", "invalid_password", "Невірний чинний пароль")]);
            }

            u.PasswordHash = hasher.HashPassword(u, request.NewPassword!);
            u.SecurityStamp = JwtTokens.NewStamp();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new AuthResponse(tokens.Issue(u), UserDto.From(u)));
        }
    }
}
