using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Locations.Shared;

/// <summary>
/// Поля картки локації, які адміністратор задає при створенні (A-10) і редагуванні (A-09), spec §4.4a.
/// Район не передається — визначається за полігоном.
/// </summary>
/// <param name="OpeningHours">Формат OSM <c>opening_hours</c> (підтримувана підмножина) або порожньо.</param>
/// <param name="Tags">Коди тегів атмосфери; виставлені адміністратором теги LLM не перезаписує.</param>
public sealed record LocationForm(
    string? Name,
    string? Description,
    string? CategoryCode,
    string? Address,
    double? Lat,
    double? Lng,
    string? OpeningHours,
    short? PriceLevel,
    int? AvgCheckUah,
    int? VisitMinutes,
    List<string>? Tags,
    bool IsVenue);

/// <summary>Статична валідація форми; наявність категорії, тегів і району перевіряє <see cref="LocationFormApplier"/>.</summary>
public sealed class LocationFormValidator : AbstractValidator<LocationForm>
{
    /// <summary>Правила spec §4.4a: обов'язкові назва, категорія й точка в межах Києва, ціни ≥ 0.</summary>
    public LocationFormValidator()
    {
        RuleFor(f => f.Name).NotEmpty().WithMessage("Вкажіть назву")
            .MaximumLength(300).WithMessage("Назва — до 300 символів");
        RuleFor(f => f.Description).MaximumLength(4000).WithMessage("Опис — до 4000 символів");
        RuleFor(f => f.CategoryCode).NotEmpty().WithMessage("Оберіть категорію");
        RuleFor(f => f.Address).MaximumLength(300).WithMessage("Адреса — до 300 символів");
        RuleFor(f => f.Lat).NotNull().WithMessage("Оберіть точку на карті");
        RuleFor(f => f.Lng).NotNull().WithMessage("Оберіть точку на карті");
        RuleFor(f => f).Must(f => KyivGeo.IsInBounds(f.Lat!.Value, f.Lng!.Value))
            .When(f => f.Lat is not null && f.Lng is not null)
            .OverridePropertyName("lat").WithErrorCode("out_of_kyiv").WithMessage("Точка має бути в межах Києва");
        RuleFor(f => f.OpeningHours)
            .Must(h => Common.OpeningHours.OpeningHours.TryParse(h) is not null)
            .When(f => !string.IsNullOrWhiteSpace(f.OpeningHours))
            .WithErrorCode("invalid_format").WithMessage("Формат як в OSM, напр. «Mo-Fr 09:00-18:00; Sa 10:00-16:00» або «24/7»");
        RuleFor(f => f.PriceLevel).InclusiveBetween((short)0, (short)3).WithMessage("Ціновий рівень — від 0 до 3");
        RuleFor(f => f.AvgCheckUah).GreaterThanOrEqualTo(0).WithMessage("Середній чек не може бути від'ємним")
            .LessThanOrEqualTo(100_000).WithMessage("Середній чек — до 100 000 грн");
        RuleFor(f => f.VisitMinutes).InclusiveBetween(10, 600).WithMessage("Тривалість візиту — від 10 до 600 хв");
        RuleFor(f => f.Tags).Must(t => t is null || t.Count <= 10).WithMessage("Не більше 10 тегів");
    }
}

/// <summary>Перенесення форми в сутність з перевірками, що потребують БД.</summary>
public static class LocationFormApplier
{
    /// <summary>
    /// Заповнює <paramref name="location"/> з форми. Повертає помилки полів (порожньо — успіх):
    /// невідома категорія чи тег, точка поза районами Києва, дубль ручної локації (назва + адреса).
    /// </summary>
    public static async Task<List<FieldError>> ApplyAsync(AppDbContext db, Location location, LocationForm form, CancellationToken ct)
    {
        var errors = new List<FieldError>();
        var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Code == form.CategoryCode, ct);
        if (category is null)
        {
            errors.Add(new FieldError("categoryCode", "unknown", "Невідома категорія"));
        }

        var tagCodes = (form.Tags ?? []).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToList();
        var known = await db.AtmosphereTags.Where(t => tagCodes.Contains(t.Code)).Select(t => t.Code).ToListAsync(ct);
        if (known.Count != tagCodes.Count)
        {
            errors.Add(new FieldError("tags", "unknown", "Невідомий тег атмосфери"));
        }

        var point = KyivGeo.CreatePoint(form.Lat!.Value, form.Lng!.Value);
        var district = await db.Districts.Where(d => d.Geom.Covers(point)).Select(d => d.Code).FirstOrDefaultAsync(ct);
        if (district is null)
        {
            errors.Add(new FieldError("lat", "out_of_kyiv", "Точка має бути в межах районів Києва"));
        }

        var name = form.Name!.Trim();
        var address = string.IsNullOrWhiteSpace(form.Address) ? null : form.Address.Trim();
        // Частковий UNIQUE-індекс ручних локацій (lower(name), lower(address)) — перевіряємо заздалегідь, щоб віддати 400, а не 500.
        var duplicate = location.Source == LocationSource.Manual && await db.Locations.AnyAsync(l =>
            l.Id != location.Id && l.Source == LocationSource.Manual
            && l.Name.ToLower() == name.ToLower() && l.Address!.ToLower() == address!.ToLower(), ct);
        if (duplicate)
        {
            errors.Add(new FieldError("name", "duplicate", "Місце з такою назвою й адресою вже є"));
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        location.Name = name;
        location.Description = string.IsNullOrWhiteSpace(form.Description) ? null : form.Description.Trim();
        location.CategoryCode = category!.Code;
        location.DistrictCode = district!;
        location.Address = address;
        location.Point = point;
        location.OpeningHours = string.IsNullOrWhiteSpace(form.OpeningHours) ? null : form.OpeningHours.Trim();
        location.PriceLevel = form.PriceLevel ?? category.DefaultPriceLevel;
        location.AvgCheckUah = form.AvgCheckUah;
        location.VisitMinutes = form.VisitMinutes ?? category.DefaultVisitMinutes;
        location.IsVenue = form.IsVenue;

        // Набір тегів змінено — усі теги стають адмінськими (впевненість 1.0); без змін — лишаємо як є (зокрема LLM-теги).
        var current = location.Tags.Select(t => t.TagCode).ToHashSet();
        if (!current.SetEquals(tagCodes))
        {
            location.Tags.RemoveAll(t => !tagCodes.Contains(t.TagCode));
            foreach (var tag in location.Tags)
            {
                tag.Source = TagSource.Admin;
                tag.Confidence = 1f;
            }

            foreach (var code in tagCodes.Where(c => !current.Contains(c)))
            {
                location.Tags.Add(new LocationTag { TagCode = code, Confidence = 1f, Source = TagSource.Admin });
            }

            location.AtmosphereConfidence = tagCodes.Count > 0 ? 1f : location.AtmosphereConfidence;
        }

        return errors;
    }
}
