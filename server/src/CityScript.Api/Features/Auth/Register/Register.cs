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

namespace CityScript.Api.Features.Auth.Register;

/// <summary>Зріз «Реєстрація» (G-03, NFR-01, NFR-02): <c>POST /api/auth/register</c> — одразу повертає токен.</summary>
public sealed class Register : IFeatureEndpoint
{
    public sealed record Request(string? Email, string? Password, string? ConfirmPassword);

    /// <summary>Формат email, довжина й складність пароля, збіг підтвердження (NFR-06).</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Email).NotEmpty().WithMessage("Вкажіть email")
                .MaximumLength(254).WithMessage("Email задовгий")
                .EmailAddress().WithErrorCode("invalid_email").WithMessage("Некоректний email");
            RuleFor(r => r.Password).StrongPassword();
            RuleFor(r => r.ConfirmPassword).Equal(r => r.Password)
                .WithErrorCode("mismatch").WithMessage("Паролі не збігаються");
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/auth/register", (Request request, Handler handler, CancellationToken ct) => handler.HandleAsync(request, ct))
            .WithValidation<Request>()
            .WithName("Register")
            .WithTags("Auth")
            .WithSummary("Реєстрація за email і паролем")
            .Produces<AuthResponse>();

    /// <summary>Створює користувача з роллю <c>User</c>.</summary>
    public sealed class Handler(AppDbContext db, JwtTokens tokens, IPasswordHasher<User> hasher)
    {
        /// <summary>Токен і користувач або помилка «email уже зайнятий».</summary>
        public async Task<IResult> HandleAsync(Request request, CancellationToken ct)
        {
            var email = request.Email!.Trim();
            if (await db.Users.AnyAsync(u => u.Email == email, ct))
            {
                return Taken();
            }

            var user = new User
            {
                Email = email,
                PasswordHash = "",
                DisplayName = email[..email.IndexOf('@')],
                SecurityStamp = JwtTokens.NewStamp(),
            };
            user.PasswordHash = hasher.HashPassword(user, request.Password!);
            db.Users.Add(user);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                // Два одночасні запити з тим самим email: перевірку вище пройшли обидва, UNIQUE спрацював на другому.
                return Taken();
            }

            return Results.Ok(new AuthResponse(tokens.Issue(user), UserDto.From(user)));
        }

        private static IResult Taken() =>
            ApiProblems.Validation([new FieldError("email", "taken", "Користувач з таким email уже зареєстрований")]);
    }
}
