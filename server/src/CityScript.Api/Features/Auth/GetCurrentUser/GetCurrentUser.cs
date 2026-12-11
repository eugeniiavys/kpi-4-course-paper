using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Auth.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Auth.GetCurrentUser;

/// <summary>Зріз «Поточний користувач»: <c>GET /api/auth/me</c> — клієнт перевіряє збережений токен при запуску.</summary>
public sealed class GetCurrentUser : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/auth/me", (ClaimsPrincipal user, Handler handler, CancellationToken ct) => handler.HandleAsync(user, ct))
            .RequireAuthorization()
            .WithName("GetCurrentUser")
            .WithTags("Auth")
            .WithSummary("Поточний користувач за токеном")
            .Produces<UserDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    /// <summary>Читає користувача з БД.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Дані користувача.</summary>
        public async Task<IResult> HandleAsync(ClaimsPrincipal user, CancellationToken ct)
        {
            var id = user.UserId();
            var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == id, ct);
            return Results.Ok(UserDto.From(u));
        }
    }
}
