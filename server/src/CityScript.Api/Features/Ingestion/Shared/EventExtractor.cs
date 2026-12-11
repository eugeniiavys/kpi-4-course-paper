using System.Globalization;
using System.Text;
using System.Text.Json;
using CityScript.Api.Common.Time;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure.Llm;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Розбір поста Telegram-каналу через Claude Haiku (structured output, spec §4.5): чи це анонс офлайн-події
/// в Києві, причина відсіву й масив подій (0..N — дайджести й анонси з кількома показами).
/// Також пакетне тегування подій квиткового сайту (інтерес + атмосфера, 20 на запит).
/// </summary>
public sealed class EventExtractor(ILlmClient llm)
{
    public const int TagBatchSize = 20;

    public const int MaxEventsPerPost = 12;

    public static readonly string[] SkipReasons = ["ad", "not_event", "online_only", "other_city", "past_recap", "no_date"];

    /// <summary>Відповідь LLM на один пост.</summary>
    public sealed record PostAnalysis(bool IsRelevant, string? SkipReason, List<ExtractedEvent> Events, int RawEventCount);

    /// <summary>Тег і інтерес події квиткового сайту.</summary>
    public sealed record EventTags(string? InterestCode, List<string> AtmosphereTags);

    /// <summary>Розбирає пост. Дати моделі — київський місцевий час, тут переводяться в UTC.</summary>
    /// <exception cref="LlmException">LLM недоступний або відповів некоректно.</exception>
    public async Task<PostAnalysis> AnalyzePostAsync(
        string text, DateTime? postedAtUtc, bool hasImage, IReadOnlyCollection<string> tagCodes, CancellationToken ct)
    {
        var user = new StringBuilder();
        var postedLocal = KyivTime.ToLocal(postedAtUtc ?? DateTime.UtcNow);
        user.Append("Post published: ").AppendLine(postedLocal.ToString("yyyy-MM-dd (dddd) HH:mm", CultureInfo.InvariantCulture));
        user.Append("Today in Kyiv: ").AppendLine(KyivTime.ToLocal(DateTime.UtcNow).ToString("yyyy-MM-dd (dddd)", CultureInfo.InvariantCulture));
        user.Append("Has image: ").AppendLine(hasImage ? "yes" : "no");
        user.AppendLine("Post text:").AppendLine("<<<").AppendLine(text).AppendLine(">>>");

        var json = await llm.CompleteJsonAsync(
            new LlmJsonRequest(PostSystemPrompt(tagCodes), user.ToString(), PostSchema(tagCodes), MaxTokens: 4000), ct);
        return ParsePostAnalysis(json, tagCodes);
    }

    /// <summary>Розбирає JSON-відповідь моделі; некоректні події (без назви чи дати) відкидаються.</summary>
    public static PostAnalysis ParsePostAnalysis(JsonElement json, IReadOnlyCollection<string> tagCodes)
    {
        var relevant = json.TryGetProperty("isRelevant", out var r) && r.ValueKind == JsonValueKind.True;
        var reason = json.TryGetProperty("skipReason", out var s) && s.ValueKind == JsonValueKind.String
            && SkipReasons.Contains(s.GetString()) ? s.GetString() : null;

        var events = new List<ExtractedEvent>();
        var rawCount = 0;
        if (json.TryGetProperty("events", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray().Take(MaxEventsPerPost))
            {
                rawCount++;
                var title = Str(item, "title");
                var start = LocalToUtc(Str(item, "startsAt"));
                if (string.IsNullOrWhiteSpace(title) || start is null)
                {
                    continue;
                }

                var end = LocalToUtc(Str(item, "endsAt"));
                var tags = item.TryGetProperty("atmosphereTags", out var t) && t.ValueKind == JsonValueKind.Array
                    ? t.EnumerateArray().Select(x => x.GetString() ?? "").Where(tagCodes.Contains).Distinct().ToList()
                    : [];
                int? price = item.TryGetProperty("priceMinUah", out var p) && p.ValueKind == JsonValueKind.Number
                    && p.TryGetInt32(out var pv) && pv >= 0 ? pv : null;
                var confidence = item.TryGetProperty("confidence", out var c) && c.TryGetDouble(out var cv) ? Math.Clamp(cv, 0, 1) : 0;

                events.Add(new ExtractedEvent(
                    Trim(title, 300)!, start.Value, end > start ? end : null,
                    Trim(Str(item, "venueName"), 300), Trim(Str(item, "address"), 500), price,
                    Str(item, "interestCode"), tags, confidence,
                    Str(item, "ticketUrl") is { } u && Uri.TryCreate(u, UriKind.Absolute, out _) ? Trim(u, 1000) : null,
                    null, null, Trim(Str(item, "description"), 1000)));
            }
        }

        return new PostAnalysis(relevant, reason, events, rawCount);
    }

