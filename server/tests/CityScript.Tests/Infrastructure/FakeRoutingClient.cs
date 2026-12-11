using CityScript.Api.Common.Geo;
using CityScript.Api.Infrastructure.Routing;

namespace CityScript.Tests.Infrastructure;

/// <summary>Фейковий OSRM: відповідає «по прямій», але як точний маршрут; або завжди недоступний.</summary>
public sealed class FakeRoutingClient(bool available = true) : IRoutingClient
{
    public int Calls { get; private set; }

    /// <inheritdoc />
    public Task<RouteMatrix> TableAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
    {
        Calls++;
        return available
            ? Task.FromResult(StraightLineRouting.Table(points) with { IsApproximate = false })
            : Task.FromException<RouteMatrix>(new RoutingException("OSRM недоступний (тест)"));
    }

    /// <inheritdoc />
    public Task<RoutePath> RouteAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
    {
        Calls++;
        return available
            ? Task.FromResult(StraightLineRouting.Route(points) with { IsApproximate = false })
            : Task.FromException<RoutePath>(new RoutingException("OSRM недоступний (тест)"));
    }
}
