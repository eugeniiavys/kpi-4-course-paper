using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Users.GetUser;

/// <summary>
/// Зріз «Картка облікового запису» (A-04): <c>GET /api/admin/users/{id}</c> — дата реєстрації, кількість збережених
/// і опублікованих сценаріїв та останні сценарії користувача. Лише перегляд.
/// </summary>
public sealed class GetUser : IFeatureEndpoint
{
    public const int RecentScenarios = 10;

    public sealed record ScenarioItem(Guid Id, string Title, DateTime CreatedAt, string? PublicSlug, bool IsHiddenByAdmin);

    public sealed record Response(
        Guid Id,
        string Email,
        string DisplayName,
        UserRole Role,
        DateTime CreatedAt,
        int SavedCount,
        int PublishedCount,
        IReadOnlyList<ScenarioItem> Scenarios);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/users/{id:guid}", (Guid id, Handler handler, CancellationToken ct) => handler.HandleAsync(id, ct))
            .RequireAdmin()
            .WithName("GetUser")
            .WithTags("Admin")
            .WithSummary("Картка користувача")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Читає користувача й його збережені сценарії.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>200 або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, CancellationToken ct)
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
            if (user is null)
            {
                return Results.NotFound();
            }

            var saved = db.Scenarios.AsNoTracking().Where(s => s.OwnerId == id && s.IsSaved);
            var scenarios = await saved.OrderByDescending(s => s.CreatedAt).Take(RecentScenarios)
                .Select(s => new ScenarioItem(s.Id, s.Title, s.CreatedAt, s.PublicSlug, s.IsHiddenByAdmin))
                .ToListAsync(ct);
            return Results.Ok(new Response(user.Id, user.Email, user.DisplayName, user.Role, user.CreatedAt,
                await saved.CountAsync(ct), await saved.CountAsync(s => s.PublicSlug != null, ct), scenarios));
        }
    }
}
