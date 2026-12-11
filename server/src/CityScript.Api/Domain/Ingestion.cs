namespace CityScript.Api.Domain;

/// <summary>Джерело даних: OSM, Telegram-канал або квитковий сервіс (spec §3).</summary>
public sealed class Source : Entity
{
    public SourceKind Kind { get; set; }

    public required string Name { get; set; }

    public string Config { get; set; } = "{}";

    public bool IsEnabled { get; set; } = true;

    public int IntervalMinutes { get; set; }

    public DateTime? NextRunAt { get; set; } // null — лише ручний запуск

    public Guid? LastRunId { get; set; }

    public SourceRun? LastRun { get; set; }
}

/// <summary>Запис журналу запусків джерела (A-18).</summary>
public sealed class SourceRun : Entity
{
    public Guid SourceId { get; set; }

    public Source? Source { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }

    public SourceRunStatus Status { get; set; }

    public int ItemsFetched { get; set; }

    public int ItemsCreated { get; set; }

    public int ItemsQueued { get; set; }

    public int ItemsSkipped { get; set; } // префільтр до LLM

    public int ItemsIgnored { get; set; } // відсіяно LLM: реклама, фото без події, минуле

    public string? ErrorText { get; set; }

    public RunTrigger TriggeredBy { get; set; }
}

/// <summary>Сирий пост або сторінка джерела до розбору (S-09).</summary>
public sealed class RawPost : Entity
{
    public Guid SourceId { get; set; }

    public required string ExternalId { get; set; }

    public DateTime? PostedAt { get; set; }

    public string? Text { get; set; }

    public List<string> MediaUrls { get; set; } = [];

    public string? Url { get; set; }

    public RawPostStatus ProcessingStatus { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    public string? SkipReason { get; set; }
}

/// <summary>Подія з квиткового сервісу або Telegram-каналу (spec §3).</summary>
public sealed class Event : Entity
{
    public required string Title { get; set; }

    public string? Description { get; set; }

    public Guid? VenueId { get; set; }

    public Location? Venue { get; set; }

    public DateTime StartsAt { get; set; }

    public DateTime? EndsAt { get; set; }

    public int? PriceMin { get; set; }

    public int? PriceMax { get; set; }

    public string? TicketUrl { get; set; }

    public string? ImageUrl { get; set; }

    public Guid SourceId { get; set; }

    public Guid? RawPostId { get; set; }

    public string? SourceUrl { get; set; }

    public EventStatus Status { get; set; }

    public Guid? DuplicateOfId { get; set; }

    public List<string> Tags { get; set; } = [];

    public Interest? Interest { get; set; }

    public List<string> AtmosphereTags { get; set; } = [];

    public float? AtmosphereConfidence { get; set; }

    // Назва й адреса з джерела: потрібні, коли майданчик не зіставлено з довідником.
    public string? VenueName { get; set; }

    public string? Address { get; set; }
}

/// <summary>
/// Елемент черги модерації (A-19…A-25): одна вилучена подія, яку не можна опублікувати автоматично.
/// Подія створюється лише після схвалення.
/// </summary>
public sealed class ModerationItem : Entity
{
    public Guid SourceId { get; set; }

    public Source? Source { get; set; }

    public Guid? RawPostId { get; set; }

    public RawPost? RawPost { get; set; }

    public string Extracted { get; set; } = "{}"; // jsonb: ExtractedEvent

    public ModerationReason Reason { get; set; }

    public Guid? SuggestedVenueId { get; set; }

    public Location? SuggestedVenue { get; set; }

    public Guid? SuggestedDuplicateId { get; set; }

    public Event? SuggestedDuplicate { get; set; }

    public ModerationStatus Status { get; set; }

    public Guid? ResolvedById { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public Guid? EventId { get; set; }
}
