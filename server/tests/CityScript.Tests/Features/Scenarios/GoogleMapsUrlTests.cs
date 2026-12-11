using CityScript.Api.Common.Geo;
using CityScript.Api.Features.Scenarios.Shared;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Посилання на маршрут у Google Maps (U-13).</summary>
public sealed class GoogleMapsUrlTests
{
    [Fact]
    public void Build_StartIsOrigin_LastIsDestination_RestAreWaypointsInOrder()
    {
        var url = GoogleMapsUrl.Build(new GeoPoint(50.45, 30.52),
            [new GeoPoint(50.4501, 30.5234), new GeoPoint(50.46, 30.51), new GeoPoint(50.47123456, 30.5)]);

        Assert.Equal("https://www.google.com/maps/dir/?api=1&origin=50.45,30.52&destination=50.471235,30.5"
                     + "&waypoints=50.4501,30.5234%7C50.46,30.51&travelmode=walking", url);
    }

    [Fact]
    public void Build_SinglePoint_HasNoWaypoints()
    {
        var url = GoogleMapsUrl.Build(new GeoPoint(50.45, 30.52), [new GeoPoint(50.46, 30.51)]);

        Assert.DoesNotContain("waypoints", url);
        Assert.EndsWith("destination=50.46,30.51&travelmode=walking", url);
    }
}
