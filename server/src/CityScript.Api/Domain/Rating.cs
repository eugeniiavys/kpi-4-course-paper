namespace CityScript.Api.Domain;

/// <summary>Оцінка відповідності збереженого сценарію запиту (U-23, U-25, U-26): одна на пару сценарій–користувач.</summary>
public sealed class ScenarioRating : IHasTimestamps
{
    public Guid ScenarioId { get; set; }

    public Guid UserId { get; set; }

    public short Relevance { get; set; }

    public string? Comment { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
