namespace CityScript.Api.Features.Metrics.Shared;

/// <summary>Блок сторінки показників (UI-16).</summary>
public enum MetricBlock
{
    Product,

    DataQuality,

    Technical,
}

/// <summary>Напрям цілі: значення має бути не менше або не більше за ціль.</summary>
public enum TargetDirection
{
    AtLeast,

    AtMost,
}

/// <summary>Опис показника якості: код, блок, назва, одиниця й ціль.</summary>
public sealed record MetricDefinition(
    string Code,
    MetricBlock Block,
    string NameUk,
    string Description,
    string Unit,
    double Target,
    TargetDirection Direction)
{
    /// <summary>Чи досягнуто цілі; null — значення ще немає.</summary>
    public bool? Meets(double? value) => value is null
        ? null
        : Direction == TargetDirection.AtLeast ? value >= Target : value <= Target;
}

/// <summary>
/// Дев'ять показників якості в трьох блоках (requirements, питання 13; spec §4.7). Цілі — константи:
/// через адмінку не редагуються. Частки зберігаються у відсотках 0–100.
/// </summary>
public static class MetricCatalog
{
    public const string Relevance = "relevance";
    public const string ConstraintsMet = "constraints_met";
    public const string AvgWalk = "avg_walk_minutes";
    public const string CardCompleteness = "card_completeness";
    public const string AutoRecognized = "auto_recognized_events";
    public const string Duplicates = "duplicate_events";
    public const string GenerationP95 = "generation_p95_seconds";
    public const string SourceRunSuccess = "source_run_success";
    public const string RoutingAvailability = "routing_availability";

    /// <summary>Вікно, за яке рахуються показники на основі журналів (генерації, запуски, події, оцінки).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(30);

    public static readonly IReadOnlyList<MetricDefinition> All =
    [
        new(Relevance, MetricBlock.Product, "Релевантність видачі",
            "Частка сценаріїв з оцінкою 4–5 від LLM-судді (Claude Sonnet) щодо відповідей анкети", "%", 80, TargetDirection.AtLeast),
        new(ConstraintsMet, MetricBlock.Product, "Дотримання обмежень",
            "Частка згенерованих сценаріїв, де вартість ≤ бюджету, а тривалість ≤ обраного часу + 10 %", "%", 95, TargetDirection.AtLeast),
        new(AvgWalk, MetricBlock.Product, "Середній піший перехід",
            "Середній час переходу між сусідніми точками сценарію", "хв", 20, TargetDirection.AtMost),
        new(CardCompleteness, MetricBlock.DataQuality, "Повнота карток",
            "Частка опублікованих локацій з адресою, годинами роботи й фото", "%", 90, TargetDirection.AtLeast),
        new(AutoRecognized, MetricBlock.DataQuality, "Авторозпізнані події",
            "Частка подій, опублікованих без черги модерації, серед усіх розпізнаних", "%", 70, TargetDirection.AtLeast),
        new(Duplicates, MetricBlock.DataQuality, "Частка дублікатів",
            "Події, позначені як дублікати, серед усіх подій", "%", 5, TargetDirection.AtMost),
        new(GenerationP95, MetricBlock.Technical, "Час генерації (p95)",
            "95-й перцентиль тривалості генерації сценарію з журналу запитів", "с", 60, TargetDirection.AtMost),
        new(SourceRunSuccess, MetricBlock.Technical, "Успішність запусків збору",
            "Частка успішних завершених запусків джерел даних", "%", 95, TargetDirection.AtLeast),
        new(RoutingAvailability, MetricBlock.Technical, "Доступність маршрутизації",
            "Частка генерацій без фолбеку «по прямій» (OSRM відповів)", "%", 99, TargetDirection.AtLeast),
    ];

    /// <summary>Опис показника за кодом або null.</summary>
    public static MetricDefinition? Find(string code) => All.FirstOrDefault(m => m.Code == code);

    /// <summary>Українська назва блоку.</summary>
    public static string BlockTitle(MetricBlock block) => block switch
    {
        MetricBlock.Product => "Продуктові",
        MetricBlock.DataQuality => "Якість даних",
        _ => "Технічні",
    };
}
