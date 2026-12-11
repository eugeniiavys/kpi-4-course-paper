using CityScript.Api.Common.Geo;

namespace CityScript.Api.Infrastructure.Routing;

/// <summary>
/// Фолбек без OSRM (NFR-19): відстань по прямій × 1.3 (вулиці не прямі), швидкість 4.5 км/год.
/// Результат позначається як орієнтовний.
/// </summary>
public static class StraightLineRouting
{
    public const double DetourFactor = 1.3;

    public const double WalkSpeedKmh = 4.5;

    /// <summary>Матриця по прямій.</summary>
    public static RouteMatrix Table(IReadOnlyList<GeoPoint> points)
    {
        var n = points.Count;
        var seconds = new double[n, n];
        var meters = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                (seconds[i, j], meters[i, j]) = Leg(points[i], points[j]);
            }
        }

        return new RouteMatrix(seconds, meters, IsApproximate: true);
    }

    /// <summary>Маршрут ламаною через точки.</summary>
    public static RoutePath Route(IReadOnlyList<GeoPoint> points)
    {
        var legs = new List<RouteLeg>();
        for (var k = 0; k + 1 < points.Count; k++)
        {
            var (s, m) = Leg(points[k], points[k + 1]);
            legs.Add(new RouteLeg(s, m));
        }

        return new RoutePath(legs, points.Select(p => new[] { p.Lng, p.Lat }).ToList(), IsApproximate: true);
    }

    private static (double Seconds, double Meters) Leg(GeoPoint from, GeoPoint to)
    {
        var meters = from.DistanceMeters(to) * DetourFactor;
        return (meters / (WalkSpeedKmh * 1000 / 3600), meters);
    }
}
