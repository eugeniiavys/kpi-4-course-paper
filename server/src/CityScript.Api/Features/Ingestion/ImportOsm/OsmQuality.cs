using System.Text.RegularExpressions;
using CityScript.Api.Domain;

namespace CityScript.Api.Features.Ingestion.ImportOsm;

/// <summary>Чому OSM-об'єкт не імпортується (а вже імпортований — переходить у <see cref="LocationStatus.Rejected"/>).</summary>
public enum OsmRejection
{
    // disused:*, abandoned:*, was:* або access=private.
    Inactive,

    // Немає name:uk, а name — російською (ы, э, ё, ъ).
    InvalidName,

    // Заклад без wikidata/wikipedia і без свіжих (з 2023 р.) контактів — імовірно, вже не існує.
    NotAlive,
}

/// <summary>
/// Жорсткий фільтр якості OSM (spec §4.4c): в OSM лишаються закриті заклади й сквери зі старими назвами.
/// Overpass не вміє виключати ключі за маскою, тож фільтруємо тут, після відповіді.
/// </summary>
public static partial class OsmQuality
{
    /// <summary>Заклади, змінені в OSM раніше, вважаються неперевіреними, якщо немає wikidata/wikipedia.</summary>
    public static readonly DateTime FreshSince = new(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public const int MinContactGroups = 2;

    private static readonly string[] LifecyclePrefixes = ["disused:", "abandoned:", "was:"];

    private static readonly string[][] ContactGroups =
    [
        ["website", "contact:website", "contact:instagram"],
        ["opening_hours"],
        ["phone", "contact:phone"],
        ["addr:street"],
    ];

    /// <summary>Причина відмови або null, якщо об'єкт проходить усі фільтри.</summary>
    public static OsmRejection? Check(IReadOnlyDictionary<string, string> tags, DateTime? timestamp)
    {
        if (IsInactive(tags))
        {
            return OsmRejection.Inactive;
        }

        if (PickName(tags) is null)
        {
            return OsmRejection.InvalidName;
        }

        return IsAlive(tags, timestamp) ? null : OsmRejection.NotAlive;
    }

    /// <summary>Об'єкт закритий або приватний.</summary>
    public static bool IsInactive(IReadOnlyDictionary<string, string> tags) =>
        tags.Keys.Any(k => LifecyclePrefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal)))
        || Get(tags, "access") == "private";

    /// <summary><c>name:uk</c>; інакше <c>name</c>, якщо в ньому немає суто російських літер; інакше null.</summary>
    public static string? PickName(IReadOnlyDictionary<string, string> tags) =>
        Get(tags, "name:uk") ?? (Get(tags, "name") is { } name && !RussianLetters().IsMatch(name) ? name : null);

    /// <summary>
    /// Парки, пам'ятки й музеї існують роками — для них досить назви. Решта (заклади, бари, галереї тощо) —
    /// з wikidata/wikipedia або змінені з 2023 р. і з ≥ 2 групами контактів.
    /// </summary>
    public static bool IsAlive(IReadOnlyDictionary<string, string> tags, DateTime? timestamp) =>
        NeedsOnlyName(tags)
        || HasWiki(tags)
        || (timestamp >= FreshSince && Completeness(tags) >= MinContactGroups);

    /// <summary>Скільки з 4 груп заповнено: сайт/Instagram, години, телефон, вулиця.</summary>
    public static short Completeness(IReadOnlyDictionary<string, string> tags) =>
        (short)ContactGroups.Count(group => group.Any(k => Get(tags, k) is not null));

    /// <summary>OSM-об'єкт з wikidata публікується одразу, решта — чекає перевірки через Serper.</summary>
    public static LocationStatus InitialStatus(IReadOnlyDictionary<string, string> tags) =>
        Get(tags, "wikidata") is not null ? LocationStatus.Published : LocationStatus.Pending;

    private static bool NeedsOnlyName(IReadOnlyDictionary<string, string> tags) =>
        Get(tags, "leisure") == "park" || Get(tags, "historic") is not null || Get(tags, "tourism") == "museum";

    private static bool HasWiki(IReadOnlyDictionary<string, string> tags) =>
        Get(tags, "wikidata") is not null || Get(tags, "wikipedia") is not null;

    private static string? Get(IReadOnlyDictionary<string, string> tags, string key) =>
        tags.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    [GeneratedRegex("[ыэёъЫЭЁЪ]")]
    private static partial Regex RussianLetters();
}
