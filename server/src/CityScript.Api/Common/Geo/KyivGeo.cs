using NetTopologySuite.Geometries;

namespace CityScript.Api.Common.Geo;

/// <summary>
/// Межі Києва й побудова точок. <b>Порядок координат у NetTopologySuite: спочатку довгота, потім широта.</b>
/// </summary>
public static class KyivGeo
{
    public const double MinLat = 50.21;

    public const double MaxLat = 50.59;

    public const double MinLng = 30.24;

    public const double MaxLng = 30.83;

    public const int Srid = 4326;

    /// <summary>Чи лежить точка в bbox Києва (точна перевірка — полігон районів у БД).</summary>
    public static bool IsInBounds(double lat, double lng) =>
        lat is >= MinLat and <= MaxLat && lng is >= MinLng and <= MaxLng;

    /// <summary>Створює точку WGS 84. Аргументи — широта й довгота, у <see cref="Point"/> вони йдуть як (lng, lat).</summary>
    public static Point CreatePoint(double lat, double lng) => new(lng, lat) { SRID = Srid };
}
