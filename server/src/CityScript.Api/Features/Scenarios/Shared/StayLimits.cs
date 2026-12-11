using CityScript.Api.Common.Time;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>
/// Адаптивне обмеження часу візиту однієї точки за тривалістю сценарію (spec §4.1): у коротких прогулянках
/// одне місце не має з'їдати половину часу. Театри, кінотеатри й події з фіксованим часом не обмежуються.
/// </summary>
public static class StayLimits
{
    /// <summary>Розрахунковий час візиту: ≤ 2 год — 45 хв, 3 год — 60 хв, 4–5 год — 75 хв, довше — без обмеження.</summary>
    public static int? BaseCap(int durationHours) => durationHours switch
    {
        <= 2 => 45,
        <= 3 => 60,
        <= 5 => 75,
        _ => null,
    };

    /// <summary>Межа для подовження перебування, коли маршрут коротший за обраний час: ≤ 3 год — 60 хв, 4–5 год — 75 хв.</summary>
    public static int? HardCap(int durationHours) => durationHours switch
    {
        <= 3 => 60,
        <= 5 => 75,
        _ => null,
    };

    /// <summary>Чи категорія має реальну тривалість, яку не можна скорочувати (вистава, сеанс).</summary>
    public static bool IsExempt(string categoryCode) => categoryCode is "theatre" or "cinema";

    /// <summary>Розрахунковий час візиту локації в сценарії заданої тривалості.</summary>
    public static int VisitMinutes(string categoryCode, int visitMinutes, int durationHours) =>
        !IsExempt(categoryCode) && BaseCap(durationHours) is { } cap ? Math.Min(visitMinutes, cap) : visitMinutes;

    /// <summary>Найбільше допустиме перебування після подовження (null — обмежує лише множник 1.5).</summary>
    public static int? MaxStayMinutes(string categoryCode, int durationHours) =>
        IsExempt(categoryCode) ? null : HardCap(durationHours);

    /// <summary>Запас до закриття: візит має закінчуватися щонайменше за 20 хв до зачинення (каса, остання замовлення).</summary>
    public const int ClosingBufferMinutes = 20;

    /// <summary>
    /// Чи вміщується візит у години роботи разом із запасом до закриття; невідомі години (null) і 24/7 — завжди так.
    /// </summary>
    public static bool FitsOpeningHours(Common.OpeningHours.OpeningHours? hours, DateTime startUtc, int stayMinutes) =>
        hours is null || hours.IsAlwaysOpen
        || hours.IsOpenDuring(KyivTime.ToLocal(startUtc), TimeSpan.FromMinutes(stayMinutes + ClosingBufferMinutes));
}
