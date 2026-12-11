using CityScript.Api.Domain;

namespace CityScript.Api.Common.Questionnaire;

/// <summary>Варіант відповіді анкети: значення для API, підпис українською й іконка lucide-react.</summary>
public sealed record QuestionnaireOption<T>(T Value, string Label, string Icon);

/// <summary>Варіанти 6 кроків анкети (requirements, питання 7) — одне джерело для <c>/meta</c> і шаблонних описів.</summary>
public static class QuestionnaireOptions
{
    public static readonly QuestionnaireOption<Company>[] Companies =
    [
        new(Company.Solo, "Сам(а)", "user"),
        new(Company.Couple, "Пара", "heart"),
        new(Company.Friends, "Друзі", "users"),
        new(Company.Family, "Сім'я з дітьми", "baby"),
    ];

    public static readonly QuestionnaireOption<Interest>[] Interests =
    [
        new(Interest.History, "Історичні пам'ятки", "landmark"),
        new(Interest.Culture, "Культура", "palette"),
        new(Interest.Architecture, "Архітектура", "building-2"),
        new(Interest.Food, "Локальна кухня", "utensils"),
        new(Interest.Nature, "Природа", "trees"),
        new(Interest.Nightlife, "Розваги та нічне життя", "party-popper"),
    ];

    public static readonly QuestionnaireOption<Atmosphere>[] Atmospheres =
    [
        new(Atmosphere.Romantic, "Романтика", "sparkles"),
        new(Atmosphere.Introvert, "Для інтровертів", "book-open"),
        new(Atmosphere.Instagrammable, "Інстаграмні місця", "camera"),
        new(Atmosphere.HiddenGem, "Приховані місця", "gem"),
    ];

    public static readonly QuestionnaireOption<int?>[] Budgets =
    [
        new(0, "Безкоштовно", "gift"),
        new(500, "До 500 ₴", "coins"),
        new(1500, "До 1 500 ₴", "wallet"),
        new(3000, "До 3 000 ₴", "banknote"),
        new(null, "Без обмежень", "infinity"),
    ];

    public static readonly QuestionnaireOption<int>[] Durations =
    [
        new(2, "2 год", "clock-2"),
        new(4, "4 год", "clock-4"),
        new(6, "6 год", "clock-6"),
        new(8, "Цілий день", "sun"),
    ];

    public static readonly QuestionnaireOption<WantEvent>[] WantEvents =
    [
        new(WantEvent.Yes, "Так", "ticket"),
        new(WantEvent.Any, "Неважливо", "shuffle"),
        new(WantEvent.No, "Ні", "x"),
    ];

    /// <summary>Підпис інтересу.</summary>
    public static string Label(Interest interest) => Interests.First(o => o.Value == interest).Label;

    /// <summary>Підпис атмосфери.</summary>
    public static string Label(Atmosphere atmosphere) => Atmospheres.First(o => o.Value == atmosphere).Label;
}
