using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Auth.Logout;

/// <summary>
/// Зріз «Вихід» (U-01): <c>POST /api/auth/logout</c> — змінює <c>security_stamp</c>,
/// тож усі раніше видані токени користувача перестають діяти.
/// </summary>
public sealed class Logout : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/auth/logout", (ClaimsPrincipal user, Handler handler, CancellationToken ct) => handler.HandleAsync(user, ct))
            .RequireAuthorization()
            .WithName("Logout")
            .WithTags("Auth")
            .WithSummary("Вихід: відкликати всі токени користувача")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

    /// <summary>Оновлює штамп безпеки.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 після відкликання.</summary>
        public async Task<IResult> HandleAsync(ClaimsPrincipal user, CancellationToken ct)
        {
            var id = user.UserId();
            await db.Users.Where(u => u.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, JwtTokens.NewStamp()), ct);
            return Results.NoContent();
        }
    }
}
