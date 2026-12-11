using CityScript.Api.Domain;
using CityScript.Api.Infrastructure.Routing;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Обмеження побудови маршруту.</summary>
public sealed record BuildOptions(
    DateTime StartAtUtc,
    int DurationMinutes,
    int? Budget,
    int PointCount,
    bool RequireFood,
    bool RequireEvent)
{
    public int BeamWidth { get; init; } = 8;

    public int MaxWalkMinutes { get; init; } = 20;

    public int MaxWaitMinutes { get; init; } = 30;

    public int MaxPerCategory { get; init; } = 2;

    public int DefaultEventMinutes { get; init; } = 120;

    public double WalkPenaltyPerMinute { get; init; } = 0.02;

    // Відчутний бонус за ще не покритий обраний інтерес: інакше beam набирає точки найсильнішого інтересу,
    // а решту лишає на останні кроки, коли поруч може не бути відкритих місць.
    public double UncoveredInterestBonus { get; init; } = 0.4;

    // Інтереси, кожен з яких має бути хоча б в одній точці (лише ті, що є серед кандидатів).
    public IReadOnlyList<Interest> CoverInterests { get; init; } = [];

    public bool BarsAreFood { get; init; } = true;

    public double EarlyFoodPenalty { get; init; } = 0.3;

    public int MaxFoodStops => Math.Max(1, DurationMinutes / 120);

    // Перехід у сусідній район до 10 хв — без штрафу; довший — легкий штраф за кожну хвилину понад,
    // щоб маршрут не тікав углиб іншого району. Події не штрафуються: прикордонна подія не має зривати генерацію.
    public int FreeCrossDistrictWalkMinutes { get; init; } = 10;

    public double CrossDistrictPenaltyPerMinute { get; init; } = 0.02;

    // Заповнення обраної тривалості: бонус пропорційний заповненій частці часу, а маршрут, що навіть після
    // подовження перебувань займає < 75 % часу, штрафується — тоді beam бере повніший варіант, якщо такий є.
    public double FillBonus { get; init; } = 0.5;

    public double MinFillRatio { get; init; } = 0.75;

    public double UnderfillPenalty { get; init; } = 0.3;

    // Перша зупинка на їжу (на бажаній позиції) на довгому маршруті з ненульовим бюджетом:
    // 4–6-годинні прогулянки не мають бути голодними.
    public double FoodBonus { get; init; } = 0.4;

    public bool WantsFoodBonus => DurationMinutes >= 240 && Budget is not 0;

    // Друга, відмінна зупинка на їжу на 5–6-годинному маршруті (кав'ярня в першій половині, ресторан — у другій):
    // лише з ненульовим бюджетом, що вміщає обидва заклади (перевіряє фільтр бюджету beam).
    public bool WantsSecondFood => DurationMinutes >= 300 && Budget is not 0;

    public double SecondFoodBonus { get; init; } = 0.35;

    // Між початками двох зупинок на їжу — не менше 2 год.
    public int MinFoodGapMinutes { get; init; } = 120;

    // Ліміт парків і скверів (ScenarioParams.MaxGreenStops); null — лише загальний ліміт на категорію.
    public int? MaxGreenStops { get; init; }

    /// <summary>Бажана позиція першого закладу харчування на маршруті з <paramref name="n"/> точок.</summary>
    // Їжа — ближче до кінця; у довгому сценарії (від 6 год) — уже з середини; якщо закладів буде два — перший
    // уже на 2-й точці (twoFoodStops: друга їжа бажана й у пулі є щонайменше два заклади).
    public int PreferredFirstFoodIndex(int n, bool twoFoodStops = false) =>
        twoFoodStops ? 1 : DurationMinutes >= 360 ? (n - 1) / 2 : (n + 1) / 2;

    // Тривалість може перевищити обрану не більш ніж на 10 % (показник «дотримання обмежень»).
    public DateTime DeadlineUtc => StartAtUtc.AddMinutes(DurationMinutes * 1.1);
}

