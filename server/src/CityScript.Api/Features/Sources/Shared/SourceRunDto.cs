using CityScript.Api.Domain;

namespace CityScript.Api.Features.Sources.Shared;

/// <summary>
/// Запис журналу запусків (A-18) для адмінки: стан, лічильники отриманого, опублікованого, поставленого в чергу
/// модерації й відсіяного (префільтр + LLM: реклама, фото без події, минуле).
/// </summary>
public sealed record SourceRunDto(
    Guid Id,
    Guid SourceId,
    string SourceName,
    SourceRunStatus Status,
    RunTrigger TriggeredBy,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    int ItemsFetched,
    int ItemsCreated,
    int ItemsQueued,
    int ItemsSkipped,
    int ItemsIgnored,
    string? ErrorText)
{
    /// <summary>Проєкція для EF-запитів.</summary>
    public static IQueryable<SourceRunDto> Project(IQueryable<SourceRun> runs) => runs.Select(r => new SourceRunDto(
        r.Id, r.SourceId, r.Source!.Name, r.Status, r.TriggeredBy,
        DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc),
        r.StartedAt == null ? null : DateTime.SpecifyKind(r.StartedAt.Value, DateTimeKind.Utc),
        r.FinishedAt == null ? null : DateTime.SpecifyKind(r.FinishedAt.Value, DateTimeKind.Utc),
        r.ItemsFetched, r.ItemsCreated, r.ItemsQueued, r.ItemsSkipped, r.ItemsIgnored, r.ErrorText));
}