    /// <summary>Пакетне тегування подій квиткового сайту: інтерес і теги атмосфери (20 подій на запит).</summary>
    /// <returns>Теги за індексом події; при збої LLM — порожньо (події все одно зберігаються).</returns>
    public async Task<Dictionary<int, EventTags>> TagEventsAsync(
        IReadOnlyList<TicketEvent> events, IReadOnlyCollection<string> tagCodes, CancellationToken ct)
    {
        var result = new Dictionary<int, EventTags>();
        for (var offset = 0; offset < events.Count; offset += TagBatchSize)
        {
            var batch = events.Skip(offset).Take(TagBatchSize).ToList();
            var user = new StringBuilder("Events:\n");
            for (var i = 0; i < batch.Count; i++)
            {
                user.Append(i + 1).Append(". ").Append(batch[i].Title);
                if (batch[i].VenueName is { } v)
                {
                    user.Append(" | venue: ").Append(v);
                }

                user.AppendLine();
            }

            JsonElement json;
            try
            {
                json = await llm.CompleteJsonAsync(new LlmJsonRequest(TagSystemPrompt(tagCodes), user.ToString(),
                    TagSchema(tagCodes), MaxTokens: 3000), ct);
            }
            catch (LlmException)
            {
                continue;
            }

            if (!json.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("id", out var id) && id.TryGetInt32(out var n) && n >= 1 && n <= batch.Count)
                {
                    var tags = item.TryGetProperty("atmosphereTags", out var t) && t.ValueKind == JsonValueKind.Array
                        ? t.EnumerateArray().Select(x => x.GetString() ?? "").Where(tagCodes.Contains).Distinct().ToList()
                        : [];
                    result[offset + n - 1] = new EventTags(Str(item, "interestCode"), tags);
                }
            }
        }

