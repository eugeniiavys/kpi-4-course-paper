namespace CityScript.Api.Common.Geo;

/// <summary>Точка WGS 84 у звичному порядку (широта, довгота).</summary>
public readonly record struct GeoPoint(double Lat, double Lng)
{
    /// <summary>Відстань по великому колу (гаверсинус), м.</summary>
    public double DistanceMeters(GeoPoint other)
    {
        const double earthRadius = 6_371_000;
        var dLat = double.DegreesToRadians(other.Lat - Lat);
        var dLng = double.DegreesToRadians(other.Lng - Lng);
        var a = Math.Pow(Math.Sin(dLat / 2), 2)
                + Math.Cos(double.DegreesToRadians(Lat)) * Math.Cos(double.DegreesToRadians(other.Lat))
                * Math.Pow(Math.Sin(dLng / 2), 2);
        return 2 * earthRadius * Math.Asin(Math.Sqrt(a));
    }
}