/// <summary>Точка побудованого маршруту; <see cref="Candidate"/> — індекс у списку кандидатів.</summary>
public sealed record PlannedStop(int Candidate, DateTime ArriveUtc, DateTime StartUtc, int StayMinutes, double WalkSeconds, double WalkMeters);

/// <summary>Побудований варіант сценарію.</summary>
public sealed record PlannedRoute(IReadOnlyList<PlannedStop> Stops, double Objective, int TotalCost)
{
    public DateTime EndUtc => Stops[^1].StartUtc.AddMinutes(Stops[^1].StayMinutes);
}

/// <summary>
/// Beam search (spec §4.1, кроки 5–6). Матриця: індекс 0 — старт, кандидат i — індекс i + 1.
/// </summary>
/// <remarks>
/// Заклади харчування: не першою точкою, не два поспіль, не більше одного на 2 год, бажано ближче до кінця;
/// на 5–6-годинному маршруті — друга, іншої категорії, не раніше ніж за 2 год після першої.
/// Парків і скверів — не більше <see cref="BuildOptions.MaxGreenStops"/>. Візит до місця з годинами роботи
/// закінчується щонайменше за 20 хв до закриття (<see cref="StayLimits.ClosingBufferMinutes"/>).
/// Кожен обраний інтерес (<see cref="BuildOptions.CoverInterests"/>) отримує хоча б одну точку, якщо вистачає місць.
/// Варіанти будуються по черзі: кожен наступний може мати спільними з кожним попереднім не більше половини
/// точок — так три варіанти гарантовано відрізняються ≥ 50 %. Якщо повний маршрут із N точок не складається
/// (мало відкритих місць поруч), пробуємо N − 1 … 2; якщо маршрут займає менше 75 % обраного часу — N + 1 … 6.
/// Перша точка — завжди в обраному районі (<see cref="Candidate.IsInSelectedDistrict"/>), наступні можуть бути
/// прикордонними, якщо перехід вкладається в ліміт ходьби.
/// </remarks>
public static class ScenarioPlanner
{
    // Бонус, щоб маршрут із обов'язковою подією вигравав у beam, щойно подія стає досяжною.
    private const double RequiredEventBonus = 1.0;

    private const double MaxStretch = 1.5;

    private const int MaxPoints = 6;

    // Перед подією перебування можна скоротити до 2/3 розрахункового, але не менше ніж до 30 хв.
    private const double MinShrink = 2.0 / 3;

    private const int MinShortenedStay = 30;

    /// <summary>До <paramref name="variants"/> різних маршрутів, найкращий — першим.</summary>
    public static IReadOnlyList<PlannedRoute> BuildVariants(
        IReadOnlyList<Candidate> candidates, RouteMatrix matrix, BuildOptions options, int variants = 3)
    {
        var result = new List<PlannedRoute>();
        for (var v = 0; v < variants; v++)
        {
            PlannedRoute? route = null;
            for (var n = options.PointCount; n >= 2 && route is null; n--)
            {
                route = Beam(candidates, matrix, options, n, result);
            }

            if (route is null)
            {
                break;
            }

            route = Stretch(candidates, matrix, options, route);

            // Помітно коротший за обраний час маршрут — пробуємо більше точок (не понад 6 і не довше дедлайну).
            for (var more = route.Stops.Count + 1; Fill(route, options) < options.MinFillRatio && more <= MaxPoints; more++)
            {
                if (Beam(candidates, matrix, options, more, result) is { } longer
                    && Stretch(candidates, matrix, options, longer) is var stretched
                    && Fill(stretched, options) > Fill(route, options))
                {
                    route = stretched;
                }
            }

            result.Add(route);
        }

        return result;
    }

