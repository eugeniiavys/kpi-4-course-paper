using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace CityScript.Api.Common.Auth;

/// <summary>
/// JWT-автентифікація (NFR-03, spec §7): HS256, термін 12 год, claims <c>sub</c>, <c>role</c>, <c>stamp</c>.
/// Токен із застарілим <c>stamp</c> (після виходу) відхиляється.
/// </summary>
public static class AuthSetup
{
    public const string AdminRole = nameof(UserRole.Admin);

    public const string UserRoleName = nameof(UserRole.User);

    /// <summary>Підключає JWT Bearer, авторизацію та <see cref="JwtTokens"/>.</summary>
    public static IServiceCollection AddJwtAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var key = SigningKey(configuration);
        services.AddSingleton(new JwtTokens(key));
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = JwtTokens.Issuer,
                    ValidAudience = JwtTokens.Issuer,
                    IssuerSigningKey = key,
                    NameClaimType = JwtTokens.SubjectClaim,
                    RoleClaimType = JwtTokens.RoleClaim,
                    ClockSkew = TimeSpan.FromMinutes(1),
                };
                o.Events = new JwtBearerEvents { OnTokenValidated = CheckSecurityStampAsync };
            });
        services.AddAuthorization();
        return services;
    }

    /// <summary>
    /// Доступ лише адміністратору — еквівалент <c>[Authorize(Roles = "Admin")]</c> для Minimal API (NFR-12):
    /// гість отримує 401, користувач — 403.
    /// </summary>
    public static TBuilder RequireAdmin<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { Roles = AdminRole });

    /// <summary>Id автентифікованого користувача або null для гостя.</summary>
    public static Guid? UserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(JwtTokens.SubjectClaim), out var id) ? id : null;

    /// <summary>Чи має користувач роль адміністратора.</summary>
    public static bool IsAdmin(this ClaimsPrincipal principal) => principal.IsInRole(AdminRole);

    private static async Task CheckSecurityStampAsync(TokenValidatedContext context)
    {
        var id = context.Principal?.UserId();
        var stamp = context.Principal?.FindFirstValue(JwtTokens.StampClaim);
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var valid = id is not null && await db.Users.AnyAsync(u => u.Id == id && u.SecurityStamp == stamp, context.HttpContext.RequestAborted);
        if (!valid)
        {
            context.Fail("Токен відкликано");
        }
    }

    private static SymmetricSecurityKey SigningKey(IConfiguration configuration)
    {
        var secret = configuration["JWT_SIGNING_KEY"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            // Без ключа сервер усе одно стартує, але токени не переживуть перезапуску.
            Console.Error.WriteLine("JWT_SIGNING_KEY не задано: використовується тимчасовий випадковий ключ");
            return new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        }

        var bytes = Encoding.UTF8.GetBytes(secret);
        if (bytes.Length < 32)
        {
            throw new InvalidOperationException("JWT_SIGNING_KEY має містити щонайменше 32 байти");
        }

        return new SymmetricSecurityKey(bytes);
    }
}
