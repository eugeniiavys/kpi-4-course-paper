using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.CopyScenario;

/// <summary>
/// Зріз «Скопіювати собі» (U-27): <c>POST /api/p/{slug}/copy</c> — створює збережений сценарій користувача
/// з тими самими точками й маршрутом; оригіналу збільшується лічильник копій.
/// </summary>
public sealed class CopyScenario : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/p/{slug}/copy", (string slug, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(slug, user.UserId()!.Value, ct))
            .RequireAuthorization()
            .WithName("CopyScenario")
            .WithTags("Scenarios")
            .WithSummary("Скопіювати опублікований сценарій собі")
            .Produces<ScenarioDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Копіює сценарій в одній транзакції.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Нова копія або 404.</summary>
        public async Task<IResult> HandleAsync(string slug, Guid userId, CancellationToken ct)
        {
            var source = await ScenarioReader.FindBySlugAsync(db, slug, ct);
            if (source is null)
            {
                return Results.NotFound();
            }

            var copy = new Scenario
            {
                OwnerId = userId,
                IsSaved = true,
                CopiedFromId = source.Id,
                Title = source.Title,
                AtmosphereText = source.AtmosphereText,
                Params = source.Params,
                StartPoint = (NetTopologySuite.Geometries.Point)source.StartPoint.Copy(),
                StartAt = source.StartAt,
                TotalMinutes = source.TotalMinutes,
                TotalCostUah = source.TotalCostUah,
                RoutingIsApproximate = source.RoutingIsApproximate,
                Points = source.Points.Select(x => new ScenarioPoint
                {
                    Position = x.Position,
                    LocationId = x.LocationId,
                    EventId = x.EventId,
                    ArriveAt = x.ArriveAt,
                    StayMinutes = x.StayMinutes,
                    WalkMinutesFromPrev = x.WalkMinutesFromPrev,
                    WalkMetersFromPrev = x.WalkMetersFromPrev,
                    EstCostUah = x.EstCostUah,
                    MatchScore = x.MatchScore,
                    IsFixedTime = x.IsFixedTime,
                }).ToList(),
                Route = source.Route is { } r ? new ScenarioRoute { Polyline = r.Polyline } : null,
            };
            db.Scenarios.Add(copy);
            source.CopiesCount++;
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ScenarioReader.LoadDtoAsync(db, copy.Id, userId, ct));
        }
    }
}
