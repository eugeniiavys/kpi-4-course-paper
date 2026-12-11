using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Venues.AddVenueAlias;

/// <summary>Зріз «Альтернативна назва» (UI-15, A-26): <c>POST /api/admin/venues/{id}/aliases</c>.</summary>
public sealed class AddVenueAlias : IFeatureEndpoint
{
    public sealed record Request(string? Alias);

    public sealed record Response(Guid Id, string Value);

    /// <summary>Назва 2–300 символів.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.Alias).NotEmpty().WithMessage("Вкажіть назву")
            .Must(a => a!.Trim().Length is >= 2 and <= 300).When(r => !string.IsNullOrEmpty(r.Alias))
            .WithErrorCode("length").WithMessage("Назва — від 2 до 300 символів");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/venues/{id:guid}/aliases", (Guid id, Request request, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, request, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("AddVenueAlias")
            .WithTags("Admin")
            .WithSummary("Додати альтернативну назву майданчика")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Додає аліас; UNIQUE (location_id, alias) без урахування регістру (citext).</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Створений аліас; 404 — не майданчик; 400 — така назва вже є.</summary>
        public async Task<IResult> HandleAsync(Guid id, Request request, CancellationToken ct)
        {
            if (!await db.Locations.AnyAsync(l => l.Id == id && l.IsVenue, ct))
            {
                return Results.NotFound();
            }

            var value = request.Alias!.Trim();
            if (await db.VenueAliases.AnyAsync(a => a.LocationId == id && a.Alias == value, ct))
            {
                return ApiProblems.Validation([new FieldError("alias", "duplicate", "Така назва вже є")]);
            }

            var alias = new VenueAlias { LocationId = id, Alias = value };
            db.VenueAliases.Add(alias);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new Response(alias.Id, alias.Alias));
        }
    }
}
