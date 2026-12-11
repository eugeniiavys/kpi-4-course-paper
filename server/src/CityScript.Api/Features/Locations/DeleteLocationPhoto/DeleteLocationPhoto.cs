using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.DeleteLocationPhoto;

/// <summary>
/// Зріз «Видалити фото» (A-09): <c>DELETE /api/admin/locations/{id}/photos/{index}</c> — прибирає шлях з <c>photo_paths</c>;
/// файл видаляється з диска, лише якщо його завантажив адміністратор.
/// </summary>
public sealed class DeleteLocationPhoto : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/admin/locations/{id:guid}/photos/{index:int}", (Guid id, int index, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, index, ct))
            .RequireAdmin()
            .WithName("DeleteLocationPhoto")
            .WithTags("Admin")
            .WithSummary("Видалити фото локації")
            .Produces<AdminLocationDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Видаляє фото за позицією.</summary>
    public sealed class Handler(AppDbContext db, LocationPhotoStore store)
    {
        /// <summary>200 з оновленою карткою або 404 (немає локації чи фото з таким індексом).</summary>
        public async Task<IResult> HandleAsync(Guid id, int index, CancellationToken ct)
        {
            var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
            if (location is null || index < 0 || index >= location.PhotoPaths.Count)
            {
                return Results.NotFound();
            }

            var removed = location.PhotoPaths[index];
            location.PhotoPaths = location.PhotoPaths.Where((_, i) => i != index).ToList();
            await db.SaveChangesAsync(ct);
            store.DeleteIfAdminUpload(id, removed);
            return Results.Ok(await AdminLocationDto.LoadAsync(db, id, ct));
        }
    }
}
