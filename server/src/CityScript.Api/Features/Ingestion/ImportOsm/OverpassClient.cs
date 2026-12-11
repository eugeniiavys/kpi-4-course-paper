using System.Text.Json;
using System.Text.Json.Serialization;

namespace CityScript.Api.Features.Ingestion.ImportOsm;

/// <summary>
/// Запити до Overpass API (S-01): три менші запити за групами категорій замість одного великого
/// (spec §4.4), відповіді кешуються в <c>data/overpass/*.json</c>. З <c>Overpass:UseCache=true</c>
/// імпорт читає кеш без мережі.
/// </summary>
public sealed class OverpassClient(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<OverpassClient> logger)
{
    public const string HttpClientName = "overpass";

    public const long KyivAreaId = 3600421866; // 3 600 000 000 + relation 421866

    public static readonly IReadOnlyDictionary<string, string> Groups = new Dictionary<string, string>
    {
        ["culture_history"] = """
            nwr["tourism"~"^(museum|gallery|attraction|viewpoint|artwork)$"]["name"](area.k);
            nwr["historic"]["name"]["memorial"!="plaque"](area.k);
            """,
        ["food_nightlife"] = """
            nwr["amenity"~"^(cafe|restaurant|bar|pub|theatre|cinema|arts_centre|nightclub|karaoke_box|ice_cream)$"]["name"](area.k);
            nwr["leisure"~"^(bowling_alley|escape_game)$"]["name"](area.k);
            """,
        ["nature"] = """
            nwr["leisure"~"^(park|garden)$"]["name"](area.k);
            nwr["natural"~"^(peak|cliff|beach|spring|cave_entrance|rock)$"]["name"](area.k);
            """,
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Завантажує (або читає з кешу) усі групи й повертає елементи OSM.</summary>
    public async Task<IReadOnlyList<OsmElement>> FetchAllAsync(CancellationToken ct)
    {
        var useCache = configuration.GetValue("Overpass:UseCache", false);
        var cacheDir = Path.Combine(environment.ContentRootPath, configuration["Overpass:CacheDir"] ?? "data/overpass");
        Directory.CreateDirectory(cacheDir);

        var all = new List<OsmElement>();
        foreach (var (group, body) in Groups)
        {
            var cacheFile = Path.Combine(cacheDir, group + ".json");
            string json;
            if (useCache && File.Exists(cacheFile))
            {
                logger.LogInformation("Overpass: група {group} — з кешу", group);
                json = await File.ReadAllTextAsync(cacheFile, ct);
            }
            else
            {
                logger.LogInformation("Overpass: запит групи {group}", group);
                json = await QueryAsync(body, ct);
                await File.WriteAllTextAsync(cacheFile, json, ct);
            }

            var response = JsonSerializer.Deserialize<OverpassResponse>(json, JsonOptions)
                ?? throw new InvalidOperationException($"Порожня відповідь Overpass для групи {group}");
            logger.LogInformation("Overpass: група {group} — {count} елементів", group, response.Elements.Count);
            all.AddRange(response.Elements);
        }

        return all;
    }

    private async Task<string> QueryAsync(string body, CancellationToken ct)
    {
        var query = $"[out:json][timeout:180];\narea({KyivAreaId})->.k;\n(\n{body});\nout center meta;";
        var client = httpClientFactory.CreateClient(HttpClientName);
        var baseUrl = configuration["Overpass:BaseUrl"] ?? "https://overpass-api.de/api/interpreter";

        using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", query)]);
        using var response = await client.PostAsync(baseUrl, content, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    private sealed record OverpassResponse(List<OsmElement> Elements);
}

/// <summary>Елемент відповіді Overpass (<c>out center meta</c>: теги + час останньої зміни).</summary>
/// <param name="Lat">Широта (для node).</param>
/// <param name="Lon">Довгота (для node).</param>
/// <param name="Center">Центр (для way/relation).</param>
public sealed record OsmElement(
    string Type,
    long Id,
    double? Lat,
    double? Lon,
    OsmCenter? Center,
    Dictionary<string, string>? Tags,
    DateTime? Timestamp = null)
{
    [JsonIgnore]
    public double? PointLat => Lat ?? Center?.Lat;

    [JsonIgnore]
    public double? PointLng => Lon ?? Center?.Lon;
}

/// <summary>Центр way/relation.</summary>
public sealed record OsmCenter(double Lat, double Lon);
