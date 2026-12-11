using CityScript.Api.Domain;

namespace CityScript.Api.Infrastructure.Seed;

/// <summary>
/// Довідкові дані, що потрапляють у БД через EF-міграції (<c>HasData</c>): категорії, теги атмосфери,
/// налаштування й джерело OSM. Райони з полігонами завантажує <c>scripts/kyiv_boundary.py</c>.
/// </summary>
public static class SeedData
{
    // HasData вимагає сталих значень, тому не DateTime.UtcNow.
    public static readonly DateTime SeededAt = new(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);

    public static readonly Guid OsmSourceId = Guid.Parse("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0001");

    public const int OsmIntervalMinutes = 60 * 24 * 60;

    public static readonly Guid TelegramSourceId = Guid.Parse("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0002");

    public static readonly Guid ConcertUaSourceId = Guid.Parse("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0003");

    public static readonly Category[] Categories =
    [
        Cat("landmark", "Історична пам'ятка", Interest.History, 0, 30, "landmark"),
        Cat("monument", "Пам'ятник або меморіал", Interest.History, 0, 15, "flag"),

        Cat("museum", "Музей", Interest.Culture, 1, 50, "building-2"),
        Cat("gallery", "Галерея", Interest.Culture, 0, 50, "image"),
        Cat("theatre", "Театр", Interest.Culture, 2, 150, "drama"),
        Cat("arts_centre", "Арт-простір", Interest.Culture, 1, 60, "palette"),

        Cat("architecture", "Архітектура", Interest.Architecture, 0, 20, "building"),
        Cat("attraction", "Визначне місце", Interest.Architecture, 0, 30, "star"),
        Cat("viewpoint", "Оглядовий майданчик", Interest.Architecture, 0, 20, "mountain"),
        Cat("artwork", "Мистецький об'єкт", Interest.Architecture, 0, 15, "brush"),

        Cat("cafe", "Кав'ярня", Interest.Food, 1, 40, "coffee"),
        Cat("restaurant", "Ресторан", Interest.Food, 2, 70, "utensils"),
        Cat("ice_cream", "Морозиво", Interest.Food, 1, 15, "ice-cream-cone"),

        Cat("park", "Парк", Interest.Nature, 0, 50, "trees"),
        Cat("nature", "Природне місце", Interest.Nature, 0, 45, "leaf"),

        Cat("bar", "Бар", Interest.Nightlife, 2, 60, "wine"),
        Cat("pub", "Паб", Interest.Nightlife, 2, 90, "beer"),
        Cat("nightclub", "Нічний клуб", Interest.Nightlife, 2, 180, "music"),
        Cat("karaoke", "Караоке", Interest.Nightlife, 2, 120, "mic"),
        Cat("cinema", "Кінотеатр", Interest.Nightlife, 1, 150, "clapperboard"),
        Cat("bowling", "Боулінг", Interest.Nightlife, 2, 90, "circle-dot"),
        Cat("escape_game", "Квест-кімната", Interest.Nightlife, 2, 75, "key-round"),
        Cat("entertainment", "Розваги", Interest.Nightlife, 1, 90, "party-popper"),
    ];

    public static readonly AtmosphereTag[] AtmosphereTags =
    [
        Tag("romantic", "Романтично", inQuestionnaire: true),
        Tag("introvert", "Для інтровертів", inQuestionnaire: true),
        Tag("instagrammable", "Інстаграмно", inQuestionnaire: true),
        Tag("hidden_gem", "Приховані перлини", inQuestionnaire: true),
        Tag("cozy", "Затишно"),
        Tag("historic", "Історична атмосфера"),
        Tag("quiet", "Тихо"),
        Tag("with_kids", "Можна з дітьми"),
        Tag("lively", "Жваво"),
        Tag("art", "Мистецтво"),
        Tag("educational", "Пізнавально"),
        Tag("loud", "Гучно"),
        Tag("live_music", "Жива музика"),
    ];

    public static readonly Setting[] Settings =
    [
        Set("moderation.confidence_threshold", "0.75"),
        Set("serper.credits_used", "0"),
        Set("serper.credits_limit", "2400"),
    ];

    public static readonly Source[] Sources =
    [
        new()
        {
            Id = OsmSourceId,
            Kind = SourceKind.Osm,
            Name = "OpenStreetMap (Overpass)",
            Config = "{}",
            IsEnabled = true,
            IntervalMinutes = OsmIntervalMinutes,
            NextRunAt = null,
            CreatedAt = SeededAt,
            UpdatedAt = SeededAt,
        },

        // next_run_at = null: планові запуски почнуться після першого ручного (щоб не витрачати LLM без відома).
        new()
        {
            Id = TelegramSourceId,
            Kind = SourceKind.Telegram,
            Name = "Telegram: Аффішер Києва (@afficherkyiv)",
            Config = """{"channel": "afficherkyiv", "maxPages": 3, "lookbackDays": 10}""",
            IsEnabled = true,
            IntervalMinutes = 6 * 60,
            NextRunAt = null,
            CreatedAt = SeededAt,
            UpdatedAt = SeededAt,
        },
        new()
        {
            Id = ConcertUaSourceId,
            Kind = SourceKind.TicketSite,
            Name = "Concert.ua — афіша Києва",
            Config = """{"catalogUrl": "https://concert.ua/uk/catalog/kyiv/all-categories", "maxPages": 4}""",
            IsEnabled = true,
            IntervalMinutes = 24 * 60,
            NextRunAt = null,
            CreatedAt = SeededAt,
            UpdatedAt = SeededAt,
        },
    ];

    private static Category Cat(string code, string name, Interest interest, short price, int minutes, string icon) => new()
    {
        Code = code,
        NameUk = name,
        Interest = interest,
        DefaultPriceLevel = price,
        DefaultVisitMinutes = minutes,
        Icon = icon,
        CreatedAt = SeededAt,
        UpdatedAt = SeededAt,
    };

    private static AtmosphereTag Tag(string code, string name, bool inQuestionnaire = false) => new()
    {
        Code = code,
        NameUk = name,
        InQuestionnaire = inQuestionnaire,
        CreatedAt = SeededAt,
        UpdatedAt = SeededAt,
    };

    private static Setting Set(string key, string json) => new()
    {
        Key = key,
        Value = json,
        CreatedAt = SeededAt,
        UpdatedAt = SeededAt,
    };
}
