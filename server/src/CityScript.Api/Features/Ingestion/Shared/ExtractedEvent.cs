namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Подія, вилучена з поста (Haiku) або з JSON-LD квиткового сайту. Зберігається в
/// <c>moderation_items.extracted</c> (jsonb), поки модератор не схвалить її.
/// </summary>
/// <param name="StartsAtUtc">Час початку в UTC.</param>
/// <param name="Confidence">Упевненість 0..1 (для JSON-LD — 1.0).</param>
public sealed record ExtractedEvent(
    string Title,
    DateTime StartsAtUtc,
    DateTime? EndsAtUtc,
    string? VenueName,
    string? Address,
    int? PriceMinUah,
    string? InterestCode,
    List<string> AtmosphereTags,
    double Confidence,
    string? TicketUrl,
    string? ImageUrl,
    string? SourceUrl,
    string? Description);
