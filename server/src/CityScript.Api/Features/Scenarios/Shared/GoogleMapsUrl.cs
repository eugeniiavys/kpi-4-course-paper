using System.Globalization;
using CityScript.Api.Common.Geo;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>
/// Посилання на піший маршрут у Google Maps (U-13, C-08): старт — origin, остання точка — destination,
/// решта — waypoints у порядку проходження.
/// </summary>
public static class GoogleMapsUrl
{
    /// <summary>URL виду <c>https://www.google.com/maps/dir/?api=1&amp;origin=…&amp;destination=…&amp;waypoints=…%7C…&amp;travelmode=walking</c>.</summary>
    public static string Build(GeoPoint start, IReadOnlyList<GeoPoint> points)
    {
        if (points.Count == 0)
        {
            throw new ArgumentException("Сценарій без точок", nameof(points));
        }

        var url = $"https://www.google.com/maps/dir/?api=1&origin={Format(start)}&destination={Format(points[^1])}";
        if (points.Count > 1)
        {
            url += "&waypoints=" + string.Join("%7C", points.Take(points.Count - 1).Select(Format));
        }

        return url + "&travelmode=walking";
    }

    // Google очікує «широта,довгота»; кома між ними — дозволений символ query-рядка.
    private static string Format(GeoPoint p) =>
        string.Create(CultureInfo.InvariantCulture, $"{p.Lat:0.######},{p.Lng:0.######}");
}
