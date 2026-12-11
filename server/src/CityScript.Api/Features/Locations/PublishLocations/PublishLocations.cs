using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.PublishLocations;

/// <summary>Зріз «Опублікувати вибрані» (spec §4.4d): <c>POST /api/admin/locations/publish</c> — масова зміна статусу на Published.</summary>
public sealed class PublishLocations : IFeatureEndpoint
{
    public const int MaxIds = 500;

    public sealed record Request(List<Guid>? Ids);

    public sealed record Response(int Published);

    /// <summary>Від 1 до <see cref="MaxIds"/> id.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.Ids).NotEmpty().WithMessage("Оберіть хоча б одну локацію")
            .Must(ids => ids!.Count <= MaxIds).When(r => r.Ids is not null).WithMessage($"Не більше {MaxIds} локацій за раз");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/locations/publish", (Request request, Handler handler, CancellationToken ct) => handler.HandleAsync(request, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("PublishLocations")
            .WithTags("Admin")
            .WithSummary("Опублікувати вибрані локації")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Публікує одним UPDATE.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Кількість локацій, що змінили статус.</summary>
        public async Task<Response> HandleAsync(Request request, CancellationToken ct)
        {
            var ids = request.Ids!.Distinct().ToList();
            var updated = await db.Locations.Where(l => ids.Contains(l.Id) && l.Status != LocationStatus.Published)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(l => l.Status, LocationStatus.Published)
                    .SetProperty(l => l.UpdatedAt, DateTime.UtcNow), ct);
            return new Response(updated);
        }
    }
}
