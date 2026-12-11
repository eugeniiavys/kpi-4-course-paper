using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.Shared;

/// <summary>Фото локації в адмінці: відносний шлях у <c>uploads/</c> і URL для показу.</summary>
public sealed record AdminPhotoDto(string Path, string Url);

/// <summary>Повна картка локації для форми редагування (A-09) — будь-якого статусу.</summary>
public sealed record AdminLocationDto(
    Guid Id,
    string Name,
    string? Description,
    string CategoryCode,
    string DistrictCode,
    string DistrictName,
    string? Address,
    double Lat,
    double Lng,
    string? OpeningHours,
    short PriceLevel,
    int? AvgCheckUah,
    int VisitMinutes,
    IReadOnlyList<string> Tags,
    IReadOnlyList<AdminPhotoDto> Photos,
    bool IsVenue,
    LocationStatus Status,
    LocationSource Source,
    string? SourceUrl)
{
    /// <summary>Читає локацію з тегами й районом; null — немає такої.</summary>
    public static async Task<AdminLocationDto?> LoadAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var l = await db.Locations.AsNoTracking().Include(x => x.District).Include(x => x.Tags)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        return l is null ? null : From(l);
    }

    /// <summary>Мапить сутність (з підвантаженими <c>District</c> і <c>Tags</c>).</summary>
    public static AdminLocationDto From(Location l) => new(
        l.Id, l.Name, l.Description, l.CategoryCode, l.DistrictCode, l.District?.NameUk ?? l.DistrictCode, l.Address,
        l.Point.Y, l.Point.X, l.OpeningHours, l.PriceLevel, l.AvgCheckUah, l.VisitMinutes,
        l.Tags.OrderBy(t => t.TagCode).Select(t => t.TagCode).ToList(),
        l.PhotoPaths.Select(p => new AdminPhotoDto(p, "/uploads/" + p)).ToList(),
        l.IsVenue, l.Status, l.Source, l.SourceUrl);
}