    private static PlannedRoute? Beam(
        IReadOnlyList<Candidate> candidates, RouteMatrix matrix, BuildOptions o, int n, List<PlannedRoute> previous)
    {
        var previousSets = previous.Select(r => r.Stops.Select(s => s.Candidate).ToHashSet()).ToList();
        var maxOverlap = n / 2;
        var twoFood = o.WantsSecondFood && o.MaxFoodStops >= 2 && candidates.Count(c => IsFood(c, o)) >= 2;
        var preferredFood = o.PreferredFirstFoodIndex(n, twoFood);
        var beam = new List<State> { State.Initial(o.StartAtUtc) };

        for (var step = 0; step < n; step++)
        {
            var next = new List<State>();
            foreach (var state in beam)
            {
                var remaining = n - state.Stops.Count;
                var needFood = o.RequireFood && !state.HasFood(candidates, o);
                var needEvent = o.RequireEvent && !state.HasEvent(candidates);
                var uncovered = o.CoverInterests.Where(x => !state.Covers(candidates, x)).ToList();
                // Кав'ярня закриває і «кухню», і інтерес «локальна кухня» — рахуємо один раз.
                var mandatory = uncovered.Count + (needFood && !uncovered.Contains(Interest.Food) ? 1 : 0) + (needEvent ? 1 : 0);
                var last = state.Stops.Count == 0 ? 0 : state.Stops[^1].Candidate + 1;
                var lastIsFood = state.Stops.Count > 0 && IsFood(candidates[state.Stops[^1].Candidate], o);
                var foodCount = state.CountFood(candidates, o);
                var lastFoodStart = state.LastFoodStart(candidates, o);
                var greenCount = state.CountGreen(candidates);

                for (var i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    var food = IsFood(c, o);
                    var useful = (needFood && food) || (needEvent && c.IsEvent) || uncovered.Contains(c.Interest);
                    if (state.Uses(i)
                        || (state.Stops.Count == 0 && !c.IsInSelectedDistrict)
                        || (remaining <= mandatory && !useful)
                        || (food && ((state.Stops.Count == 0 && n > 1) || lastIsFood || foodCount >= o.MaxFoodStops))
                        || (o.MaxGreenStops is { } maxGreen && !c.IsEvent && Scoring.IsGreenSpace(c.CategoryCode) && greenCount >= maxGreen)
                        || (c.IsEvent && state.HasEvent(candidates))
                        || state.CountCategory(candidates, c.CategoryCode) >= o.MaxPerCategory
                        || (o.Budget is { } budget && state.Cost + c.CostUah > budget)
                        || previousSets.Any(set => state.Overlap(set) + (set.Contains(i) ? 1 : 0) > maxOverlap))
                    {
                        continue;
                    }

                    var from = state;
                    var stop = TryVisit(c, i, from.TimeUtc, matrix.Seconds[last, i + 1], matrix.Meters[last, i + 1], o);
                    if (stop is null && c.FixedStartUtc is { } eventStart && state.Stops.Count > 0)
                    {
                        // До події завчасно — довше побути в попередньому місці, а не чекати під дверима > 30 хв;
                        // запізнюємось — коротше (не менше 2/3 розрахункового часу), щоб встигнути на початок.
                        var arrive = state.TimeUtc.AddSeconds(matrix.Seconds[last, i + 1]);
                        var shift = arrive > eventStart
                            ? -(int)Math.Ceiling((arrive - eventStart).TotalMinutes)
                            : (int)Math.Ceiling((eventStart - arrive).TotalMinutes - o.MaxWaitMinutes);
                        from = AdjustLast(candidates, state, shift);
                        stop = from is null ? null
                            : TryVisit(c, i, from.TimeUtc, matrix.Seconds[last, i + 1], matrix.Meters[last, i + 1], o);
                        if (stop is null && shift > 0)
                        {
                            // Подія ще нескоро — розподіляємо очікування на всі попередні точки (до 1.5× кожна).
                            (from, stop) = SpreadWait(candidates, matrix, state, c, i, shift, o);
                        }
                    }

                    // Друга їжа — не раніше ніж за 2 год після початку першої.
                    if (stop is null || (food && lastFoodStart is { } firstFood && stop.StartUtc < firstFood.AddMinutes(o.MinFoodGapMinutes)))
                    {
                        continue;
                    }

                    var walkMinutes = stop.WalkSeconds / 60;
                    var objective = from!.Objective + c.Score - o.WalkPenaltyPerMinute * walkMinutes
                                    + (needEvent && c.IsEvent ? RequiredEventBonus : 0)
                                    + (uncovered.Contains(c.Interest) ? o.UncoveredInterestBonus : 0)
                                    - (food && state.Stops.Count < preferredFood ? o.EarlyFoodPenalty : 0)
                                    // Лише на бажаній позиції: інакше beam хапає кав'ярню першим же кроком.
                                    + (food && o.WantsFoodBonus && foodCount == 0 && state.Stops.Count >= preferredFood
                                        ? o.FoodBonus : 0)
                                    + (food && twoFood && foodCount == 1
                                       && !state.HasCategory(candidates, c.CategoryCode) ? o.SecondFoodBonus : 0)
                                    - (!c.IsInSelectedDistrict && !c.IsEvent
                                        ? o.CrossDistrictPenaltyPerMinute * Math.Max(0, walkMinutes - o.FreeCrossDistrictWalkMinutes)
                                        : 0);
                    var candidate = from.With(stop, c.CostUah, objective);
                    objective += o.FillBonus * (FillShare(candidate.TimeUtc, o) - FillShare(from.TimeUtc, o));
                    if (candidate.Stops.Count == n && ProjectedFill(candidates, candidate, o) < o.MinFillRatio)
                    {
                        objective -= o.UnderfillPenalty;
                    }

                    next.Add(candidate.WithObjective(objective));
                }
            }

            // Перестановки тих самих точок — один стан (лишаємо найкращий порядок), інакше beam забивається дублями.
            var ranked = next
                .GroupBy(s => s.Key)
                .Select(g => g.OrderByDescending(s => s.Objective).First())
                .OrderByDescending(s => s.Objective)
                .ThenBy(s => s.Key, StringComparer.Ordinal)
                .ToList();
            beam = ranked.Take(o.BeamWidth).ToList();

            // Половину ширини резервуємо для станів, де «кухня» вже є: інакше beam лишає лише ті, що
            // відкладають її на кінець, а ввечері кав'ярні вже зачинені.
            if (o.RequireFood)
            {
                beam = beam.Union(ranked.Where(s => s.HasFood(candidates, o)).Take(o.BeamWidth / 2)).ToList();
            }

            // Так само для обов'язкової події: інакше beam лишає лише найкращі за балом стани, що вже проминули її
            // початок або пішли в інший бік. Резерв — стани з подією, далі ті, від яких до досяжної події найближче.
            if (o.RequireEvent)
            {
                beam = beam.Union(ranked
                    .Select(s => (State: s, Seconds: s.HasEvent(candidates) ? 0 : SecondsToReachableEvent(candidates, matrix, s, o)))
                    .Where(x => x.Seconds is not null)
                    .OrderBy(x => x.Seconds)
                    .Take(o.BeamWidth / 2)
                    .Select(x => x.State)).ToList();
            }

            if (beam.Count == 0)
            {
                return null;
            }
        }

        // Якщо точок менше, ніж обраних інтересів, — найбільше покриття, далі найкраща ціль (порядок beam).
        var best = beam
            .Where(s => (!o.RequireFood || s.HasFood(candidates, o)) && (!o.RequireEvent || s.HasEvent(candidates)))
            .OrderByDescending(s => o.CoverInterests.Count(x => s.Covers(candidates, x)))
            .FirstOrDefault();
        return best is null ? null : new PlannedRoute(best.Stops, best.Objective, best.Cost);
    }

