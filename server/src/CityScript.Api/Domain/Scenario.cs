using NetTopologySuite.Geometries;

namespace CityScript.Api.Domain;

/// <summary>Запит на генерацію — журнал для показників (час генерації, частка фолбеків маршрутизації).</summary>
public sealed class ScenarioRequest : Entity
{
    public Guid? UserId { get; set; }

    public required string Params { get; set; }

    public int DurationMs { get; set; }

    public bool RoutingFallback { get; set; }
}

/// <summary>Сценарій: впорядковані точки з часом прибуття, підсумки й маршрут (spec §3).</summary>
public sealed class Scenario : Entity
{
    // null — тимчасовий гостьовий сценарій (видаляється через 24 год, якщо його не зберегли).
    public Guid? OwnerId { get; set; }

    public Guid? RequestId { get; set; }

    public required string Title { get; set; }

    public string? AtmosphereText { get; set; }

    public required string Params { get; set; }

    public required Point StartPoint { get; set; }

    public DateTime StartAt { get; set; }

    public int TotalMinutes { get; set; }

    public int TotalCostUah { get; set; }

    public bool IsSaved { get; set; }

    public string? PublicSlug { get; set; }

    public DateTime? PublishedAt { get; set; }

    public bool IsInCatalog { get; set; }

    public bool IsHiddenByAdmin { get; set; }

    public string? HiddenReason { get; set; }

    public Guid? CopiedFromId { get; set; }

    public int CopiesCount { get; set; }

    public int ViewsCount { get; set; }

    public bool RoutingIsApproximate { get; set; }

    public List<ScenarioPoint> Points { get; set; } = [];

    public ScenarioRoute? Route { get; set; }
}

/// <summary>Точка сценарію: рівно одне з локації або події.</summary>
public sealed class ScenarioPoint : Entity
{
    public Guid ScenarioId { get; set; }

    public int Position { get; set; }

    public Guid? LocationId { get; set; }

    public Location? Location { get; set; }

    public Guid? EventId { get; set; }

    public Event? Event { get; set; }

    public DateTime ArriveAt { get; set; }

    public int StayMinutes { get; set; }

    public int WalkMinutesFromPrev { get; set; }

    public int WalkMetersFromPrev { get; set; }

    public int EstCostUah { get; set; }

    public float MatchScore { get; set; }

    public bool IsFixedTime { get; set; }
}

/// <summary>Геометрія маршруту сценарію.</summary>
public sealed class ScenarioRoute : IHasTimestamps
{
    public Guid ScenarioId { get; set; }

    // GeoJSON LineString, координати [lng, lat].
    public required string Polyline { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
