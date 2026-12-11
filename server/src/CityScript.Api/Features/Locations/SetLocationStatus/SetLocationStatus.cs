using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.SetLocationStatus;

/// <summary>
/// Зріз «Зміна статусу локації вручну» (spec §4.4d, A-11): <c>PUT /api/admin/locations/{id}/status</c>.
/// <c>Rejected</c> — це й є приховування без видалення: локація зникає з генератора, каталогу й картки.
/// </summary>
public sealed class SetLocationStatus : IFeatureEndpoint
{
    public sealed record Request(LocationStatus? Status);

    /// <summary>Статус обов'язковий.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.Status).NotNull().IsInEnum().WithMessage("Оберіть статус");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/admin/locations/{id:guid}/status", (Guid id, Request request, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, request, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("SetLocationStatus")
            .WithTags("Admin")
            .WithSummary("Змінити статус локації")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Записує статус.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, Request request, CancellationToken ct)
        {
            var updated = await db.Locations.Where(l => l.Id == id).ExecuteUpdateAsync(u => u
                .SetProperty(l => l.Status, request.Status!.Value)
                .SetProperty(l => l.UpdatedAt, DateTime.UtcNow), ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
