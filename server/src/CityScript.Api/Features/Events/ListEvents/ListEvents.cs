using System.Globalization;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Places;
using CityScript.Api.Common.Time;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Events.ListEvents;

/// <summary>
/// Зріз «Каталог подій» (U-17, U-18, NFR-26):
/// <c>GET /api/events?query=&amp;when=today|weekend|date&amp;date=&amp;interest=&amp;district=&amp;price=free|paid&amp;page=</c> —
/// лише опубліковані майбутні події (без дублікатів) з майданчиком і посиланнями на першоджерело й квитки.
/// </summary>
public sealed class ListEvents : IFeatureEndpoint
{
    public const int PageSize = 18;

    /// <summary>Період: <c>today</c>, <c>weekend</c> (найближчі сб–нд) або <c>date</c> (день з параметра <c>date</c>).</summary>
    public enum When
    {
        Any,
        Today,
        Weekend,
        Date,
    }

    /// <summary>Ціна: <c>free</c> — вхід безкоштовний, <c>paid</c> — платний (невідома ціна не потрапляє в жоден фільтр).</summary>
    public enum PriceFilter
    {
        Any,
        Free,
        Paid,
    }

    public sealed record VenueDto(Guid Id, string Name, string? Address, string DistrictCode, string DistrictName, string? PhotoUrl);

    public sealed record Item(
        Guid Id,
        string Title,
        string? Description,
        DateTime StartsAt,
        DateTime? EndsAt,
        int? PriceMin,
        int? PriceMax,
        string? ImageUrl,
        string? TicketUrl,
        string? SourceUrl,
        Interest? Interest,
        IReadOnlyList<string> AtmosphereTags,
        VenueDto? Venue,
        string? VenueName,
        string? Address);

    public sealed record Response(IReadOnlyList<Item> Items, int Total, int Page, int PageSize);

    /// <summary>Розібрані параметри запиту.</summary>
    public sealed record Filter(string? Query, When When, DateOnly? Date, Interest? Interest, string? District, PriceFilter Price, int Page);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/events", (string? query, string? when, string? date, string? interest, string? district, string? price, int? page,
                    Handler handler, CancellationToken ct) =>
            {
                var errors = new List<FieldError>();
                var w = Parse(when, When.Any, "when", errors);
                DateOnly? day = null;
                if (!string.IsNullOrWhiteSpace(date))
                {
                    if (DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    {
                        day = d;
                    }
                    else
                    {
                        errors.Add(new FieldError("date", "invalid_format", "Дата має бути у форматі РРРР-ММ-ДД."));
                    }
                }
                else if (w == When.Date)
                {
                    errors.Add(new FieldError("date", "required", "Оберіть дату."));
                }

                var i = string.IsNullOrWhiteSpace(interest) ? (Interest?)null : Parse(interest, default(Interest), "interest", errors);
                var p = Parse(price, PriceFilter.Any, "price", errors);
                return errors.Count > 0
                    ? Task.FromResult(ApiProblems.Validation(errors))
                    : handler.HandleAsync(new Filter(query, day is not null && w == When.Any ? When.Date : w, day, i, district, p, Paging.Page(page)), DateTime.UtcNow, ct);
            })
            .WithName("ListEvents")
            .WithTags("Events")
            .WithSummary("Каталог майбутніх подій")
            .Produces<Response>()
            .ProducesValidationProblem();

    private static T Parse<T>(string? value, T fallback, string field, List<FieldError> errors)
        where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && !int.TryParse(value, out _))
        {
            return parsed;
        }

        errors.Add(new FieldError(field, "invalid_value", "Невідоме значення фільтра."));
        return fallback;
    }

    /// <summary>Межі періоду в UTC за київським часом: [від; до).</summary>
    public static (DateTime From, DateTime? To) Range(When when, DateOnly? date, DateTime utcNow)
    {
        var today = DateOnly.FromDateTime(KyivTime.ToLocal(utcNow));
        DateTime Start(DateOnly d) => KyivTime.ToUtc(d.ToDateTime(TimeOnly.MinValue));
        switch (when)
        {
            case When.Today:
                return (utcNow, Start(today.AddDays(1)));
            case When.Weekend:
                // Неділя — ще ці вихідні; з понеділка по суботу — найближча субота.
                var saturday = today.DayOfWeek == DayOfWeek.Sunday ? today.AddDays(-1) : today.AddDays(((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7);
                var from = Start(saturday);
                return (from > utcNow ? from : utcNow, Start(saturday.AddDays(2)));
            case When.Date when date is { } d:
                var dayStart = Start(d);
                return (dayStart > utcNow ? dayStart : utcNow, Start(d.AddDays(1)));
            default:
                return (utcNow, null);
        }
    }

    /// <summary>Читає сторінку подій.</summary>
    public sealed class Handler(AppDbContext db)
    {
        /// <summary>Майбутні опубліковані події за фільтрами, від найближчої.</summary>
        public async Task<IResult> HandleAsync(Filter filter, DateTime utcNow, CancellationToken ct)
        {
            var (from, to) = Range(filter.When, filter.Date, utcNow);
            var q = db.Events.AsNoTracking()
                .Where(e => e.Status == EventStatus.Published && e.DuplicateOfId == null && e.StartsAt >= from)
                // Майданчик, знятий з публікації, ховає й свої події (spec §4.4d).
                .Where(e => e.VenueId == null || e.Venue!.Status == LocationStatus.Published);
            if (to is { } end)
            {
                q = q.Where(e => e.StartsAt < end);
            }

            if (!string.IsNullOrWhiteSpace(filter.Query))
            {
                var pattern = "%" + filter.Query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                q = q.Where(e => EF.Functions.ILike(e.Title, pattern, "\\")
                    || (e.Venue != null && EF.Functions.ILike(e.Venue.Name, pattern, "\\"))
                    || (e.VenueName != null && EF.Functions.ILike(e.VenueName, pattern, "\\")));
            }

            if (filter.Interest is { } interest)
            {
                q = q.Where(e => e.Interest == interest || (e.Interest == null && e.Venue != null && e.Venue.Category!.Interest == interest));
            }

            if (!string.IsNullOrWhiteSpace(filter.District))
            {
                q = q.Where(e => e.Venue != null && e.Venue.DistrictCode == filter.District);
            }

            q = filter.Price switch
            {
                PriceFilter.Free => q.Where(e => e.PriceMin == 0 && (e.PriceMax == null || e.PriceMax == 0)),
                PriceFilter.Paid => q.Where(e => e.PriceMin > 0 || e.PriceMax > 0),
                _ => q,
            };

            var total = await q.CountAsync(ct);
            var rows = await q.Include(e => e.Venue!).ThenInclude(v => v.District)
                .OrderBy(e => e.StartsAt).ThenBy(e => e.Id)
                .Skip((filter.Page - 1) * PageSize).Take(PageSize)
                .ToListAsync(ct);
            var items = rows.Select(e => new Item(
                e.Id, e.Title, e.Description, Utc(e.StartsAt), e.EndsAt is { } ends ? Utc(ends) : null, e.PriceMin, e.PriceMax,
                e.ImageUrl, e.TicketUrl, e.SourceUrl, e.Interest, e.AtmosphereTags,
                e.Venue is { } v
                    ? new VenueDto(v.Id, v.Name, v.Address, v.DistrictCode, v.District?.NameUk ?? v.DistrictCode, LocationLinks.PhotoUrls(v).FirstOrDefault())
                    : null,
                e.VenueName, e.Address)).ToList();
            return Results.Ok(new Response(items, total, filter.Page, PageSize));
        }

        private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}
