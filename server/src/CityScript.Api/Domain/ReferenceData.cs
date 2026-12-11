using NetTopologySuite.Geometries;

namespace CityScript.Api.Domain;

/// <summary>Район Києва (довідник; полігони завантажує <c>scripts/kyiv_boundary.py</c>).</summary>
public sealed class District : IHasTimestamps
{
    public required string Code { get; set; }

    public required string NameUk { get; set; }

    public MultiPolygon Geom { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Категорія локації з типовими ціною й тривалістю візиту (spec §3).</summary>
public sealed class Category : IHasTimestamps
{
    public required string Code { get; set; }

    public required string NameUk { get; set; }

    public Interest Interest { get; set; }

    public short DefaultPriceLevel { get; set; }

    public int DefaultVisitMinutes { get; set; }

    public required string Icon { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Тег атмосфери з фіксованого списку (spec §3).</summary>
public sealed class AtmosphereTag : IHasTimestamps
{
    public required string Code { get; set; }

    public required string NameUk { get; set; }

    public bool InQuestionnaire { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Налаштування застосунку (A-29): ключ → JSON-значення.</summary>
public sealed class Setting : IHasTimestamps
{
    public required string Key { get; set; }

    public required string Value { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
