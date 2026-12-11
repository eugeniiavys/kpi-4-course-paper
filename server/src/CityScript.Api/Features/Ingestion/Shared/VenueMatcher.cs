using System.Text.RegularExpressions;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Зіставлення назви майданчика з довідником (S-07, S-10): лише локації з <c>is_venue = true</c> і
/// <c>status = Published</c> та їхні <c>venue_aliases</c>. Спершу точний збіг нормалізованих назв,
/// потім триграмна схожість <c>pg_trgm</c> ≥ <see cref="MatchSimilarity"/>.
/// </summary>
public sealed partial class VenueMatcher(AppDbContext db)
{
    public const double MatchSimilarity = 0.6;

    // Нижче порогу зіставлення, але достатньо, щоб запропонувати модератору.
    public const double SuggestSimilarity = 0.3;

    private static readonly HashSet<string> StopWords =
    [
        "клуб", "club", "театр", "theatre", "theater", "кафе", "бар", "bar", "простір", "арт", "space", "галерея", "gallery",
        "концерт", "хол", "hall", "холл", "київ", "києва", "києві", "kyiv", "kiev", "м", "у", "в", "the", "національний",
        "національна", "україни", "музей", "museum", "центр", "center", "centre", "сцена", "stage",
    ];

    private static readonly string[] VaguePhrases =
    [
        "у центрі", "в центрі", "центр міста", "центр києва", "секрет", "уточн", "після реєстрації", "повідом", "онлайн",
        "online", "tba", "по всьому", "різні локації", "весь київ",
    ];

    private List<(Guid Id, string Name, Interest Interest, List<string> Keys)>? _venues;

    /// <summary>Результат: <see cref="IsMatch"/> — схожість ≥ <see cref="MatchSimilarity"/>; інакше лише підказка.</summary>
    public sealed record Match(Guid LocationId, string Name, Interest Interest, double Similarity)
    {
        /// <summary>Чи можна вважати майданчик знайденим.</summary>
        public bool IsMatch => Similarity >= MatchSimilarity;
    }

    /// <summary>
    /// Шукає майданчик. Null — назва розмита («у центрі Києва», «секретна локація») або нічого схожого немає.
    /// </summary>
    public async Task<Match?> FindAsync(string? venueName, CancellationToken ct)
    {
        if (IsVague(venueName))
        {
            return null;
        }

        var venues = _venues ??= await LoadAsync(ct);
        var queries = Keys(venueName!).ToArray();
        var exact = venues.FirstOrDefault(v => queries.Any(v.Keys.Contains));
        if (exact.Name is not null)
        {
            return new Match(exact.Id, exact.Name, exact.Interest, 1.0);
        }

        var best = await db.Database.SqlQuery<TrgmRow>($"""
            SELECT l.id AS "Id",
                   GREATEST(MAX(similarity(l.name, q.text)),
                            COALESCE(MAX(similarity(a.alias::text, q.text)), 0))::float8 AS "Similarity"
            FROM locations l
            CROSS JOIN unnest({queries}) AS q(text)
            LEFT JOIN venue_aliases a ON a.location_id = l.id
            WHERE l.is_venue AND l.status = 'Published'
            GROUP BY l.id
            ORDER BY 2 DESC
            LIMIT 1
            """).ToListAsync(ct);

        if (best.Count == 0 || best[0].Similarity < SuggestSimilarity)
        {
            return null;
        }

        var venue = venues.First(v => v.Id == best[0].Id);
        return new Match(venue.Id, venue.Name, venue.Interest, best[0].Similarity);
    }

    /// <summary>Чи назва майданчика надто розмита, щоб її зіставляти.</summary>
    public static bool IsVague(string? venueName)
    {
        if (string.IsNullOrWhiteSpace(venueName))
        {
            return true;
        }

        var lower = venueName.Trim().ToLowerInvariant();
        return Normalize(lower).Length < 2 || VaguePhrases.Any(p => lower.Contains(p, StringComparison.Ordinal));
    }

    /// <summary>Нормалізація: нижній регістр, без лапок і розділових знаків, без типових слів («клуб», «театр»…).</summary>
    public static string Normalize(string name)
    {
        var s = NonWord().Replace(name.ToLowerInvariant().Replace('’', '\'').Replace("'", ""), " ");
        return string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !StopWords.Contains(w)));
    }

    /// <summary>
    /// Ключі для зіставлення: кожен варіант очищеної назви (<see cref="VenueNameNormalizer.Variants"/>) у нижньому
    /// регістрі й після <see cref="Normalize"/>. Для назви з афіші <paramref name="includeInner"/> = true, для довідника — false.
    /// </summary>
    public static IEnumerable<string> Keys(string name, bool includeInner = true) =>
        VenueNameNormalizer.Variants(name, includeInner)
            .SelectMany(v => new[] { v.ToLowerInvariant(), Normalize(v) })
            .Where(k => k.Length > 0)
            .Distinct();

    private async Task<List<(Guid, string, Interest, List<string>)>> LoadAsync(CancellationToken ct)
    {
        var rows = await db.Locations.AsNoTracking()
            .Where(l => l.IsVenue && l.Status == LocationStatus.Published)
            .Select(l => new { l.Id, l.Name, l.Category!.Interest, Aliases = l.Aliases.Select(a => a.Alias).ToList() })
            .ToListAsync(ct);
        return rows.Select(r => (r.Id, r.Name, r.Interest, r.Aliases.Append(r.Name).SelectMany(n => Keys(n, includeInner: false)).Distinct().ToList())).ToList();
    }

    private sealed record TrgmRow(Guid Id, double Similarity);

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex NonWord();
}
