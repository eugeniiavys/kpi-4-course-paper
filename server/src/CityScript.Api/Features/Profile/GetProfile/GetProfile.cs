using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Auth.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Profile.GetProfile;

/// <summary>Зріз «Профіль» (U-03, звужено): <c>GET /api/profile</c> — id, email, відображуване ім'я й роль.</summary>
public sealed class GetProfile : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/profile", (ClaimsPrincipal user, Handler handler, CancellationToken ct) => handler.HandleAsync(user.UserId()!.Value, ct))
            .RequireAuthorization()
            .WithName("GetProfile")
            .WithTags("Profile")
            .WithSummary("Профіль поточного користувача")
            .Produces<UserDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    /// <summary>Читає користувача з БД.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Профіль поточного користувача.</summary>
        public async Task<IResult> HandleAsync(Guid userId, CancellationToken ct)
        {
            var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == userId, ct);
            return Results.Ok(UserDto.From(u));
        }
    }
}
