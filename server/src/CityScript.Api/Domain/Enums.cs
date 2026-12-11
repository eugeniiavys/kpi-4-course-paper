namespace CityScript.Api.Domain;

/// <summary>Інтерес кроку 2 анкети, до якого належить категорія (spec §3).</summary>
public enum Interest
{
    History,

    Culture,

    Architecture,

    Food,

    Nature,

    Nightlife,
}

/// <summary>Походження локації: імпорт OSM або ручне/кураторське додавання.</summary>
public enum LocationSource
{
    Osm,

    Manual, // імпорт OSM такі записи не змінює
}

/// <summary>Хто поставив тег атмосфери.</summary>
public enum TagSource
{
    Llm,

    Admin, // LLM такі теги не перезаписує

    Osm,
}

/// <summary>
/// Чи можна показувати локацію: у генераторі, альтернативах, картці й каталозі — лише <see cref="Published"/>
/// (spec §4.4d). Неперевірені OSM-записи — <see cref="Pending"/>, відкинуті перевіркою чи вручну — <see cref="Rejected"/>.
/// </summary>
public enum LocationStatus
{
    Pending,

    Published,

    Rejected,
}

/// <summary>Результат пошуку фото через Serper.dev (spec §4.9).</summary>
public enum SerperStatus
{
    Found,

    NotFound,

    NoPhoto,

    Failed,
}

/// <summary>Стан події.</summary>
public enum EventStatus
{
    Published,

    Hidden,

    Cancelled,
}

/// <summary>Тип джерела даних.</summary>
public enum SourceKind
{
    Osm,

    Telegram,

    TicketSite,
}

/// <summary>Стан запуску джерела (spec §4.10).</summary>
public enum SourceRunStatus
{
    Queued,

    Running,

    Succeeded,

    Failed,
}

/// <summary>Хто ініціював запуск джерела.</summary>
public enum RunTrigger
{
    Schedule,

    Admin,
}

/// <summary>Стан обробки сирого поста (S-09).</summary>
public enum RawPostStatus
{
    Pending,

    Processed,

    Failed,

    Skipped, // відсіяно префільтром до LLM (короткий пост, #реклама)

    Ignored, // LLM: не подія, реклама, минуле, низька впевненість
}

/// <summary>Чому подію відправлено в чергу модерації (S-06).</summary>
public enum ModerationReason
{
    LowConfidence,

    NoVenueMatch,

    PossibleDuplicate,

    MissingDate,
}

/// <summary>Стан елемента черги модерації.</summary>
public enum ModerationStatus
{
    Pending,

    Approved,

    Rejected,
}

/// <summary>Склад компанії — крок 1 анкети.</summary>
public enum Company
{
    Solo,
    Couple,
    Friends,
    Family,
}

/// <summary>Атмосфера — крок 3 анкети; кожне значення відповідає тегу з <c>atmosphere_tags</c>.</summary>
public enum Atmosphere
{
    Romantic,
    Introvert,
    Instagrammable,
    HiddenGem,
}

/// <summary>Перемикач «Хочете потрапити на подію?» — крок 5 анкети.</summary>
public enum WantEvent
{
    Yes,
    Any,
    No,
}
