using System.Text.RegularExpressions;
using CityScript.Api.Domain;

namespace CityScript.Api.Common.Places;

/// <summary>
/// Зовнішні посилання й фото локації для DTO каталогу, картки й точок сценарію.
/// Окремих колонок сайту й Instagram немає: обидва лежать у <c>locations.source_url</c>
/// (OSM <c>website</c>/<c>contact:website</c>/<c>contact:instagram</c> або кураторський CSV), тож тип визначається за хостом.
/// </summary>
public static partial class LocationLinks
{
    /// <summary>Сайт і Instagram з <c>source_url</c>; некоректне значення дає (null, null).</summary>
    public static (string? WebsiteUrl, string? InstagramUrl) From(string? sourceUrl)
    {
        if (string.IsNullOrWhiteSpace(sourceUrl))
        {
            return (null, null);
        }

        var instagram = NormalizeInstagram(sourceUrl);
        return instagram is not null ? (null, instagram) : (NormalizeWebsite(sourceUrl), null);
    }

    /// <summary>
    /// <c>https://instagram.com/&lt;handle&gt;</c> з URL Instagram (з www, параметрами, слешем у кінці) або з голого
    /// «@handle»; null, якщо це не Instagram.
    /// </summary>
    public static string? NormalizeInstagram(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();
        string? handle = null;
        var url = InstagramUrl().Match(value);
        if (url.Success)
        {
            handle = url.Groups["handle"].Value;
        }
        else if (value.StartsWith('@') || Handle().IsMatch(value) && !value.Contains('.'))
        {
            // Голий нікнейм (як у тезі OSM contact:instagram); з крапкою без @ — швидше домен сайту.
            handle = value.TrimStart('@');
        }

        if (handle is null || !Handle().IsMatch(handle) || ReservedPaths.Contains(handle))
        {
            return null;
        }

        return "https://instagram.com/" + handle;
    }

    /// <summary>Абсолютний http(s)-URL сайту; домен без схеми доповнюється <c>https://</c>.</summary>
    public static string? NormalizeWebsite(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim().Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries)[0];
        if (!value.Contains("://", StringComparison.Ordinal))
        {
            value = "https://" + value;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.Host.Contains('.')
            ? uri.ToString()
            : null;
    }

    /// <summary>URL усіх збережених фото в порядку <c>photo_paths</c> (порожні й повторні шляхи пропускаються).</summary>
    public static IReadOnlyList<string> PhotoUrls(Location l) => l.PhotoPaths
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(p => "/uploads/" + p.Trim().TrimStart('/'))
        .Distinct()
        .ToList();

    private static readonly HashSet<string> ReservedPaths = new(StringComparer.OrdinalIgnoreCase) { "p", "reel", "explore", "stories", "accounts" };

    [GeneratedRegex(@"^(?:https?://)?(?:www\.|m\.)?instagram\.com/(?<handle>[^/?#\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex InstagramUrl();

    [GeneratedRegex(@"^[A-Za-z0-9._]{1,30}$")]
    private static partial Regex Handle();
}
