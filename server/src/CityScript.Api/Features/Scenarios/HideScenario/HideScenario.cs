using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Scenarios.HideScenario;

/// <summary>
/// Зріз «Приховати сценарій» (A-07): <c>POST /api/admin/scenarios/{id}/hide {reason}</c> і <c>…/unhide</c>.
/// Прихований сценарій зникає з каталогу й за публічним посиланням; запис не видаляється.
/// </summary>
public sealed class HideScenario : IFeatureEndpoint
{
    public sealed record Request(string? Reason);

    /// <summary>Причина обов'язкова.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.Reason).NotEmpty().WithMessage("Вкажіть причину")
            .MaximumLength(500).WithMessage("Причина — до 500 символів");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/scenarios/{id:guid}/hide", (Guid id, Request request, Handler handler, CancellationToken ct) =>
                handler.SetHiddenAsync(id, request.Reason!.Trim(), ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("HideScenario")
            .WithTags("Admin")
            .WithSummary("Приховати сценарій з причиною")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapPost("/admin/scenarios/{id:guid}/unhide", (Guid id, Handler handler, CancellationToken ct) =>
                handler.SetHiddenAsync(id, null, ct))
            .RequireAdmin()
            .WithName("UnhideScenario")
            .WithTags("Admin")
            .WithSummary("Повернути прихований сценарій")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Ставить або знімає прапорець приховування.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary><paramref name="reason"/> null — повернути сценарій. 204 або 404.</summary>
        public async Task<IResult> SetHiddenAsync(Guid id, string? reason, CancellationToken ct)
        {
            var updated = await db.Scenarios.Where(s => s.Id == id && s.IsSaved).ExecuteUpdateAsync(u => u
                .SetProperty(s => s.IsHiddenByAdmin, reason != null)
                .SetProperty(s => s.HiddenReason, reason)
                .SetProperty(s => s.UpdatedAt, DateTime.UtcNow), ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
