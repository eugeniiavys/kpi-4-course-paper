using System.Security.Claims;
using System.Text.Json;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.UpdateScenario;

/// <summary>
/// Зріз «Редагування сценарію» (U-11, spec §4.3): <c>PATCH /api/scenarios/{id}</c> — назва, час старту й
/// новий упорядкований список точок (зміна порядку кнопками ↑/↓, видалення, додавання з каталогу).
/// Після зміни точок чи старту перераховуються переходи, час прибуття й підсумки.
/// </summary>
public sealed class UpdateScenario : IFeatureEndpoint
{
    public const int MinPoints = 2;

    public const int MaxPoints = 6;

    public sealed record PointRef(Guid? LocationId, Guid? EventId);

    /// <summary>Усі поля необов'язкові: передаються лише ті, що змінюються.</summary>
    public sealed record Request(string? Title, DateTime? StartAt, IReadOnlyList<PointRef>? Points);

    /// <summary>Назва, діапазон часу старту, 2–6 різних точок (NFR-06).</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Title).Must(t => !string.IsNullOrWhiteSpace(t)).When(r => r.Title is not null)
                .WithErrorCode("not_empty").WithMessage("Назва не може бути порожньою");
            RuleFor(r => r.Title).MaximumLength(200).WithErrorCode("too_long").WithMessage("Назва — до 200 символів");
            RuleFor(r => r.StartAt).Must(t => t is null || Math.Abs((t.Value.ToUniversalTime() - DateTime.UtcNow).TotalDays) <= 365)
                .WithErrorCode("out_of_range").WithMessage("Час старту — у межах року від сьогодні");
            When(r => r.Points is not null, () =>
            {
                RuleFor(r => r.Points!.Count).InclusiveBetween(MinPoints, MaxPoints).OverridePropertyName("points")
                    .WithErrorCode("out_of_range").WithMessage($"У сценарії має бути від {MinPoints} до {MaxPoints} точок");
                RuleForEach(r => r.Points).Must(p => (p.LocationId is not null) ^ (p.EventId is not null))
                    .WithErrorCode("invalid_target").WithMessage("Точка — це або локація, або подія");
                RuleFor(r => r.Points).Must(ps => ps!.Select(p => p.LocationId ?? p.EventId).Distinct().Count() == ps!.Count)
                    .WithErrorCode("duplicate").WithMessage("Одне місце не може бути в сценарії двічі");
            });
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPatch("/scenarios/{id:guid}", (Guid id, Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, user.UserId()!.Value, request, ct))
            .WithValidation<Request>()
            .RequireAuthorization()
            .WithName("UpdateScenario")
            .WithTags("Scenarios")
            .WithSummary("Редагувати власний сценарій")
            .Produces<ScenarioDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Застосовує зміни й перераховує часову лінію в одній транзакції.</summary>
    public sealed class Handler(AppDbContext db, TimelineCalculator timeline)
    {
        // Тимчасовий зсув позицій: UNIQUE (scenario_id, position) перевіряється на кожен UPDATE окремо,
        // тож переставити дві точки місцями одним кроком не можна.
        private const int ShiftedPosition = 100;

        /// <summary>Оновлений сценарій, 404 для чужого або помилка валідації (місце не знайдено).</summary>
        public async Task<IResult> HandleAsync(Guid id, Guid userId, Request request, CancellationToken ct)
        {
            var s = await ScenarioReader.FindAsync(db, id, ct);
            if (s is null || s.OwnerId != userId || s.IsHiddenByAdmin)
            {
                return Results.NotFound();
            }

            if (request.Title is { } title)
            {
                s.Title = title.Trim();
            }

            if (request.StartAt is { } startAt)
            {
                s.StartAt = startAt.ToUniversalTime();
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (request.Points is { } refs)
            {
                var error = await ReplacePointsAsync(s, refs, ct);
                if (error is not null)
                {
                    return error;
                }
            }

            if (request.Points is not null || request.StartAt is not null)
            {
                await timeline.RecalculateAsync(s, ct);
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(await ScenarioReader.LoadDtoAsync(db, id, userId, ct));
        }

        private async Task<IResult?> ReplacePointsAsync(Scenario s, IReadOnlyList<PointRef> refs, CancellationToken ct)
        {
            var existing = s.Points.ToDictionary(p => p.LocationId ?? p.EventId!.Value);
            var p = JsonSerializer.Deserialize<ScenarioParams>(s.Params, ScenarioJson.Options)!;

            var ordered = new List<ScenarioPoint>();
            for (var i = 0; i < refs.Count; i++)
            {
                var target = refs[i].LocationId ?? refs[i].EventId!.Value;
                if (existing.TryGetValue(target, out var kept))
                {
                    ordered.Add(kept);
                    continue;
                }

                var point = new ScenarioPoint { ScenarioId = s.Id };
                if (refs[i].LocationId is { } locationId)
                {
                    var location = await PointFactory.FindLocationAsync(db, locationId, ct);
                    if (location is null)
                    {
                        return ApiProblems.Validation([new FieldError($"points[{i}].locationId", "not_found", "Локацію не знайдено")]);
                    }

                    PointFactory.SetLocation(point, location, p);
                }
                else
                {
                    var e = await PointFactory.FindEventAsync(db, refs[i].EventId!.Value, ct);
                    if (e is null)
                    {
                        return ApiProblems.Validation([new FieldError($"points[{i}].eventId", "not_found", "Подію не знайдено")]);
                    }

                    PointFactory.SetEvent(point, e, p);
                }

                ordered.Add(point);
            }

            foreach (var removed in s.Points.Except(ordered).ToList())
            {
                s.Points.Remove(removed);
                db.ScenarioPoints.Remove(removed);
            }

            foreach (var kept in s.Points)
            {
                kept.Position += ShiftedPosition;
            }

            await db.SaveChangesAsync(ct);

            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i].Position = i;
                if (!s.Points.Contains(ordered[i]))
                {
                    s.Points.Add(ordered[i]);
                }
            }

            return null;
        }
    }
}