    private static PlannedStop? TryVisit(
        Candidate c, int index, DateTime fromUtc, double walkSeconds, double walkMeters, BuildOptions o, double stayFactor = 1)
    {
        if (walkSeconds > o.MaxWalkMinutes * 60)
        {
            return null;
        }

        var arrive = fromUtc.AddSeconds(walkSeconds);
        DateTime start;
        int stay;
        if (c.FixedStartUtc is { } fixedStart)
        {
            if (arrive > fixedStart || fixedStart - arrive > TimeSpan.FromMinutes(o.MaxWaitMinutes))
            {
                return null;
            }

            start = fixedStart;
            stay = c.VisitMinutes > 0 ? c.VisitMinutes : o.DefaultEventMinutes;
        }
        else
        {
            start = arrive;
            if (!Seasonality.IsSuitable(c.CategoryCode, start))
            {
                return null;
            }

            stay = (int)Math.Round(c.VisitMinutes * stayFactor);
            if (c.MaxStayMinutes is { } max)
            {
                stay = Math.Min(stay, Math.Max(max, c.VisitMinutes));
            }

            if (!StayLimits.FitsOpeningHours(c.Hours, start, stay))
            {
                return null;
            }
        }

        return start.AddMinutes(stay) > o.DeadlineUtc
            ? null
            : new PlannedStop(index, arrive, start, stay, walkSeconds, walkMeters);
    }

