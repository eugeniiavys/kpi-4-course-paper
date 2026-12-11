using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.AddLocationPhoto;

/// <summary>
/// Зріз «Додати фото» (A-09, A-10): <c>POST /api/admin/locations/{id}/photos</c> (multipart, поле <c>file</c>) —
/// JPEG/PNG до 10 МБ, файл додається в кінець <c>photo_paths</c>.
/// </summary>
public sealed class AddLocationPhoto : IFeatureEndpoint
{
    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/locations/{id:guid}/photos", (Guid id, IFormFile? file, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, file, ct))
            // Автентифікація — Bearer-токеном, а не cookie, тож антифорджері-токен не потрібен.
            .DisableAntiforgery()
            .RequireAdmin()
            .WithName("AddLocationPhoto")
            .WithTags("Admin")
            .WithSummary("Завантажити фото локації")
            .Produces<AdminLocationDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Перевіряє файл, зберігає й дописує шлях.</summary>
    public sealed class Handler(AppDbContext db, LocationPhotoStore store)
    {
        /// <summary>200 з оновленою карткою, 400 (не той формат чи розмір) або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, IFormFile? file, CancellationToken ct)
        {
            if (file is null || file.Length == 0)
            {
                return ApiProblems.Validation([new FieldError("file", "required", "Оберіть файл")]);
            }

            if (file.Length > LocationPhotoStore.MaxBytes)
            {
                return ApiProblems.Validation([new FieldError("file", "too_large", "Файл більший за 10 МБ")]);
            }

            var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
            if (location is null)
            {
                return Results.NotFound();
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            var content = buffer.ToArray();
            var extension = LocationPhotoStore.DetectExtension(content);
            if (extension is null)
            {
                return ApiProblems.Validation([new FieldError("file", "invalid_format", "Підтримуються лише JPEG і PNG")]);
            }

            var path = await store.SaveAsync(id, content, extension, ct);
            try
            {
                location.PhotoPaths = [.. location.PhotoPaths, path];
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                store.DeleteIfAdminUpload(id, path);
                throw;
            }

            return Results.Ok(await AdminLocationDto.LoadAsync(db, id, ct));
        }
    }
}
