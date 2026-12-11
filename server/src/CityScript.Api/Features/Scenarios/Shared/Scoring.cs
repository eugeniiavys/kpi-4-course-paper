using CityScript.Api.Domain;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Ознаки місця, з яких рахується бал.</summary>
public sealed record ScoringInput(
    Interest Interest,
    string CategoryCode,
    IReadOnlyDictionary<string, float> Tags,
    int CostUah,
    bool IsCurated,
    bool IsEvent,
    bool HoursUnknown,
    string? DistrictCode);

/// <summary>
/// Бал кандидата (spec §4.1, крок 3):
/// 0.35·interest + 0.25·atmosphere + 0.15·budget_fit + 0.10·rating + 0.10·company_fit + 0.05·favorite_district.
/// </summary>
public static class Scoring
{
    public const double UnknownHoursFactor = 0.85;

    // Для сім'ї з дітьми ці категорії не пропонуємо зовсім: з nightlife лишаються кіно, боулінг, квести.
    private static readonly HashSet<string> AdultOnlyCategories = ["nightclub", "bar", "pub"];

    private static readonly Dictionary<Atmosphere, (string Main, (string Tag, double Weight)[] Related)> AtmosphereTags = new()
    {
        [Atmosphere.Romantic] = ("romantic", [("cozy", 0.6), ("quiet", 0.4)]),
        [Atmosphere.Introvert] = ("introvert", [("quiet", 0.7), ("cozy", 0.5), ("hidden_gem", 0.4)]),
        [Atmosphere.Instagrammable] = ("instagrammable", [("art", 0.5), ("historic", 0.4)]),
        [Atmosphere.HiddenGem] = ("hidden_gem", [("quiet", 0.4), ("art", 0.3)]),
    };

    private static readonly int[] PriceLevelCostUah = [0, 200, 500, 1000];

