using System.Security.Claims;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Geo;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;

namespace CityScript.Api.Features.Scenarios.ExportGoogleMaps;

/// <summary>
/// Зріз «Експорт у Google Maps» (U-13, C-08): <c>GET /api/scenarios/{id}/export/google-maps</c> — лише для
/// зареєстрованих (NFR-04); доступний для свого сценарію й будь-якого опублікованого.
/// </summary>
public sealed class ExportGoogleMaps : IFeatureEndpoint
{
    public sealed record Response(string Url);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/scenarios/{id:guid}/export/google-maps", (Guid id, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user, ct))
            .RequireAuthorization()
            .WithName("ExportGoogleMaps")
            .WithTags("Scenarios")
            .WithSummary("Посилання на маршрут у Google Maps")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Будує URL з точок у порядку проходження.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>URL або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, ClaimsPrincipal user, CancellationToken ct)
        {
            var s = await ScenarioReader.FindAsync(db, id, ct);
            if (s is null || !(ScenarioAccess.CanView(s, user) || (s.PublicSlug is not null && !s.IsHiddenByAdmin)))
            {
                return Results.NotFound();
            }

            var points = s.Points.OrderBy(p => p.Position).Select(TimelineCalculator.PointOf).ToList();
            return Results.Ok(new Response(GoogleMapsUrl.Build(new GeoPoint(s.StartPoint.Y, s.StartPoint.X), points)));
        }
    }
}
