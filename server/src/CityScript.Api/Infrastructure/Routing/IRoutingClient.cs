using CityScript.Api.Common.Geo;

namespace CityScript.Api.Infrastructure.Routing;

/// <summary>Піша маршрутизація (OSRM, профіль foot). У тестах — фейк.</summary>
public interface IRoutingClient
{
    /// <summary>Матриця часу й відстаней між усіма точками (OSRM <c>table</c>).</summary>
    Task<RouteMatrix> TableAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct);

    /// <summary>Маршрут через точки по порядку (OSRM <c>route</c>): відрізки й геометрія.</summary>
    Task<RoutePath> RouteAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct);
}

/// <summary>Матриця: <c>Seconds[i, j]</c> і <c>Meters[i, j]</c> — шлях з точки i в точку j.</summary>
public sealed record RouteMatrix(double[,] Seconds, double[,] Meters, bool IsApproximate);

/// <summary>Маршрут: відрізок k веде з точки k у точку k + 1; геометрія — [lng, lat].</summary>
public sealed record RoutePath(IReadOnlyList<RouteLeg> Legs, IReadOnlyList<double[]> Coordinates, bool IsApproximate);

/// <summary>Один відрізок маршруту.</summary>
public sealed record RouteLeg(double Seconds, double Meters);

/// <summary>Маршрутизація недоступна — викликач переходить на <see cref="StraightLineRouting"/>.</summary>
public sealed class RoutingException(string message, Exception? inner = null) : Exception(message, inner);
