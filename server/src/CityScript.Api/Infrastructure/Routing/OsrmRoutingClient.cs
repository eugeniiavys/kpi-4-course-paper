using System.Globalization;
using System.Text.Json;
using CityScript.Api.Common.Geo;

namespace CityScript.Api.Infrastructure.Routing;

/// <summary>OSRM (<c>osrm-routed</c>, профіль foot). Будь-яка помилка → <see cref="RoutingException"/>.</summary>
public sealed class OsrmRoutingClient(IHttpClientFactory httpClientFactory) : IRoutingClient
{
    public const string HttpClientName = "osrm";

    // Недосяжна пара в OSRM повертає null — вважаємо її «дуже далекою», щоб генератор її відкинув.
    private const double Unreachable = 1e9;

    /// <inheritdoc />
    public async Task<RouteMatrix> TableAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
    {
        using var json = await GetAsync($"table/v1/foot/{Coordinates(points)}?annotations=duration,distance", ct);
        var root = json.RootElement;
        var n = points.Count;
        var seconds = new double[n, n];
        var meters = new double[n, n];
        var durations = root.GetProperty("durations");
        var distances = root.GetProperty("distances");
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                seconds[i, j] = ReadOrUnreachable(durations[i][j]);
                meters[i, j] = ReadOrUnreachable(distances[i][j]);
            }
        }

        return new RouteMatrix(seconds, meters, IsApproximate: false);
    }

    /// <inheritdoc />
    public async Task<RoutePath> RouteAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
    {
        using var json = await GetAsync(
            $"route/v1/foot/{Coordinates(points)}?overview=full&geometries=geojson&steps=false", ct);
        var route = json.RootElement.GetProperty("routes")[0];
        var legs = route.GetProperty("legs").EnumerateArray()
            .Select(l => new RouteLeg(l.GetProperty("duration").GetDouble(), l.GetProperty("distance").GetDouble()))
            .ToList();
        var coordinates = route.GetProperty("geometry").GetProperty("coordinates").EnumerateArray()
            .Select(c => new[] { Math.Round(c[0].GetDouble(), 6), Math.Round(c[1].GetDouble(), 6) })
            .ToList();
        return new RoutePath(legs, coordinates, IsApproximate: false);
    }

    private async Task<JsonDocument> GetAsync(string path, CancellationToken ct)
    {
        JsonDocument json;
        try
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName).GetAsync(path, ct);
            response.EnsureSuccessStatusCode();
            json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw new RoutingException($"OSRM недоступний ({ex.GetType().Name})", ex);
        }

        if (json.RootElement.GetProperty("code").GetString() != "Ok")
        {
            json.Dispose();
            throw new RoutingException("OSRM не зміг побудувати маршрут");
        }

        return json;
    }

    // OSRM приймає «lng,lat;lng,lat…».
    private static string Coordinates(IReadOnlyList<GeoPoint> points) =>
        string.Join(';', points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Lng:F6},{p.Lat:F6}")));

    private static double ReadOrUnreachable(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number ? value.GetDouble() : Unreachable;
}
