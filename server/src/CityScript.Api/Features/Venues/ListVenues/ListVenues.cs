using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Venues.ListVenues;

/// <summary>
/// Зріз «Довідник майданчиків» (UI-15, A-26): <c>GET /api/admin/venues?query=</c> — локації з <c>is_venue = true</c>
/// та їхні альтернативні назви; пошук за назвою або аліасом.
/// </summary>
public sealed class ListVenues : IFeatureEndpoint
{
    public const int Limit = 200;

    public sealed record Alias(Guid Id, string Value);

    public sealed record Item(Guid Id, string Name, string CategoryName, string? Address, LocationStatus Status, List<Alias> Aliases);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/venues", (string? query, Handler handler, CancellationToken ct) => handler.HandleAsync(query, ct))
            .RequireAdmin()
            .WithName("ListVenues")
            .WithTags("Admin")
            .WithSummary("Майданчики з альтернативними назвами")
            .Produces<List<Item>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Читає довідник.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Майданчики за алфавітом.</summary>
        public async Task<List<Item>> HandleAsync(string? query, CancellationToken ct)
        {
            var q = query?.Trim();
            var pattern = $"%{q}%";
            return await db.Locations.AsNoTracking()
                .Where(l => l.IsVenue)
                .Where(l => string.IsNullOrEmpty(q) || EF.Functions.ILike(l.Name, pattern)
                            || l.Aliases.Any(a => EF.Functions.ILike(a.Alias, pattern)))
                .OrderBy(l => l.Name)
                .Take(Limit)
                .Select(l => new Item(l.Id, l.Name, l.Category!.NameUk, l.Address, l.Status,
                    l.Aliases.OrderBy(a => a.Alias).Select(a => new Alias(a.Id, a.Alias)).ToList()))
                .ToListAsync(ct);
        }
    }
}