    // Подовжує (deltaMinutes > 0) або скорочує (< 0) перебування в останній точці, щоб вчасно прийти на подію.
    private static State? AdjustLast(IReadOnlyList<Candidate> candidates, State state, int deltaMinutes)
    {
        var last = state.Stops[^1];
        var c = candidates[last.Candidate];
        var stay = last.StayMinutes + deltaMinutes;
        if (deltaMinutes == 0 || c.IsEvent || stay > c.VisitMinutes * MaxStretch || stay > c.MaxStayMinutes
            || stay < Math.Max(MinShortenedStay, (int)Math.Ceiling(c.VisitMinutes * MinShrink))
            || !StayLimits.FitsOpeningHours(c.Hours, last.StartUtc, stay))
        {
            return null;
        }

        return state.ReplaceLast(last with { StayMinutes = stay });
    }

    // Подовжує всі попередні перебування однаковим множником (до 1.5×), щоб прийти на подію не раніше ніж
    // за 30 хв до початку; перераховує часи прибуття. (null, null) — не вийшло.
    private static (State? From, PlannedStop? Stop) SpreadWait(
        IReadOnlyList<Candidate> candidates, RouteMatrix matrix, State state, Candidate e, int eventIndex, int extraMinutes, BuildOptions o)
    {
        var flexible = state.Stops.Where(s => !candidates[s.Candidate].IsEvent).Sum(s => s.StayMinutes);
        if (flexible == 0 || state.HasEvent(candidates))
        {
            return (null, null);
        }

        for (var extra = extraMinutes; extra < extraMinutes + o.MaxWaitMinutes; extra += 5)
        {
            var factor = 1 + (double)extra / flexible;
            if (factor > MaxStretch)
            {
                break;
            }

            var stops = new List<PlannedStop>();
            var time = o.StartAtUtc;
            var last = 0;
            foreach (var s in state.Stops)
            {
                var c = candidates[s.Candidate];
                var stay = Math.Min((int)Math.Round(s.StayMinutes * factor), (int)(c.VisitMinutes * MaxStretch));
                if (c.MaxStayMinutes is { } max)
                {
                    stay = Math.Min(stay, Math.Max(max, s.StayMinutes));
                }

                var walk = matrix.Seconds[last, s.Candidate + 1];
                var start = time.AddSeconds(walk);
                if (!Seasonality.IsSuitable(c.CategoryCode, start) || !StayLimits.FitsOpeningHours(c.Hours, start, stay))
                {
                    stops.Clear();
                    break;
                }

                stops.Add(s with { ArriveUtc = start, StartUtc = start, StayMinutes = stay });
                time = start.AddMinutes(stay);
                last = s.Candidate + 1;
            }

            if (stops.Count == 0)
            {
                continue;
            }

            var from = state.WithStops(stops);
            var stop = TryVisit(e, eventIndex, from.TimeUtc, matrix.Seconds[last, eventIndex + 1], matrix.Meters[last, eventIndex + 1], o);
            if (stop is not null)
            {
                return (from, stop);
            }
        }

        return (null, null);
    }

