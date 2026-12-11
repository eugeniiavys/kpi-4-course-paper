using System.Text.Json;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure.Routing;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Перерахунок часової лінії після зміни точок: OSRM <c>route</c>, час прибуття, підсумки, polyline.</summary>
public sealed class TimelineCalculator(IRoutingClient routing, ILogger<TimelineCalculator> logger)
{
    /// <summary>Координати точки: локація або майданчик події.</summary>
    public static GeoPoint PointOf(ScenarioPoint p)
    {
        var point = p.Location?.Point ?? p.Event?.Venue?.Point
            ?? throw new InvalidOperationException("Точку сценарію не завантажено разом з місцем");
        return new GeoPoint(point.Y, point.X);
    }

    /// <summary>
    /// Оновлює час прибуття, переходи, підсумки й маршрут. Подія починається у свій час: якщо прийти
    /// раніше — чекаємо, якщо пізніше — час прибуття лишається фактичним.
    /// </summary>
    public async Task RecalculateAsync(Scenario s, CancellationToken ct)
    {
        var points = s.Points.OrderBy(p => p.Position).ToList();
        var coordinates = new List<GeoPoint> { new(s.StartPoint.Y, s.StartPoint.X) };
        coordinates.AddRange(points.Select(PointOf));

        RoutePath path;
        try
        {
            path = await routing.RouteAsync(coordinates, ct);
        }
        catch (RoutingException ex)
        {
            logger.LogWarning("OSRM route недоступний, лінія по прямій: {reason}", ex.Message);
            path = StraightLineRouting.Route(coordinates);
        }

        var time = DateTime.SpecifyKind(s.StartAt, DateTimeKind.Utc);
        for (var k = 0; k < points.Count; k++)
        {
            var p = points[k];
            var arrive = time.AddSeconds(path.Legs[k].Seconds);
            var start = p.IsFixedTime && p.Event is { } e && e.StartsAt > arrive ? DateTime.SpecifyKind(e.StartsAt, DateTimeKind.Utc) : arrive;
            p.ArriveAt = start;
            p.WalkMinutesFromPrev = (int)Math.Round(path.Legs[k].Seconds / 60);
            p.WalkMetersFromPrev = (int)Math.Round(path.Legs[k].Meters);
            time = start.AddMinutes(p.StayMinutes);
        }

        s.TotalMinutes = (int)Math.Round((time - DateTime.SpecifyKind(s.StartAt, DateTimeKind.Utc)).TotalMinutes);
        s.TotalCostUah = points.Sum(p => p.EstCostUah);
        s.RoutingIsApproximate = path.IsApproximate;
        var polyline = JsonSerializer.Serialize(GeoJsonLine.From(path.Coordinates), ScenarioJson.Options);
        if (s.Route is null)
        {
            s.Route = new ScenarioRoute { ScenarioId = s.Id, Polyline = polyline };
        }
        else
        {
            s.Route.Polyline = polyline;
        }
    }
}
