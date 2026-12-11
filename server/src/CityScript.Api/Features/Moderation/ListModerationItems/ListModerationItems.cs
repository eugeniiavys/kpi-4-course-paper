using System.Text.Json;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Moderation.ListModerationItems;

/// <summary>
/// Зріз «Черга модерації» (A-19, A-20): <c>GET /api/admin/moderation?status=&amp;reason=</c> — вилучені події,
/// які не опубліковано автоматично, з текстом і посиланням на першоджерело та підказками (майданчик, дублікат).
/// </summary>
public sealed class ListModerationItems : IFeatureEndpoint
{
    public const int Limit = 100;

    public sealed record VenueRef(Guid Id, string Name);

    public sealed record DuplicateRef(Guid Id, string Title, DateTime StartsAt);

    public sealed record Item(
        Guid Id,
        ModerationReason Reason,
        ModerationStatus Status,
        DateTime CreatedAt,
        string SourceName,
        string? PostUrl,
        string? PostText,
        ExtractedEvent Extracted,
        VenueRef? SuggestedVenue,
        DuplicateRef? SuggestedDuplicate,
        Guid? EventId);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/moderation", (ModerationStatus? status, ModerationReason? reason, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(status ?? ModerationStatus.Pending, reason, ct))
            .RequireAdmin()
            .WithName("ListModerationItems")
            .WithTags("Admin")
            .WithSummary("Черга модерації подій")
            .Produces<List<Item>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>Читає чергу.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Елементи за статусом (за замовчуванням — очікують) від найстаріших.</summary>
        public async Task<List<Item>> HandleAsync(ModerationStatus status, ModerationReason? reason, CancellationToken ct)
        {
            var rows = await db.ModerationItems.AsNoTracking()
                .Where(m => m.Status == status && (reason == null || m.Reason == reason))
                .OrderBy(m => status == ModerationStatus.Pending ? m.CreatedAt : DateTime.MinValue)
                .ThenByDescending(m => m.ResolvedAt)
                .Take(Limit)
                .Select(m => new
                {
                    m.Id, m.Reason, m.Status, m.CreatedAt, SourceName = m.Source!.Name, m.Extracted, m.EventId,
                    PostUrl = m.RawPost!.Url, PostText = m.RawPost.Text, SourceKind = m.Source.Kind,
                    Venue = m.SuggestedVenue == null ? null : new VenueRef(m.SuggestedVenue.Id, m.SuggestedVenue.Name),
                    Duplicate = m.SuggestedDuplicate == null ? null
                        : new { m.SuggestedDuplicate.Id, m.SuggestedDuplicate.Title, m.SuggestedDuplicate.StartsAt },
                })
                .ToListAsync(ct);

            return rows.Select(r => new Item(
                r.Id, r.Reason, r.Status, DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc), r.SourceName, r.PostUrl,
                // Для квиткового сайту «текст» — це JSON-LD, модератору він нічого не додає.
                r.SourceKind == SourceKind.Telegram ? r.PostText : null,
                JsonSerializer.Deserialize<ExtractedEvent>(r.Extracted, EventIntake.Json)!,
                r.Venue,
                r.Duplicate is { } d ? new DuplicateRef(d.Id, d.Title, DateTime.SpecifyKind(d.StartsAt, DateTimeKind.Utc)) : null,
                r.EventId)).ToList();
        }
    }
}