    // Пішки до найближчої події, на яку ще можна встигнути (з урахуванням можливого скорочення останнього
    // перебування); null — жодної.
    private static double? SecondsToReachableEvent(
        IReadOnlyList<Candidate> candidates, RouteMatrix matrix, State state, BuildOptions o)
    {
        var last = state.Stops.Count == 0 ? 0 : state.Stops[^1].Candidate + 1;
        var slack = state.Stops.Count == 0 ? 0 : state.Stops[^1].StayMinutes * (1 - MinShrink);
        var earliest = state.TimeUtc.AddMinutes(-slack);
        double? best = null;
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c.FixedStartUtc is { } start && !state.Uses(i)
                && start >= earliest.AddSeconds(matrix.Seconds[last, i + 1])
                && start.AddMinutes(c.VisitMinutes > 0 ? c.VisitMinutes : o.DefaultEventMinutes) <= o.DeadlineUtc
                && (best is null || matrix.Seconds[last, i + 1] < best))
            {
                best = matrix.Seconds[last, i + 1];
            }
        }

        return best;
    }

    // Якщо маршрут коротший за обраний час — подовжуємо перебування (до 1.5×), щоб не лишати порожні години.
    private static PlannedRoute Stretch(
        IReadOnlyList<Candidate> candidates, RouteMatrix matrix, BuildOptions o, PlannedRoute route)
    {
        var used = (route.EndUtc - o.StartAtUtc).TotalMinutes;
        var flexible = route.Stops.Where(s => !candidates[s.Candidate].IsEvent).Sum(s => s.StayMinutes);
        if (flexible == 0 || used >= o.DurationMinutes)
        {
            return route;
        }

        // Повний коефіцієнт може не влізти (години роботи, округлення хвилин на дедлайні) — тоді пробуємо менший,
        // а не лишаємо маршрут зовсім неподовженим: саме так раніше виходили сценарії на 60 % обраного часу.
        var target = o with { DurationMinutes = o.DurationMinutes * 10 / 11 };
        for (var factor = Math.Min(MaxStretch, 1 + (o.DurationMinutes - used) / flexible); factor > 1; factor -= 0.05)
        {
            if (TryStretch(candidates, matrix, target, route, factor) is { } stretched)
            {
                return stretched;
            }
        }

        return route;
    }

    private static PlannedRoute? TryStretch(
        IReadOnlyList<Candidate> candidates, RouteMatrix matrix, BuildOptions target, PlannedRoute route, double factor)
    {
        var stops = new List<PlannedStop>();
        var time = target.StartAtUtc;
        var last = 0;
        foreach (var s in route.Stops)
        {
            var stop = TryVisit(candidates[s.Candidate], s.Candidate, time,
                matrix.Seconds[last, s.Candidate + 1], matrix.Meters[last, s.Candidate + 1], target, factor);
            if (stop is null)
            {
                return null;
            }

            stops.Add(stop);
            time = stop.StartUtc.AddMinutes(stop.StayMinutes);
            last = s.Candidate + 1;
        }

        return route with { Stops = stops };
    }

    private static double FillShare(DateTime timeUtc, BuildOptions o) =>
        Math.Clamp((timeUtc - o.StartAtUtc).TotalMinutes / o.DurationMinutes, 0, 1);

    private static double Fill(PlannedRoute route, BuildOptions o) => FillShare(route.EndUtc, o);

    // Частка обраного часу, яку маршрут займе після Stretch (подовження перебувань до 1.5× і StayLimits).
    private static double ProjectedFill(IReadOnlyList<Candidate> candidates, State state, BuildOptions o)
    {
        var extra = state.Stops.Where(s => !candidates[s.Candidate].IsEvent).Sum(s =>
        {
            var c = candidates[s.Candidate];
            var max = (int)Math.Round(c.VisitMinutes * MaxStretch);
            if (c.MaxStayMinutes is { } limit)
            {
                max = Math.Min(max, Math.Max(limit, c.VisitMinutes));
            }

            return Math.Max(0, max - s.StayMinutes);
        });
        return FillShare(state.TimeUtc.AddMinutes(extra), o);
    }

    private static bool IsFood(Candidate c, BuildOptions o) =>
        !c.IsEvent && Scoring.IsFoodPlace(c.CategoryCode, c.Interest, o.BarsAreFood);

    private sealed class State
    {
        private State(IReadOnlyList<PlannedStop> stops, DateTime timeUtc, int cost, double objective)
        {
            Stops = stops;
            TimeUtc = timeUtc;
            Cost = cost;
            Objective = objective;
            Key = string.Join(',', stops.Select(s => s.Candidate).Order());
        }

        public IReadOnlyList<PlannedStop> Stops { get; }

        public DateTime TimeUtc { get; }

        public int Cost { get; }

        public double Objective { get; }

        public string Key { get; }

        /// <summary>Порожній маршрут на момент старту.</summary>
        public static State Initial(DateTime startUtc) => new([], startUtc, 0, 0);

        /// <summary>Новий стан з доданою точкою, вартістю й оцінкою.</summary>
        public State With(PlannedStop stop, int cost, double objective) =>
            new([.. Stops, stop], stop.StartUtc.AddMinutes(stop.StayMinutes), Cost + cost, objective);

        /// <summary>Той самий маршрут з іншою оцінкою.</summary>
        public State WithObjective(double objective) => new(Stops, TimeUtc, Cost, objective);

        /// <summary>Стан з переобчисленими точками (час завершення — за останньою).</summary>
        public State WithStops(IReadOnlyList<PlannedStop> stops) =>
            new(stops, stops[^1].StartUtc.AddMinutes(stops[^1].StayMinutes), Cost, Objective);

        /// <summary>Стан із заміненою останньою точкою.</summary>
        public State ReplaceLast(PlannedStop stop) =>
            new([.. Stops.Take(Stops.Count - 1), stop], stop.StartUtc.AddMinutes(stop.StayMinutes), Cost, Objective);

        /// <summary>Чи вже використано кандидата.</summary>
        public bool Uses(int candidate) => Stops.Any(s => s.Candidate == candidate);

        /// <summary>Скільки точок збігається з іншим набором кандидатів (для різноманітності варіантів).</summary>
        public int Overlap(HashSet<int> other) => Stops.Count(s => other.Contains(s.Candidate));

        /// <summary>Чи є на маршруті заклад харчування.</summary>
        public bool HasFood(IReadOnlyList<Candidate> all, BuildOptions o) => Stops.Any(s => IsFood(all[s.Candidate], o));

        /// <summary>Кількість закладів харчування на маршруті.</summary>
        public int CountFood(IReadOnlyList<Candidate> all, BuildOptions o) => Stops.Count(s => IsFood(all[s.Candidate], o));

        /// <summary>Чи покриває маршрут інтерес.</summary>
        public bool Covers(IReadOnlyList<Candidate> all, Interest interest) => Stops.Any(s => all[s.Candidate].Interest == interest);

        /// <summary>Чи є на маршруті подія.</summary>
        public bool HasEvent(IReadOnlyList<Candidate> all) => Stops.Any(s => all[s.Candidate].IsEvent);

        /// <summary>Кількість точок категорії.</summary>
        public int CountCategory(IReadOnlyList<Candidate> all, string category) =>
            Stops.Count(s => all[s.Candidate].CategoryCode == category);

        /// <summary>Чи є точка категорії.</summary>
        public bool HasCategory(IReadOnlyList<Candidate> all, string category) => CountCategory(all, category) > 0;

        /// <summary>Кількість парків і скверів.</summary>
        public int CountGreen(IReadOnlyList<Candidate> all) =>
            Stops.Count(s => !all[s.Candidate].IsEvent && Scoring.IsGreenSpace(all[s.Candidate].CategoryCode));

        /// <summary>Початок останнього закладу харчування або null.</summary>
        public DateTime? LastFoodStart(IReadOnlyList<Candidate> all, BuildOptions o) =>
            Stops.LastOrDefault(s => IsFood(all[s.Candidate], o))?.StartUtc;
    }
}
