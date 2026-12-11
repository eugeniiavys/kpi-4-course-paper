using NetTopologySuite.Geometries;

namespace CityScript.Api.Domain;

/// <summary>
/// Локація Києва: імпортована з OSM або додана вручну / кураторським CSV (spec §3).
/// </summary>
public sealed class Location : Entity
{
    public string? OsmType { get; set; }

    public long? OsmId { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    public required string CategoryCode { get; set; }

    public Category? Category { get; set; }

    public required string DistrictCode { get; set; }

    public District? District { get; set; }

    public string? Address { get; set; }

    public required Point Point { get; set; } // NTS: new Point(lng, lat)

    public string? OpeningHours { get; set; }

    public short PriceLevel { get; set; }

    public int? AvgCheckUah { get; set; }

    public int VisitMinutes { get; set; }

    public string? GooglePlaceId { get; set; }

    public DateTime? SerperLookupAt { get; set; }

    public SerperStatus? SerperStatus { get; set; }

    public string? CommonsImage { get; set; }

    public List<string> PhotoPaths { get; set; } = []; // перше — головне

    public LocationSource Source { get; set; }

    public LocationStatus Status { get; set; } = LocationStatus.Published;

    // Для черги перевірки через Serper: остання зміна об'єкта в OSM і скільки з 4 груп контактних полів заповнено.
    public DateTime? OsmUpdatedAt { get; set; }

    public short? OsmCompleteness { get; set; }

    public bool IsVenue { get; set; }

    public string? SourceUrl { get; set; }

    public float? AtmosphereConfidence { get; set; } // null — ще не тегована LLM

    public List<LocationTag> Tags { get; set; } = [];

    public List<VenueAlias> Aliases { get; set; } = [];
}

/// <summary>Тег атмосфери локації з упевненістю й джерелом.</summary>
public sealed class LocationTag : IHasTimestamps
{
    public Guid LocationId { get; set; }

    public required string TagCode { get; set; }

    public AtmosphereTag? Tag { get; set; }

    public float Confidence { get; set; }

    public TagSource Source { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Альтернативна назва майданчика (UI-15, S-07).</summary>
public sealed class VenueAlias : Entity
{
    public Guid LocationId { get; set; }

    public required string Alias { get; set; }
}
