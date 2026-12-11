using System.Text.RegularExpressions;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Очищення назви майданчика з афіші перед зіставленням з <c>locations.name</c> і <c>venue_aliases</c>:
/// без уточнень залу чи сцени («(Велика зала)», «МЦКМ. Камерна сцена»), без хвостів «м. Київ» / «, Київ»,
/// без лапок усіх типів і зайвих пробілів.
/// </summary>
public static partial class VenueNameNormalizer
{
    /// <summary>Очищена назва; регістр зберігається.</summary>
    public static string Clean(string name)
    {
        var s = Quotes().Replace(Apostrophes().Replace(name, ""), " ");
        s = HallParenthesis().Replace(s, " ");
        s = HallSuffix().Replace(s, "");
        s = CityParenthesis().Replace(s, " ");
        s = CityTail().Replace(s, "");
        return Spaces().Replace(s, " ").Trim().TrimEnd('.', ',', ';', ':', '-', '—', '–').Trim();
    }

    /// <summary>
    /// Варіанти для пошуку: очищена назва, а якщо в ній лишилися дужки («МЦКМ (Жовтневий палац)») —
    /// ще й назва без дужок і (якщо <paramref name="includeInner"/>) вміст дужок окремо. Для довідника вміст дужок
    /// не береться: «(ТРЦ Gulliver)» у двох закладах інакше став би спільним ключем.
    /// </summary>
    public static IReadOnlyList<string> Variants(string name, bool includeInner = true)
    {
        var clean = Clean(name);
        var variants = new List<string> { clean };
        var inner = AnyParenthesis().Matches(clean).Select(m => m.Groups[1].Value.Trim()).Where(v => v.Length > 0).ToList();
        if (inner.Count > 0)
        {
            variants.Add(Spaces().Replace(AnyParenthesis().Replace(clean, " "), " ").Trim());
            if (includeInner)
            {
                variants.AddRange(inner);
            }
        }

        return variants.Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    [GeneratedRegex("[«»\"“”„‟]")]
    private static partial Regex Quotes();

    // Апостроф усередині слова («Кав'ярня», «Pepper's») прибирається без пробілу; одинарні лапки навколо — теж.
    [GeneratedRegex("['’‘`ʼ]")]
    private static partial Regex Apostrophes();

    // «(Велика зала)», «(Камерна сцена)», «(Малий зал)», «(2 поверх)» — уточнення всередині майданчика.
    [GeneratedRegex(@"\s*\([^()]*\b(?:зал|зала|зали|залу|сцена|сцени|stage|hall|фоє|поверх)\b[^()]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HallParenthesis();

    // «МЦКМ. КАМЕРНА СЦЕНА», «Філармонія, Колонна зала».
    [GeneratedRegex(@"\s*(?:[.,:;—–]|\s-)\s*(?:\p{L}+\s+)?(?:зал|зала|сцена|stage)\b.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HallSuffix();

    [GeneratedRegex(@"\s*\(\s*(?:м\.\s*)?(?:київ|kyiv|kiev)\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CityParenthesis();

    // Лише після коми чи «м.»: «Арена Київ» — частина назви, а «…, Київ» і «… м. Київ» — хвіст адреси.
    [GeneratedRegex(@"(?:\s*,\s*(?:м\.\s*|місто\s+)?|\s+(?:м\.|місто)\s*)(?:київ|kyiv|kiev)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CityTail();

    [GeneratedRegex(@"\(([^()]*)\)")]
    private static partial Regex AnyParenthesis();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
