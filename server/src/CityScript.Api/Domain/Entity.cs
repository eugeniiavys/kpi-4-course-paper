namespace CityScript.Api.Domain;

/// <summary>
/// Сутність із часовими мітками <c>created_at</c> / <c>updated_at</c>; їх заповнює
/// <see cref="Infrastructure.AppDbContext"/> під час збереження (spec §3).
/// </summary>
public interface IHasTimestamps
{
    DateTime CreatedAt { get; set; }

    DateTime UpdatedAt { get; set; }
}

/// <summary>Базова сутність з <c>id uuid</c> і часовими мітками.</summary>
public abstract class Entity : IHasTimestamps
{
    public Guid Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
