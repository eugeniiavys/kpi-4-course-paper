using CityScript.Api.Common.Time;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>
/// Сезонність і час доби: у холодний сезон (листопад–березень) після 17:00 уже темно й холодно, тож звичайні парки
/// й оглядові майданчики у вечірні слоти не пропонуються (зауваження LLM-судді, Етап 9).
/// </summary>
public static class Seasonality
{
    public const int EveningHour = 17;

    public static readonly IReadOnlySet<string> OutdoorCategories = new HashSet<string> { "park", "viewpoint" };

    /// <summary>Холодний сезон за київським часом: листопад–березень.</summary>
    public static bool IsColdSeason(DateTime utc) => KyivTime.ToLocal(utc).Month is >= 11 or <= 3;

    /// <summary>
    /// Чи можна відвідати місце цієї категорії з моменту <paramref name="startUtc"/>: вуличне місце в холодний сезон —
    /// лише якщо візит починається до 17:00 за Києвом.
    /// </summary>
    public static bool IsSuitable(string categoryCode, DateTime startUtc) =>
        !OutdoorCategories.Contains(categoryCode)
        || !IsColdSeason(startUtc)
        || KyivTime.ToLocal(startUtc).Hour < EveningHour;
}
