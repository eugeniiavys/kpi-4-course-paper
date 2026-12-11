using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Кандидат у точку сценарію — локація або подія з уже порахованим балом.</summary>
public sealed record Candidate
{
    public Guid? LocationId { get; init; }

    public Guid? EventId { get; init; }

    public required string Name { get; init; }

    public required string CategoryCode { get; init; }

    public Interest Interest { get; init; }

    public GeoPoint Point { get; init; }

    public int VisitMinutes { get; init; }

    // Межа подовження перебування (StayLimits); null — лише множник 1.5.
    public int? MaxStayMinutes { get; init; }

    public int CostUah { get; init; }

    // null — години невідомі (не вказані або не розпізнані парсером).
    public Common.OpeningHours.OpeningHours? Hours { get; init; }

    public DateTime? FixedStartUtc { get; init; }

    public double Score { get; init; }

    // Найвпевненіші теги атмосфери — для опису варіанта.
    public IReadOnlyList<string> Tags { get; init; } = [];

    // false — прикордонний кандидат із сусіднього району (буфер, spec §4.1); якщо район не задано — завжди true.
    public bool IsInSelectedDistrict { get; init; } = true;

    public bool IsEvent => EventId is not null;

    public Guid Id => LocationId ?? EventId!.Value;
}
