using System.Text.Json;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Правила потрапляння вилученої події в базу (S-06…S-08): публікація одразу, черга модерації або відсів дубліката.
/// Зміни лише додаються в <see cref="AppDbContext"/> — транзакцію й збереження веде викликач (один пост — одна транзакція).
/// </summary>
public sealed class EventIntake(AppDbContext db, VenueMatcher venues, IngestionOptions options)
{
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(30);

    public const double DuplicateTitleSimilarity = 0.5;

    // Майже ідентична назва, той самий час і майданчик — це той самий анонс, повторно не зберігаємо.
    public const double SameEventTitleSimilarity = 0.8;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Що сталося з подією.</summary>
    public enum Outcome
    {
        Published,

        Queued,

        Duplicate,
    }

    /// <summary>
    /// Чисте правило вибору (S-06): дублікат → <c>PossibleDuplicate</c>; майданчик не знайдено → <c>NoVenueMatch</c>;
    /// упевненість нижче порогу → <c>LowConfidence</c>; null — можна публікувати.
    /// </summary>
    public static ModerationReason? Decide(double confidence, bool venueMatched, bool possibleDuplicate, double threshold)
    {
        if (possibleDuplicate)
        {
            return ModerationReason.PossibleDuplicate;
        }

        if (!venueMatched)
        {
            return ModerationReason.NoVenueMatch;
        }

        return confidence < threshold ? ModerationReason.LowConfidence : null;
    }

    /// <summary>Публікує подію або ставить її в чергу модерації.</summary>
    public async Task<Outcome> AcceptAsync(ExtractedEvent e, Guid sourceId, Guid? rawPostId, CancellationToken ct)
    {
        var venue = await venues.FindAsync(e.VenueName, ct);
        var matched = venue is { IsMatch: true } ? venue : null;
        var duplicate = await FindDuplicateAsync(e, matched?.LocationId, ct);
        if (duplicate is { Similarity: >= SameEventTitleSimilarity } || await IsAlreadyQueuedAsync(e, ct))
        {
            return Outcome.Duplicate;
        }

        var reason = Decide(e.Confidence, matched is not null, duplicate is not null, options.ConfidenceThreshold);
        if (reason is { } r)
        {
            db.ModerationItems.Add(new ModerationItem
            {
                SourceId = sourceId,
                RawPostId = rawPostId,
                Extracted = JsonSerializer.Serialize(e, Json),
                Reason = r,
                SuggestedVenueId = venue?.LocationId,
                SuggestedDuplicateId = duplicate?.Id,
                Status = ModerationStatus.Pending,
            });
            return Outcome.Queued;
        }

        db.Events.Add(ToEvent(e, sourceId, rawPostId, matched!.LocationId, matched.Interest));
        return Outcome.Published;
    }

    /// <summary>Створює опубліковану подію; інтерес — з категорії майданчика, інакше від LLM.</summary>
    public static Event ToEvent(ExtractedEvent e, Guid sourceId, Guid? rawPostId, Guid? venueId, Interest? venueInterest) => new()
    {
        Title = e.Title,
        Description = e.Description,
        VenueId = venueId,
        VenueName = e.VenueName,
        Address = e.Address,
        StartsAt = DateTime.SpecifyKind(e.StartsAtUtc, DateTimeKind.Utc),
        EndsAt = e.EndsAtUtc is { } end ? DateTime.SpecifyKind(end, DateTimeKind.Utc) : null,
        PriceMin = e.PriceMinUah,
        TicketUrl = e.TicketUrl,
        ImageUrl = e.ImageUrl,
        SourceId = sourceId,
        RawPostId = rawPostId,
        SourceUrl = e.SourceUrl,
        Status = EventStatus.Published,
        Interest = venueInterest ?? EventExtractor.ParseInterest(e.InterestCode),
        AtmosphereTags = e.AtmosphereTags,
        AtmosphereConfidence = e.AtmosphereTags.Count > 0 ? 0.7f : null,
    };

    private sealed record DuplicateRow(Guid Id, double Similarity);

    /// <summary>
    /// Дублікат (S-08): той самий майданчик (або обидва без майданчика), |Δ starts_at| ≤ 30 хв і схожість назв ≥ 0.5.
    /// Враховуються й щойно додані в цій транзакції події.
    /// </summary>
    private async Task<(Guid Id, double Similarity)?> FindDuplicateAsync(ExtractedEvent e, Guid? venueId, CancellationToken ct)
    {
        var from = DateTime.SpecifyKind(e.StartsAtUtc, DateTimeKind.Utc) - DuplicateWindow;
        var to = from + 2 * DuplicateWindow;

        var pending = db.ChangeTracker.Entries<Event>().Where(x => x.State == EntityState.Added).Select(x => x.Entity)
            .Where(x => x.VenueId == venueId && x.StartsAt >= from && x.StartsAt <= to
                        && x.Title.Equals(e.Title, StringComparison.OrdinalIgnoreCase))
            .Select(x => ((Guid Id, double Similarity)?)(x.Id, 1.0))
            .FirstOrDefault();
        if (pending is not null)
        {
            return pending;
        }

        // Окремі запити: null-параметр uuid у «venue_id = @p» Npgsql не типізує.
        var rows = venueId is { } v
            ? await db.Database.SqlQuery<DuplicateRow>($"""
                SELECT id AS "Id", similarity(title, {e.Title})::float8 AS "Similarity"
                FROM events
                WHERE status <> 'Cancelled' AND duplicate_of_id IS NULL AND venue_id = {v}
                  AND starts_at BETWEEN {from} AND {to} AND similarity(title, {e.Title}) >= {DuplicateTitleSimilarity}
                ORDER BY 2 DESC
                LIMIT 1
                """).ToListAsync(ct)
            : await db.Database.SqlQuery<DuplicateRow>($"""
                SELECT id AS "Id", similarity(title, {e.Title})::float8 AS "Similarity"
                FROM events
                WHERE status <> 'Cancelled' AND duplicate_of_id IS NULL AND venue_id IS NULL
                  AND starts_at BETWEEN {from} AND {to} AND similarity(title, {e.Title}) >= {DuplicateTitleSimilarity}
                ORDER BY 2 DESC
                LIMIT 1
                """).ToListAsync(ct);
        return rows.Count == 0 ? null : (rows[0].Id, rows[0].Similarity);
    }

    /// <summary>Та сама подія вже чекає в черзі модерації (повторний анонс у каналі).</summary>
    private async Task<bool> IsAlreadyQueuedAsync(ExtractedEvent e, CancellationToken ct)
    {
        var from = DateTime.SpecifyKind(e.StartsAtUtc, DateTimeKind.Utc) - DuplicateWindow;
        var to = from + 2 * DuplicateWindow;
        var inTransaction = db.ChangeTracker.Entries<ModerationItem>().Where(x => x.State == EntityState.Added)
            .Select(x => JsonSerializer.Deserialize<ExtractedEvent>(x.Entity.Extracted, Json))
            .Any(x => x is not null && x.StartsAtUtc >= from && x.StartsAtUtc <= to
                      && x.Title.Equals(e.Title, StringComparison.OrdinalIgnoreCase));
        if (inTransaction)
        {
            return true;
        }

        return await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM moderation_items
            WHERE status = 'Pending'
              AND (extracted->>'startsAtUtc')::timestamptz BETWEEN {from} AND {to}
              AND similarity(extracted->>'title', {e.Title}) >= {SameEventTitleSimilarity}
            """).AnyAsync(ct);
    }
}
