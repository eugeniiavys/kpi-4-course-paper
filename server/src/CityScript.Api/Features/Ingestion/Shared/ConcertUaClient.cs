using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>Подія з розмітки JSON-LD <c>schema.org/Event</c> квиткового сайту.</summary>
public sealed record TicketEvent(
    string Url,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    string? VenueName,
    string? Address,
    string? Locality,
    int? PriceMin,
    string? ImageUrl,
    bool IsOnline,
    string? Status);

/// <summary>
/// Парсер Concert.ua (spec §4.5): лише JSON-LD <c>@type: *Event</c> зі сторінок каталогу Києва,
/// без HTML-фолбеку; пауза ≥ 1 с між сторінками. Сторінки без JSON-LD просто нічого не дають.
/// </summary>
public sealed partial class ConcertUaClient(IHttpClientFactory httpClientFactory, IngestionOptions options)
{
    /// <summary>Завантажує сторінки каталогу <c>{catalogUrl}?page=N</c>; зупиняється на першій порожній.</summary>
    public async Task<List<TicketEvent>> FetchAsync(string catalogUrl, int maxPages, CancellationToken ct)
    {
        var http = httpClientFactory.CreateClient(TelegramChannelClient.HttpClientName);
        var events = new Dictionary<string, TicketEvent>();
        for (var page = 1; page <= maxPages; page++)
        {
            if (page > 1)
            {
                await Task.Delay(options.RequestDelay, ct);
            }

            string html;
            try
            {
                html = await http.GetStringAsync(page == 1 ? catalogUrl : $"{catalogUrl}?page={page}", ct);
            }
            catch (HttpRequestException) when (page > 1)
            {
                break; // перша сторінка обовʼязкова, наступні — скільки вдалося
            }

            var batch = ParseJsonLd(html);
            var added = batch.Count(e => events.TryAdd(Key(e), e));
            if (added == 0)
            {
                break;
            }
        }

        return events.Values.ToList();
    }

    /// <summary>Ключ ідемпотентності: URL події + час початку (одна сторінка може мати кілька показів).</summary>
    public static string Key(TicketEvent e) =>
        $"{e.Url}|{e.StartsAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)}";

    /// <summary>Витягує всі обʼєкти <c>*Event</c> з блоків <c>application/ld+json</c>.</summary>
    public static List<TicketEvent> ParseJsonLd(string html)
    {
        var result = new List<TicketEvent>();
        foreach (Match m in JsonLdBlock().Matches(html))
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(m.Groups[1].Value);
            }
            catch (JsonException)
            {
                continue;
            }

            using (doc)
            {
                foreach (var item in Flatten(doc.RootElement))
                {
                    if (ToEvent(item) is { } e)
                    {
                        result.Add(e);
                    }
                }
            }
        }

        return result;
    }

    private static IEnumerable<JsonElement> Flatten(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var x in root.EnumerateArray())
            {
                yield return x;
            }
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
            {
                foreach (var x in graph.EnumerateArray())
                {
                    yield return x;
                }
            }
            else
            {
                yield return root;
            }
        }
    }

    private static TicketEvent? ToEvent(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || Str(e, "@type") is not { } type || !type.EndsWith("Event", StringComparison.Ordinal)
            || Str(e, "name") is not { } name || Str(e, "url") is not { } url
            || !DateTimeOffset.TryParse(Str(e, "startDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
        {
            return null;
        }

        DateTimeOffset? end = DateTimeOffset.TryParse(Str(e, "endDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedEnd)
            ? parsedEnd
            : null;

        string? venue = null, address = null, locality = null;
        if (e.TryGetProperty("location", out var loc) && loc.ValueKind == JsonValueKind.Object)
        {
            venue = Str(loc, "name");
            if (loc.TryGetProperty("address", out var addr))
            {
                if (addr.ValueKind == JsonValueKind.Object)
                {
                    address = Str(addr, "streetAddress");
                    locality = Str(addr, "addressLocality");
                }
                else if (addr.ValueKind == JsonValueKind.String)
                {
                    address = addr.GetString();
                }
            }
        }

        int? price = null;
        if (e.TryGetProperty("offers", out var offers))
        {
            var offer = offers.ValueKind == JsonValueKind.Array && offers.GetArrayLength() > 0 ? offers[0] : offers;
            if (offer.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in new[] { "lowPrice", "price" })
                {
                    if (offer.TryGetProperty(field, out var p)
                        && (p.ValueKind == JsonValueKind.Number ? p.TryGetDecimal(out var d)
                            : decimal.TryParse(p.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out d)))
                    {
                        price = (int)Math.Round(d);
                        break;
                    }
                }
            }
        }

        var image = e.TryGetProperty("image", out var img)
            ? img.ValueKind switch
            {
                JsonValueKind.String => img.GetString(),
                JsonValueKind.Array when img.GetArrayLength() > 0 && img[0].ValueKind == JsonValueKind.String => img[0].GetString(),
                _ => null,
            }
            : null;
        var online = Str(e, "eventAttendanceMode")?.Contains("Online", StringComparison.OrdinalIgnoreCase) == true;

        return new TicketEvent(url, name.Trim(), start, end > start ? end : null, Blank(venue), Blank(address), Blank(locality),
            price, image, online, Str(e, "eventStatus"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [GeneratedRegex("<script[^>]*application/ld\\+json[^>]*>(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex JsonLdBlock();
}
