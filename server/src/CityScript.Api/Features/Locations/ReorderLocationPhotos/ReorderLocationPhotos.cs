using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Validation;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.ReorderLocationPhotos;

/// <summary>
/// Зріз «Порядок фото» (A-09): <c>PUT /api/admin/locations/{id}/photos/order</c> — новий порядок тих самих шляхів;
/// перше фото — головне.
/// </summary>
public sealed class ReorderLocationPhotos : IFeatureEndpoint
{
    public sealed record Request(List<string>? Paths);

    /// <summary>Список обов'язковий.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator() => RuleFor(r => r.Paths).NotNull().WithMessage("Передайте порядок фото");
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/admin/locations/{id:guid}/photos/order", (Guid id, Request request, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, request, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("ReorderLocationPhotos")
            .WithTags("Admin")
            .WithSummary("Змінити порядок фото локації")
            .Produces<AdminLocationDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Переставляє шляхи.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>200, 400 (список не є перестановкою поточних фото) або 404.</summary>
        public async Task<IResult> HandleAsync(Guid id, Request request, CancellationToken ct)
        {
            var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
            if (location is null)
            {
                return Results.NotFound();
            }

            var paths = request.Paths!;
            if (paths.Count != location.PhotoPaths.Count || !paths.Order(StringComparer.Ordinal).SequenceEqual(location.PhotoPaths.Order(StringComparer.Ordinal)))
            {
                return ApiProblems.Validation([new FieldError("paths", "mismatch", "Список фото змінився — оновіть сторінку")]);
            }

            location.PhotoPaths = [.. paths];
            await db.SaveChangesAsync(ct);
            return Results.Ok(await AdminLocationDto.LoadAsync(db, id, ct));
        }
    }
}
