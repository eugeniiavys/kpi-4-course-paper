using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Geo;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Infrastructure;

namespace CityScript.Api.Features.Locations.CreateLocation;

/// <summary>
/// Зріз «Додати місце вручну» (A-10, spec §4.4a): <c>POST /api/admin/locations</c>. Місце — <c>source = Manual</c>,
/// без <c>osm_id</c> (імпорт OSM його не чіпає) і одразу <c>Published</c>, тож бере участь у генерації. Фото додаються окремо.
/// </summary>
public sealed class CreateLocation : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/locations", (LocationForm request, Handler handler, CancellationToken ct) => handler.HandleAsync(request, ct))
            .WithValidation<LocationForm>()
            .RequireAdmin()
            .WithName("CreateLocation")
            .WithTags("Admin")
            .WithSummary("Створити локацію вручну")
            .Produces<AdminLocationDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Створює локацію.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>201 з карткою або 400 з помилками полів.</summary>
        public async Task<IResult> HandleAsync(LocationForm request, CancellationToken ct)
        {
            var location = new Location
            {
                Name = "",
                CategoryCode = "",
                DistrictCode = "",
                Point = KyivGeo.CreatePoint(request.Lat!.Value, request.Lng!.Value),
                Source = LocationSource.Manual,
                Status = LocationStatus.Published,
            };
            var errors = await LocationFormApplier.ApplyAsync(db, location, request, ct);
            if (errors.Count > 0)
            {
                return ApiProblems.Validation(errors);
            }

            db.Locations.Add(location);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/admin/locations/{location.Id}", await AdminLocationDto.LoadAsync(db, location.Id, ct));
        }
    }
}
