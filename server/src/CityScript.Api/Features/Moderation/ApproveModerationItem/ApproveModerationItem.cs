using System.Security.Claims;
using System.Text.Json;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Moderation.ApproveModerationItem;

/// <summary>
/// Зріз «Схвалити подію» (A-21…A-23): <c>POST /api/admin/moderation/{id}/approve</c> з відредагованими полями
/// створює опубліковану подію. Якщо модератор вибрав майданчик, а в джерелі він називався інакше, назва з
/// джерела додається в <c>venue_aliases</c> — наступного разу подію буде зіставлено автоматично.
/// </summary>
public sealed class ApproveModerationItem : IFeatureEndpoint
{
    public sealed record Request(string? Title, DateTime? StartsAt, DateTime? EndsAt, Guid? VenueId, int? PriceMin, Interest? Interest);

    public sealed record Response(Guid EventId);

    /// <summary>Обовʼязкові назва й час початку; кінець — пізніше за початок; ціна ≥ 0.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Title).NotEmpty().WithMessage("Вкажіть назву події")
                .MaximumLength(300).WithMessage("Назва — до 300 символів");
            RuleFor(r => r.StartsAt).NotNull().WithMessage("Вкажіть час початку");
            RuleFor(r => r.EndsAt).GreaterThan(r => r.StartsAt).When(r => r.EndsAt is not null && r.StartsAt is not null)
                .WithMessage("Кінець має бути пізніше за початок");
            RuleFor(r => r.PriceMin).InclusiveBetween(0, 100_000).When(r => r.PriceMin is not null)
                .WithMessage("Ціна — від 0 до 100 000 грн");
            RuleFor(r => r.Interest).IsInEnum().When(r => r.Interest is not null);
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/moderation/{id:guid}/approve", (Guid id, Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(id, request, user.UserId()!.Value, ct))
            .WithValidation<Request>()
            .RequireAdmin()
            .WithName("ApproveModerationItem")
            .WithTags("Admin")
            .WithSummary("Схвалити (і за потреби відредагувати) подію з черги")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>Створює подію з елемента черги.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Id створеної події; 404 — немає елемента; 409 — уже розглянуто; 400 — невідомий майданчик.</summary>
        public async Task<IResult> HandleAsync(Guid id, Request request, Guid adminId, CancellationToken ct)
        {
            var item = await db.ModerationItems.FirstOrDefaultAsync(m => m.Id == id, ct);
            if (item is null)
            {
                return Results.NotFound();
            }

            if (item.Status != ModerationStatus.Pending)
            {
                return Results.Problem(type: "conflict", title: "Цей елемент уже розглянуто", statusCode: StatusCodes.Status409Conflict);
            }

            Location? venue = null;
            if (request.VenueId is { } venueId)
            {
                venue = await db.Locations.Include(l => l.Category).Include(l => l.Aliases)
                    .FirstOrDefaultAsync(l => l.Id == venueId && l.Status == LocationStatus.Published, ct);
                if (venue is null)
                {
                    return ApiProblems.Validation([new FieldError("venueId", "not_found", "Майданчик не знайдено")]);
                }
            }

            var extracted = JsonSerializer.Deserialize<ExtractedEvent>(item.Extracted, EventIntake.Json)!;
            var edited = extracted with
            {
                Title = request.Title!.Trim(),
                StartsAtUtc = DateTime.SpecifyKind(request.StartsAt!.Value.ToUniversalTime(), DateTimeKind.Utc),
                EndsAtUtc = request.EndsAt?.ToUniversalTime(),
                PriceMinUah = request.PriceMin,
                InterestCode = request.Interest?.ToString() ?? extracted.InterestCode,
            };

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Умовний UPDATE блокує рядок: паралельний approve/reject (подвійний клік) дочекається коміту,
            // побачить уже не Pending і отримає 409 — подія не задвоїться.
            var resolvedAt = DateTime.UtcNow;
            var claimed = await db.ModerationItems
                .Where(m => m.Id == id && m.Status == ModerationStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(m => m.Status, ModerationStatus.Approved)
                    .SetProperty(m => m.ResolvedById, adminId)
                    .SetProperty(m => m.ResolvedAt, resolvedAt), ct);
            if (claimed == 0)
            {
                return Results.Problem(type: "conflict", title: "Цей елемент уже розглянуто", statusCode: StatusCodes.Status409Conflict);
            }

            var e = EventIntake.ToEvent(edited, item.SourceId, item.RawPostId, venue?.Id, venue?.Category?.Interest);
            db.Events.Add(e);
            if (venue is not null)
            {
                LearnAlias(venue, extracted.VenueName);
            }

            item.Status = ModerationStatus.Approved;
            item.ResolvedById = adminId;
            item.ResolvedAt = resolvedAt;
            await db.SaveChangesAsync(ct);
            item.EventId = e.Id;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new Response(e.Id));
        }

        private static void LearnAlias(Location venue, string? sourceName)
        {
            venue.IsVenue = true;
            if (VenueMatcher.IsVague(sourceName) || sourceName!.Trim().Length > 300)
            {
                return;
            }

            var alias = sourceName.Trim();
            var key = VenueMatcher.Normalize(alias);
            var known = venue.Aliases.Select(a => VenueMatcher.Normalize(a.Alias)).Append(VenueMatcher.Normalize(venue.Name));
            if (key.Length > 0 && !known.Contains(key))
            {
                venue.Aliases.Add(new VenueAlias { Alias = alias });
            }
        }
    }
}
