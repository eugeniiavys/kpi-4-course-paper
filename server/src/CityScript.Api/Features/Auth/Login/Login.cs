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

namespace CityScript.Api.Features.Auth.Login;

/// <summary>Зріз «Вхід» (G-04, NFR-03): <c>POST /api/auth/login</c> → JWT.</summary>
public sealed class Login : IFeatureEndpoint
{
    public sealed record Request(string? Email, string? Password);

    /// <summary>Обидва поля обов'язкові.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Email).NotEmpty().WithMessage("Вкажіть email");
            RuleFor(r => r.Password).NotEmpty().WithMessage("Вкажіть пароль");
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/auth/login", (Request request, Handler handler, CancellationToken ct) => handler.HandleAsync(request, ct))
            .WithValidation<Request>()
            .WithName("Login")
            .WithTags("Auth")
            .WithSummary("Вхід за email і паролем")
            .Produces<AuthResponse>();

    /// <summary>Перевіряє пароль за хешем.</summary>
    public sealed class Handler(AppDbContext db, JwtTokens tokens, IPasswordHasher<User> hasher)
    {
        /// <summary>Токен або одна й та сама помилка для невідомого email і хибного пароля.</summary>
        public async Task<IResult> HandleAsync(Request request, CancellationToken ct)
        {
            var email = request.Email!.Trim();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
            var result = user is null ? PasswordVerificationResult.Failed : hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password!);
            if (result == PasswordVerificationResult.Failed)
            {
                return ApiProblems.Validation([new FieldError("password", "invalid_credentials", "Невірний email або пароль")]);
            }

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user!.PasswordHash = hasher.HashPassword(user, request.Password!);
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(new AuthResponse(tokens.Issue(user!), UserDto.From(user!)));
        }
    }
}