        return result;
    }

    /// <summary>Перетворює код інтересу від LLM на <see cref="Interest"/>.</summary>
    public static Interest? ParseInterest(string? code) =>
        Enum.TryParse<Interest>(code, ignoreCase: true, out var i) ? i : null;

    private static DateTime? LocalToUtc(string? value) =>
        DateTime.TryParseExact(value, ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? KyivTime.ToUtc(local)
            : null;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static string? Trim(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;

    private static string InterestList() => "history, culture, architecture, food, nature, nightlife";

    private static string PostSystemPrompt(IReadOnlyCollection<string> tagCodes) => $$"""
        You extract leisure events in Kyiv, Ukraine, from posts of the Telegram channel "Аффішер Києва" (posts are in Ukrainian).
        The app builds walking leisure plans, so it needs only real OFFLINE events in KYIV with a concrete date.

        Decide isRelevant and skipReason:
        - isRelevant = true only if the post announces at least one future offline event in Kyiv (concert, show, exhibition,
          festival, market, party, lecture, tour, screening, etc.) with a date. Then skipReason = null.
        - Otherwise isRelevant = false, events = [] and skipReason is one of:
          ad — advertising of goods, food, delivery, real estate, rentals, courses, tutoring, services, shops, discounts or
               promo codes, even without a #реклама hashtag (native advertising). Paid event announcements with a date and
               venue are NOT ads — they are events.
          not_event — just beautiful photos of Kyiv, weather, city news, memes, selections of places without a specific
               event and date, holiday cottages outside the city.
          online_only — online-only event or stream.
          other_city — the event is outside Kyiv (other city, Kyiv region villages, abroad).
          past_recap — photo report or recap of something that already happened.
          no_date — looks like an event but no date can be determined.

        For each event (a digest of several events → several items; one show on several dates → one item per date,
        at most {{MaxEventsPerPost}} items):
        - title: short event name in Ukrainian, without emojis.
        - startsAt / endsAt: Kyiv local time "YYYY-MM-DDTHH:mm". Resolve dates relative to the post date (e.g. "у суботу",
          "14 грудня"); pick the nearest future year. If only the date is known, use 12:00 and lower confidence to ≤ 0.6.
          For a multi-day exhibition, startsAt = the nearest day it is open (not earlier than today) and endsAt = null.
          endsAt = null if unknown.
        - venueName: the venue name exactly as written (e.g. "ATLAS", "Будинок архітектора"). Use null if the location is
          vague ("у центрі Києва", "секретна локація", "локацію повідомимо після реєстрації", just a district or street area).
        - address: street address if given, else null.
        - priceMinUah: lowest ticket price in UAH as an integer; 0 if free; null if unknown.
        - interestCode: one of {{InterestList()}} (concerts, theatre, exhibitions → culture; parties, stand-up, clubs → nightlife;
          food festivals → food; walks in parks → nature; excursions about history → history).
        - atmosphereTags: 0-3 codes from: {{string.Join(", ", tagCodes)}}.
        - confidence 0..1: how sure you are that this is a real offline event in Kyiv with correctly read title, date,
          time and venue. Lower it when any of them is guessed.
        - ticketUrl: ticket or registration URL from the text if present, else null.
        - description: one short sentence in Ukrainian, or null.
        """;

    private static string TagSystemPrompt(IReadOnlyCollection<string> tagCodes) => $"""
        You label events in Kyiv from a ticket website for a leisure-planning app.
        For every numbered event return interestCode (one of {InterestList()}; concerts, theatre, exhibitions → culture;
        parties, stand-up, quizzes → nightlife) and 0-3 atmosphereTags from: {string.Join(", ", tagCodes)}.
        Return one item per event with the same id.
        """;

    private static Dictionary<string, object> Nullable(string type) => new()
    {
        ["anyOf"] = new object[] { new Dictionary<string, object> { ["type"] = type }, new Dictionary<string, object> { ["type"] = "null" } },
    };

    private static JsonElement PostSchema(IReadOnlyCollection<string> tagCodes) => JsonSerializer.SerializeToElement(new Dictionary<string, object>
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new[] { "isRelevant", "skipReason", "events" },
        ["properties"] = new Dictionary<string, object>
        {
            ["isRelevant"] = new Dictionary<string, object> { ["type"] = "boolean" },
            ["skipReason"] = new Dictionary<string, object>
            {
                ["anyOf"] = new object[]
                {
                    new Dictionary<string, object> { ["type"] = "string", ["enum"] = SkipReasons },
                    new Dictionary<string, object> { ["type"] = "null" },
                },
            },
            ["events"] = new Dictionary<string, object>
            {
                ["type"] = "array",
                ["items"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new[]
                    {
                        "title", "startsAt", "endsAt", "venueName", "address", "priceMinUah", "interestCode",
                        "atmosphereTags", "confidence", "ticketUrl", "description",
                    },
                    ["properties"] = new Dictionary<string, object>
                    {
                        ["title"] = new Dictionary<string, object> { ["type"] = "string" },
                        ["startsAt"] = Nullable("string"),
                        ["endsAt"] = Nullable("string"),
                        ["venueName"] = Nullable("string"),
                        ["address"] = Nullable("string"),
                        ["priceMinUah"] = Nullable("integer"),
                        ["interestCode"] = new Dictionary<string, object>
                        {
                            ["type"] = "string",
                            ["enum"] = Enum.GetNames<Interest>().Select(n => n.ToLowerInvariant()).ToArray(),
                        },
                        ["atmosphereTags"] = new Dictionary<string, object>
                        {
                            ["type"] = "array",
                            ["items"] = new Dictionary<string, object> { ["type"] = "string", ["enum"] = tagCodes.ToArray() },
                        },
                        ["confidence"] = new Dictionary<string, object> { ["type"] = "number" },
                        ["ticketUrl"] = Nullable("string"),
                        ["description"] = Nullable("string"),
                    },
                },
            },
        },
    });

    private static JsonElement TagSchema(IReadOnlyCollection<string> tagCodes) => JsonSerializer.SerializeToElement(new Dictionary<string, object>
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new[] { "items" },
        ["properties"] = new Dictionary<string, object>
        {
            ["items"] = new Dictionary<string, object>
            {
                ["type"] = "array",
                ["items"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new[] { "id", "interestCode", "atmosphereTags" },
                    ["properties"] = new Dictionary<string, object>
                    {
                        ["id"] = new Dictionary<string, object> { ["type"] = "integer" },
                        ["interestCode"] = new Dictionary<string, object>
                        {
                            ["type"] = "string",
                            ["enum"] = Enum.GetNames<Interest>().Select(n => n.ToLowerInvariant()).ToArray(),
                        },
                        ["atmosphereTags"] = new Dictionary<string, object>
                        {
                            ["type"] = "array",
                            ["items"] = new Dictionary<string, object> { ["type"] = "string", ["enum"] = tagCodes.ToArray() },
                        },
                    },
                },
            },
        },
    });
}
