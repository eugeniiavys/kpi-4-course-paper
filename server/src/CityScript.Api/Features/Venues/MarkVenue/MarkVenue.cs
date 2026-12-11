using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Venues.MarkVenue;

/// <summary>Зріз «Додати майданчик» (A-26): <c>POST /api/admin/venues</c> — позначає наявну локацію як майданчик.</summary>
public sealed class MarkVenue : IFeatureEndpoint
{
    public sealed record Request(Guid? LocationId);

    /// <summary>Потрібен id локації.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.LocationId).NotNull().WithMessage("Оберіть локацію");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/venues", (Request request, Handler handler, CancellationToken ct) => handler.HandleAsync(request, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("MarkVenue")
            .WithTags("Admin")
            .WithSummary("Позначити локацію як майданчик подій")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Ставить <c>is_venue = true</c>.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>204 або 404.</summary>
        public async Task<IResult> HandleAsync(Request request, CancellationToken ct)
        {
            var updated = await db.Locations.Where(l => l.Id == request.LocationId)
                .ExecuteUpdateAsync(l => l.SetProperty(x => x.IsVenue, true).SetProperty(x => x.UpdatedAt, DateTime.UtcNow), ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        }
    }
}
