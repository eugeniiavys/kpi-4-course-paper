using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Infrastructure;

namespace CityScript.Api.Features.Locations.GetAdminLocation;

/// <summary>Зріз «Картка локації для редагування» (A-09): <c>GET /api/admin/locations/{id}</c> — будь-якого статусу.</summary>
public sealed class GetAdminLocation : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/locations/{id:guid}", (Guid id, Handler handler, CancellationToken ct) => handler.HandleAsync(id, ct))
            .RequireAdmin()
            .WithName("GetAdminLocation")
            .WithTags("Admin")
            .WithSummary("Повна картка локації для адміністратора")
            .Produces<AdminLocationDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Читає картку.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>200 або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, CancellationToken ct) =>
            await AdminLocationDto.LoadAsync(db, id, ct) is { } dto ? Results.Ok(dto) : Results.NotFound();
    }
}
