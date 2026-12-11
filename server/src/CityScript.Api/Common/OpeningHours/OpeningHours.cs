using System.Text.RegularExpressions;

namespace CityScript.Api.Common.OpeningHours;

/// <summary>
/// Розібрані години роботи у форматі OSM <c>opening_hours</c> — базова підмножина (spec §4.4):
/// <c>24/7</c>; діапазони й переліки днів (<c>Mo-Fr</c>, <c>Sa,Su</c>); один або кілька інтервалів
/// (<c>10:00-14:00,15:00-19:00</c>), зокрема через північ (<c>18:00-02:00</c>); <c>off</c>.
/// Усе інше (<c>PH</c>, сезони, коментарі, <c>sunrise</c>…) — «години невідомі»: <see cref="TryParse"/> повертає null.
/// </summary>
/// <remarks>Час — місцевий київський; перетворення з UTC — відповідальність того, хто викликає.</remarks>
public sealed partial class OpeningHours
{
    private const int MinutesPerDay = 24 * 60;

    // Індекс — DayOfWeek (0 = неділя). Інтервали у хвилинах від початку дня; кінець може бути > 1440 (через північ).
    private readonly List<(int Start, int End)>[] _days;

    private OpeningHours(List<(int Start, int End)>[] days, bool alwaysOpen)
    {
        _days = days;
        IsAlwaysOpen = alwaysOpen;
    }

    public bool IsAlwaysOpen { get; }

    /// <summary>
    /// Розбирає рядок <c>opening_hours</c>. Повертає null, якщо рядок порожній або містить
    /// конструкції поза підтримуваною підмножиною («години невідомі»).
    /// </summary>
    public static OpeningHours? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (text == "24/7")
        {
            return new OpeningHours(EmptyWeek(), alwaysOpen: true);
        }

        var week = EmptyWeek();
        foreach (var rule in SplitRules(text))
        {
            if (!TryApplyRule(rule, week))
            {
                return null;
            }
        }

        return new OpeningHours(week, alwaysOpen: false);
    }

    /// <summary>Чи відкрито в момент <paramref name="localTime"/> (київський час).</summary>
    public bool IsOpenAt(DateTime localTime) => IsOpenDuring(localTime, TimeSpan.Zero);

    /// <summary>
    /// Чи відкрито протягом усього проміжку від <paramref name="localStart"/> тривалістю <paramref name="duration"/>
    /// (для перевірки, що заклад працює весь час візиту).
    /// </summary>
    public bool IsOpenDuring(DateTime localStart, TimeSpan duration)
    {
        if (IsAlwaysOpen)
        {
            return true;
        }

        var minute = localStart.Hour * 60 + localStart.Minute;
        var need = (int)Math.Ceiling(duration.TotalMinutes);
        var today = (int)localStart.DayOfWeek;
        var yesterday = (today + 6) % 7;

        // Інтервали сьогодні або «хвіст» учорашнього інтервалу, що триває після півночі.
        foreach (var (start, end) in _days[today])
        {
            if (start <= minute && minute < end && minute + need <= end)
            {
                return true;
            }
        }

        foreach (var (start, end) in _days[yesterday])
        {
            var shifted = minute + MinutesPerDay;
            if (end > MinutesPerDay && start <= shifted && shifted < end && shifted + need <= end)
            {
                return true;
            }
        }

        return false;
    }

    private static List<(int Start, int End)>[] EmptyWeek() =>
        Enumerable.Range(0, 7).Select(_ => new List<(int, int)>()).ToArray();

    // Правила розділяються «;», а також «,» перед новим селектором днів після часу: «Mo-Fr 08:00-20:00, Sa 10:00-18:00».
    private static IEnumerable<string> SplitRules(string text) =>
        text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(part => AdditionalRuleSplit().Split(part))
            .Select(rule => rule.Trim())
            .Where(rule => rule.Length > 0);

    private static bool TryApplyRule(string rule, List<(int Start, int End)>[] week)
    {
        var match = RulePattern().Match(rule);
        if (!match.Success)
        {
            return false;
        }

        var days = match.Groups["days"].Success ? ParseDays(match.Groups["days"].Value) : AllDays;
        var body = match.Groups["body"].Value.Trim();

        if (body is "off" or "closed")
        {
            foreach (var day in days)
            {
                week[day].Clear();
            }

            return true;
        }

        var intervals = new List<(int, int)>();
        foreach (var range in body.Split(',', StringSplitOptions.TrimEntries))
        {
            var time = TimeRangePattern().Match(range);
            if (!time.Success)
            {
                return false;
            }

            var start = ToMinutes(time.Groups["sh"].Value, time.Groups["sm"].Value);
            var end = ToMinutes(time.Groups["eh"].Value, time.Groups["em"].Value);
            if (start >= MinutesPerDay || end > 2 * MinutesPerDay)
            {
                return false;
            }

            if (end <= start)
            {
                end += MinutesPerDay; // через північ: 18:00-02:00
            }

            intervals.Add((start, end));
        }

        // Пізніше правило для тих самих днів замінює попереднє (семантика OSM).
        foreach (var day in days)
        {
            week[day].Clear();
            week[day].AddRange(intervals);
        }

        return true;
    }

    private static readonly int[] AllDays = [0, 1, 2, 3, 4, 5, 6];

    private static readonly string[] DayNames = ["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"];

    private static int[] ParseDays(string selector)
    {
        var result = new SortedSet<int>();
        foreach (var part in selector.Split(',', StringSplitOptions.TrimEntries))
        {
            var bounds = part.Split('-');
            var from = Array.IndexOf(DayNames, bounds[0]);
            var to = bounds.Length > 1 ? Array.IndexOf(DayNames, bounds[1]) : from;

            // Діапазон може переходити через неділю: Fr-Mo.
            for (var day = from; ; day = (day + 1) % 7)
            {
                result.Add(day);
                if (day == to)
                {
                    break;
                }
            }
        }

        return [.. result];
    }

    private static int ToMinutes(string hours, string minutes) => int.Parse(hours) * 60 + int.Parse(minutes);

    private const string Day = "(?:Mo|Tu|We|Th|Fr|Sa|Su)";

    [GeneratedRegex($@"^(?:(?<days>{Day}(?:-{Day})?(?:\s*,\s*{Day}(?:-{Day})?)*)\s+)?(?<body>.+)$")]
    private static partial Regex RulePattern();

    [GeneratedRegex(@"^(?<sh>\d{1,2}):(?<sm>\d{2})\s*-\s*(?<eh>\d{1,2}):(?<em>\d{2})$")]
    private static partial Regex TimeRangePattern();

    [GeneratedRegex($@"(?<=\d)\s*,\s*(?={Day})")]
    private static partial Regex AdditionalRuleSplit();
}
