using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Validation;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.UpdateLocation;

/// <summary>
/// Зріз «Редагування картки локації» (A-09): <c>PUT /api/admin/locations/{id}</c> — назва, опис, категорія, адреса,
/// точка (район перераховується), години, ціни, тривалість, теги атмосфери, прапорець майданчика.
/// Фото змінюються окремими ендпоінтами.
/// </summary>
public sealed class UpdateLocation : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/admin/locations/{id:guid}", (Guid id, LocationForm request, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, request, ct))
            .WithValidation<LocationForm>()
            .RequireAdmin()
            .WithName("UpdateLocation")
            .WithTags("Admin")
            .WithSummary("Змінити картку локації")
            .Produces<AdminLocationDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Оновлює поля локації.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>200 з карткою, 400 або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, LocationForm request, CancellationToken ct)
        {
            var location = await db.Locations.Include(l => l.Tags).FirstOrDefaultAsync(l => l.Id == id, ct);
            if (location is null)
            {
                return Results.NotFound();
            }

            var errors = await LocationFormApplier.ApplyAsync(db, location, request, ct);
            if (errors.Count > 0)
            {
                return ApiProblems.Validation(errors);
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(await AdminLocationDto.LoadAsync(db, id, ct));
        }
    }
}