    // Місця скорботи: меморіали, кладовища, місця трагедій. «Меморіальний музей(-квартира)» сюди не належить,
    // як і Петро Могила чи Києво-Могилянська академія — тому слова, а не корінь «могил».
    private static readonly System.Text.RegularExpressions.Regex MournfulName = new(
        @"меморіал(?!ьн)|меморіальн\w*\s+знак|загибл|загинул|полегл|\bжертв|репресован|розстріл|голодомор|бабин\w*\s+яр|кладовищ|цвинтар|некропол|склеп"
        + @"|братськ\w*\s+могил|курган безсмертя|вічної слави|невідом\w+\s+солдат|стіна плачу|стіна пам|небесн\w+\s+сотн"
        + @"|пам.ят[іь]\s|скорбот|memorial|cemetery",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // В описі — лише однозначні ознаки: шаблонне «Пам'ятник або меморіал» з описів Haiku не рахується,
    // «пожертви» — не «жертви».
    private static readonly System.Text.RegularExpressions.Regex MournfulDescription = new(
        @"(?<!або )меморіал(?!ьн)|меморіальн\w*\s+знак|полегл|могил[аіу]\b|цвинтар|кладовищ|поховано|надгроб|розстріл|\bжертв|загибл|некропол|алеї праведників",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // Пам'ятники героям і воїнам — теж меморіали; але парк чи сквер, названий на їхню честь, — звичайна зелена зона.
    private static readonly System.Text.RegularExpressions.Regex HeroesName = new(
        @"геро(?:їв|ям)\b|воїн|захисник",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Чи можна пропонувати місце цій анкеті взагалі: родині — без барів і клубів; для романтичної та «інстаграмної»
    /// атмосфери — без меморіалів, кладовищ і місць трагедій (<paramref name="name"/> — назва місця або майданчика).
    /// </summary>
    public static bool IsAllowed(ScenarioParams p, string categoryCode, string? name = null, string? description = null) =>
        !(p.Company == Company.Family && AdultOnlyCategories.Contains(categoryCode))
        && !(p.Atmosphere is Atmosphere.Romantic or Atmosphere.Instagrammable && name is not null
             && IsMournful(name, categoryCode, description));

    /// <summary>Меморіал, кладовище чи місце трагедії — за назвою й описом (окремого поля в схемі немає).</summary>
    public static bool IsMournful(string name, string categoryCode, string? description = null) =>
        MournfulName.IsMatch(name)
        || (!IsGreenSpace(categoryCode) && HeroesName.IsMatch(name))
        // Наголоси з Вікіпедії («Моги́ла») розривають слово — прибираємо їх перед пошуком.
        || (description is not null && MournfulDescription.IsMatch(description.Replace("\u0301", "")));

    /// <summary>Орієнтовна вартість на людину: середній чек або оцінка за ціновим рівнем.</summary>
    public static int EstimateCost(int? avgCheckUah, short priceLevel) =>
        avgCheckUah ?? PriceLevelCostUah[Math.Clamp((int)priceLevel, 0, 3)];

    /// <summary>Бал 0–1.</summary>
    public static double Score(ScenarioParams p, ScoringInput c, IReadOnlySet<string>? favoriteDistricts = null)
    {
        var score = 0.35 * InterestFit(p, c)
                    + 0.25 * AtmosphereFit(p.Atmosphere, c.Tags)
                    + 0.15 * BudgetFit(p, c.CostUah)
                    + 0.10 * Rating(c)
                    + 0.10 * CompanyFit(p, c)
                    + 0.05 * (c.DistrictCode is not null && favoriteDistricts?.Contains(c.DistrictCode) == true ? 1 : 0);
        return c.HoursUnknown ? score * UnknownHoursFactor : score;
    }

    // Обов'язкову «кухню» в довгому сценарії гарантує планувальник, тож бонусу за неї тут немає:
    // інакше кав'ярні поруч витісняють місця обраного інтересу.
    private static double InterestFit(ScenarioParams p, ScoringInput c) => p.Interests.Contains(c.Interest) ? 1 : 0.15;

    /// <summary>
    /// Заклад харчування для лімітів і порядку маршруту: «кухня» завжди, бар/паб — лише коли
    /// <paramref name="barsAreFood"/> (не обрано нічне життя).
    /// </summary>
    public static bool IsFoodPlace(string categoryCode, Interest interest, bool barsAreFood) =>
        interest == Interest.Food || (barsAreFood && categoryCode is "bar" or "pub");

    /// <summary>Парк, сквер чи природне місце — для ліміту «зелених» точок у маршруті з кількома інтересами.</summary>
    public static bool IsGreenSpace(string categoryCode) => categoryCode is "park" or "nature";

    private static double AtmosphereFit(Atmosphere atmosphere, IReadOnlyDictionary<string, float> tags)
    {
        var (main, related) = AtmosphereTags[atmosphere];
        var fit = tags.GetValueOrDefault(main);
        foreach (var (tag, weight) in related)
        {
            fit = (float)Math.Max(fit, weight * tags.GetValueOrDefault(tag));
        }

        return fit;
    }

    private static double BudgetFit(ScenarioParams p, int cost)
    {
        if (p.BudgetPerPerson is not { } budget)
        {
            return 1;
        }

        if (budget == 0)
        {
            return cost == 0 ? 1 : 0;
        }

        double perPoint = (double)budget / p.PointCount;
        return cost <= perPoint ? 1 : Math.Max(0, 1 - (cost - perPoint) / perPoint);
    }

    // Оцінок користувачів ще немає (Етап 6) — апріорний рейтинг: кураторські місця перевірені вручну.
    private static double Rating(ScoringInput c) => c.IsCurated ? 0.8 : c.IsEvent ? 0.6 : 0.5;

    private static double CompanyFit(ScenarioParams p, ScoringInput c)
    {
        bool Has(string tag) => c.Tags.GetValueOrDefault(tag) >= 0.5f;

        return p.Company switch
        {
            Company.Family when AdultOnlyCategories.Contains(c.CategoryCode) => 0,
            Company.Family => Has("with_kids") ? 1 : Has("loud") ? 0.3 : 0.5,
            Company.Couple => Has("romantic") || c.CategoryCode == "viewpoint" ? 1 : Has("loud") ? 0.3 : 0.5,
            Company.Friends => Has("lively") || Has("live_music") || c.Interest == Interest.Nightlife ? 1
                : Has("quiet") ? 0.3 : 0.5,
            Company.Solo => Has("introvert") || Has("quiet") || Has("cozy") ? 1
                : Has("loud") || c.CategoryCode == "nightclub" ? 0.2 : 0.5,
            _ => 0.5,
        };
    }
}
