using System.Text.Json.Serialization;
using CityScript.Api.Domain;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Перевірені відповіді анкети; зберігаються в <c>scenarios.params</c> для альтернатив і заміни точок.</summary>
public sealed record ScenarioParams(
    Company Company,
    IReadOnlyList<Interest> Interests,
    Atmosphere Atmosphere,
    int? BudgetPerPerson,
    int DurationHours,
    WantEvent WantEvent,
    double StartLat,
    double StartLng,
    string? StartDistrictCode,
    DateTime StartAt)
{
    // Сценарії, збережені до мультивибору інтересів (поле «interest»), читаються з порожнім списком.
    public IReadOnlyList<Interest> Interests { get; init; } = Interests ?? [];

    /// <summary>
    /// Цільова кількість точок: clamp(round(0.8 × год) + 1, 2, 6) (spec §4.1) — 2 год → 3, 3–4 год → 3–4, 5–6 год → 5–6.
    /// Якщо стільки не вміщується, планувальник пробує на одну менше.
    /// </summary>
    [JsonIgnore]
    public int PointCount => Math.Clamp((int)Math.Round(0.8 * DurationHours, MidpointRounding.AwayFromZero) + 1, 2, 6);

    /// <summary>Радіус пошуку кандидатів: min(1.2 км × год, 5 км).</summary>
    [JsonIgnore]
    public double RadiusMeters => Math.Min(1200.0 * DurationHours, 5000);

    /// <summary>Хоча б одна точка з «кухні», якщо сценарій від 4 год.</summary>
    [JsonIgnore]
    public bool RequiresFood => DurationHours >= 4;

    /// <summary>Не більше одного закладу харчування на кожні 2 год (мінімум один).</summary>
    [JsonIgnore]
    public int MaxFoodStops => Math.Max(1, DurationHours / 2);

    /// <summary>
    /// Не більше одного парку чи скверу на маршрут, якщо природа — не єдиний обраний інтерес (зауваження LLM-судді
    /// «забагато парків»): слоти лишаються під культуру, архітектуру чи нічне життя. null — без окремого ліміту.
    /// </summary>
    [JsonIgnore]
    public int? MaxGreenStops => Interests is [Interest.Nature] ? null : 1;

    /// <summary>Бар і паб — заклади харчування, якщо нічне життя не є метою прогулянки.</summary>
    [JsonIgnore]
    public bool BarsAreFood => !Interests.Contains(Interest.Nightlife);
}
