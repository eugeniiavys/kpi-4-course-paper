using System.Security.Claims;
using System.Text.Json;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.RateLimiting;
using CityScript.Api.Common.Validation;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.ReplacePoint;

/// <summary>
/// Зріз «Заміна точки» (G-13, spec §4.2): <c>POST /api/scenarios/{id}/points/{position}/replace</c> —
/// підставляє локацію або подію й перераховує час наступних точок, підсумки й маршрут.
/// </summary>
public sealed class ReplacePoint : IFeatureEndpoint
{
    public sealed record Request(Guid? LocationId, Guid? EventId);

    /// <summary>Рівно одне з двох.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() =>
            RuleFor(r => r).Must(r => (r.LocationId is not null) ^ (r.EventId is not null))
                .OverridePropertyName("locationId").WithErrorCode("invalid_target").WithMessage("Вкажіть або локацію, або подію");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/scenarios/{id:guid}/points/{position:int}/replace",
                (Guid id, int position, Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                    handler.HandleAsync(id, position, request, user, ct))
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitingSetup.ReplacePolicy)
            .WithName("ReplacePoint")
            .WithTags("Scenarios")
            .WithSummary("Замінити точку сценарію")
            .Produces<ScenarioDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    /// <summary>Заміна й перерахунок в одній транзакції (одне <c>SaveChanges</c>).</summary>
    public sealed class Handler(AppDbContext db, TimelineCalculator timeline)
    {
        /// <summary>Оновлений сценарій, 404 або помилка валідації (місце не знайдено чи вже є в сценарії).</summary>
        public async Task<IResult> HandleAsync(Guid id, int position, Request request, ClaimsPrincipal user, CancellationToken ct)
        {
            var scenario = await ScenarioReader.FindAsync(db, id, ct);
            var point = scenario?.Points.FirstOrDefault(p => p.Position == position);
            if (scenario is null || !ScenarioAccess.CanChangePoints(scenario, user) || point is null)
            {
                return Results.NotFound();
            }

            var targetId = request.LocationId ?? request.EventId!.Value;
            if (scenario.Points.Any(p => p != point && (p.LocationId ?? p.EventId) == targetId))
            {
                return ApiProblems.Validation([new FieldError(Field(request), "duplicate", "Це місце вже є в сценарії")]);
            }

            var p = JsonSerializer.Deserialize<ScenarioParams>(scenario.Params, ScenarioJson.Options)!;
            if (request.LocationId is { } locationId)
            {
                var location = await PointFactory.FindLocationAsync(db, locationId, ct);
                if (location is null)
                {
                    return ApiProblems.Validation([new FieldError("locationId", "not_found", "Локацію не знайдено")]);
                }

                PointFactory.SetLocation(point, location, p);
            }
            else
            {
                var e = await PointFactory.FindEventAsync(db, request.EventId!.Value, ct);
                if (e is null)
                {
                    return ApiProblems.Validation([new FieldError("eventId", "not_found", "Подію не знайдено")]);
                }

                PointFactory.SetEvent(point, e, p);
            }

            await timeline.RecalculateAsync(scenario, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ScenarioReader.LoadDtoAsync(db, scenario.Id, user.UserId(), ct));
        }

        private static string Field(Request r) => r.LocationId is not null ? "locationId" : "eventId";
    }
}
