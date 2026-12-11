using System.Text;
using CityScript.Api.Common.Places;

namespace CityScript.Api.Features.Ingestion.ImportOsm;

/// <summary>Поля локації, отримані з тегів OSM.</summary>
public sealed record OsmPlace(
    string CategoryCode,
    string Name,
    string? Address,
    string? OpeningHours,
    string? Description,
    string? Website,
    string? CommonsImage,
    string Hint);

/// <summary>Мапінг тегів OSM → категорія та поля локації (spec §3, §4.4).</summary>
public static class OsmMapper
{
    // Теги, що допомагають LLM визначити атмосферу (requirements, питання 2).
    private static readonly string[] HintKeys =
    [
        "amenity", "tourism", "historic", "leisure", "natural", "cuisine", "heritage", "memorial",
        "artwork_type", "museum", "outdoor_seating", "building:architecture", "start_date",
    ];

    /// <summary>
    /// Перетворює теги на поля локації. Повертає null, якщо немає назви або тег не відповідає жодній категорії.
    /// </summary>
    public static OsmPlace? Map(IReadOnlyDictionary<string, string>? tags)
    {
        if (tags is null)
        {
            return null;
        }

        var name = OsmQuality.PickName(tags);
        var category = MapCategory(tags);
        if (name is null || category is null)
        {
            return null;
        }

        var street = Get(tags, "addr:street");
        var house = Get(tags, "addr:housenumber");
        var address = street is null ? null : house is null ? street : $"{street}, {house}";

        var hint = string.Join("; ", HintKeys.Where(tags.ContainsKey).Select(k => $"{k}={tags[k]}"));

        return new OsmPlace(
            category,
            Truncate(name, 300)!,
            Truncate(address, 300),
            Truncate(Get(tags, "opening_hours"), 500),
            Get(tags, "description:uk") ?? Get(tags, "description"),
            Truncate(Get(tags, "website") ?? Get(tags, "contact:website") ?? InstagramOf(tags), 1000),
            ParseCommonsImage(Get(tags, "wikimedia_commons"), Get(tags, "image")),
            hint);
    }

    // Instagram — лише якщо сайту немає; голий нікнейм перетворюється на повний URL (LocationLinks розпізнає його за хостом).
    private static string? InstagramOf(IReadOnlyDictionary<string, string> tags)
    {
        var raw = Get(tags, "contact:instagram") ?? Get(tags, "instagram");
        return raw is null ? null
            : LocationLinks.NormalizeInstagram(raw.Contains("instagram.com", StringComparison.OrdinalIgnoreCase) ? raw : "@" + raw.TrimStart('@'));
    }

    /// <summary>Категорія за тегами; порядок перевірки — від найконкретнішого тегу.</summary>
    public static string? MapCategory(IReadOnlyDictionary<string, string> tags)
    {
        switch (Get(tags, "amenity"))
        {
            case "cafe": return "cafe";
            case "restaurant": return "restaurant";
            case "ice_cream": return "ice_cream";
            case "bar": return "bar";
            case "pub": return "pub";
            case "nightclub": return "nightclub";
            case "karaoke_box": return "karaoke";
            case "cinema": return "cinema";
            case "theatre": return "theatre";
            case "arts_centre": return "arts_centre";
        }

        switch (Get(tags, "leisure"))
        {
            case "bowling_alley": return "bowling";
            case "escape_game": return "escape_game";
            // Сади й сквери — та сама категорія, що й парки: інакше фільтр дублів (§4.4b) не бачить
            // OSM-«сад» поруч із кураторським «парком» (напр. ботанічний сад).
            case "park" or "garden": return "park";
        }

        switch (Get(tags, "tourism"))
        {
            case "museum": return "museum";
            case "gallery": return "gallery";
            case "viewpoint": return "viewpoint";
            case "artwork": return "artwork";
            case "attraction":
                // Атракція з ознаками спадщини — історична пам'ятка, інакше — архітектура (spec §3).
                return tags.ContainsKey("heritage") || tags.ContainsKey("historic") ? "landmark" : "attraction";
        }

        var historic = Get(tags, "historic");
        if (historic is not null)
        {
            return historic switch
            {
                "monument" or "memorial" => "monument",
                "building" or "manor" or "castle" => "architecture",
                _ => "landmark",
            };
        }

        return Get(tags, "natural") is not null ? "nature" : null;
    }

    /// <summary>
    /// Ім'я файлу Commons з <c>wikimedia_commons</c> (<c>File:X.jpg</c>) або з <c>image</c>, якщо це посилання на Commons.
    /// Категорії Commons і сторонні сайти ігноруються (ліцензія невідома). Wikidata не використовуємо.
    /// </summary>
    public static string? ParseCommonsImage(string? wikimediaCommons, string? image)
    {
        if (wikimediaCommons is not null && wikimediaCommons.StartsWith("File:", StringComparison.OrdinalIgnoreCase))
        {
            return Truncate(wikimediaCommons["File:".Length..].Trim(), 500);
        }

        if (image is null)
        {
            return null;
        }

        const string wikiFile = "commons.wikimedia.org/wiki/File:";
        var index = image.IndexOf(wikiFile, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            return Truncate(Uri.UnescapeDataString(image[(index + wikiFile.Length)..]).Replace('_', ' '), 500);
        }

        if (image.Contains("upload.wikimedia.org/wikipedia/commons/", StringComparison.OrdinalIgnoreCase))
        {
            var file = image.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
            return Truncate(Uri.UnescapeDataString(file).Replace('_', ' '), 500);
        }

        return image.StartsWith("File:", StringComparison.OrdinalIgnoreCase) ? Truncate(image[5..].Trim(), 500) : null;
    }

    private static string? Get(IReadOnlyDictionary<string, string> tags, string key) =>
        tags.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : new StringBuilder(value, 0, max, max).ToString();
}
