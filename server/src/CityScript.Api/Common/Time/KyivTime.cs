namespace CityScript.Api.Common.Time;

/// <summary>Перетворення між UTC (БД, API) і київським часом (години роботи).</summary>
public static class KyivTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    /// <summary>UTC → місцевий київський час.</summary>
    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>Місцевий київський час → UTC.</summary>
    public static DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);

    /// <summary>Найближчий момент, кратний 15 хв, не раніше за <paramref name="utcNow"/>.</summary>
    public static DateTime NextQuarterHour(DateTime utcNow)
    {
        var ticks = TimeSpan.FromMinutes(15).Ticks;
        return new DateTime((utcNow.Ticks + ticks - 1) / ticks * ticks, DateTimeKind.Utc);
    }
}
