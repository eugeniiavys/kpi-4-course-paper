using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Geo;
using CityScript.Api.Common.RateLimiting;
using CityScript.Api.Common.Time;
using CityScript.Api.Common.Validation;
using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Routing;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CityScript.Api.Features.Scenarios.GenerateScenarios;

/// <summary>Зріз «Генерація сценаріїв» (G-02, G-06…G-08, spec §4.1): <c>POST /api/scenarios/generate</c>.</summary>
public sealed class GenerateScenarios : IFeatureEndpoint
{
    public const string NoMatchingEvents = "no_matching_events";

    public const string NotEnoughPlaces = "not_enough_places";

    // Подія-якір: скільки найкращих подій пробувати, де їх шукати й коли старт не треба переносити.
    private const int MaxAnchors = 2;

    private const double AnchorSearchRadiusMeters = 8000;

    private const double AnchorNearStartMeters = 1200;

    /// <summary>Старт: точка (геопозиція або клік на карті) або район.</summary>
    public sealed record StartRequest(double? Lat, double? Lng, string? DistrictCode);

    /// <summary>Скільки інтересів можна обрати на кроці 2 анкети.</summary>
    public const int MaxInterests = 3;

    /// <summary>Відповіді анкети; null у <see cref="BudgetPerPerson"/> — «без обмежень».</summary>
    public sealed record Request(
        Company? Company,
        IReadOnlyList<Interest>? Interests,
        Atmosphere? Atmosphere,
        int? BudgetPerPerson,
        int? DurationHours,
        WantEvent? WantEvent,
        StartRequest? Start,
        DateTime? StartAt);

    public sealed record Response(IReadOnlyList<ScenarioDto> Variants, string? Notice);

    /// <summary>Перевірки NFR-06, що не потребують БД.</summary>
    public sealed class Validator : AbstractValidator<Request>
    {
        /// <summary>Правила валідації.</summary>
        public Validator()
        {
            RuleFor(r => r.Company).NotNull().WithMessage("Оберіть, з ким ви йдете").IsInEnum();
            RuleFor(r => r.Interests).NotEmpty().WithMessage("Оберіть, що вас цікавить");
            RuleFor(r => r.Interests!).Must(x => x.Count <= MaxInterests && x.Distinct().Count() == x.Count)
                .When(r => r.Interests is { Count: > 0 }).WithErrorCode("out_of_range")
                .WithMessage($"Оберіть від 1 до {MaxInterests} різних інтересів");
            RuleForEach(r => r.Interests).IsInEnum();
            RuleFor(r => r.Atmosphere).NotNull().WithMessage("Оберіть атмосферу").IsInEnum();
            RuleFor(r => r.BudgetPerPerson).InclusiveBetween(0, 20_000).WithErrorCode("out_of_range")
                .WithMessage("Бюджет має бути від 0 до 20 000 грн");
            RuleFor(r => r.DurationHours).NotNull().WithMessage("Оберіть тривалість")
                .InclusiveBetween(1, 12).WithErrorCode("out_of_range").WithMessage("Тривалість має бути від 1 до 12 годин");
            RuleFor(r => r.WantEvent).IsInEnum();
            RuleFor(r => r.Start).NotNull().WithMessage("Оберіть точку старту або район");
            RuleFor(r => r.Start!).Must(s => (s.Lat is not null && s.Lng is not null) ^ !string.IsNullOrWhiteSpace(s.DistrictCode))
                .When(r => r.Start is not null).WithErrorCode("invalid_start")
                .WithMessage("Вкажіть або координати старту, або район");
            RuleFor(r => r.Start!).Must(s => KyivGeo.IsInBounds(s.Lat!.Value, s.Lng!.Value))
                .When(r => r.Start is { Lat: not null, Lng: not null }).WithErrorCode("outside_kyiv")
                .WithMessage("Точка старту має бути в межах Києва");
            RuleFor(r => r.StartAt).Must(t => t is null || (t.Value.ToUniversalTime() >= DateTime.UtcNow.AddHours(-1)
                                                            && t.Value.ToUniversalTime() <= DateTime.UtcNow.AddDays(30)))
                .WithErrorCode("out_of_range").WithMessage("Час старту — від зараз до 30 днів наперед");
        }
    }

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/scenarios/generate", (Request request, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                handler.HandleAsync(request, user.UserId(), ct))
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitingSetup.GeneratePolicy)
            .WithName("GenerateScenarios")
            .WithTags("Scenarios")
            .WithSummary("Згенерувати три варіанти сценарію за анкетою")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    /// <summary>Кандидати → матриця OSRM → beam search → геометрія → опис → збереження.</summary>
    public sealed class Handler(
        AppDbContext db,
        CandidateLoader loader,
        IRoutingClient routing,
        AtmosphereWriter writer,
        ILogger<Handler> logger)
    {
        /// <summary>
        /// Генерує до трьох варіантів. Варіанти зберігаються тимчасово без власника — і для гостя, і для користувача;
        /// власником сценарій стає після «Зберегти» (U-08).
        /// </summary>
        public async Task<IResult> HandleAsync(Request request, Guid? userId, CancellationToken ct)
        {
            var stopwatch = Stopwatch.StartNew();
            var start = await ResolveStartAsync(request.Start!, ct);
            if (start is null)
            {
                return ApiProblems.Validation([request.Start!.DistrictCode is null
                    ? new FieldError("start", "outside_kyiv", "Точка старту має бути в межах Києва")
                    : new FieldError("start.districtCode", "not_found", "Такого району немає")]);
            }

            var p = new ScenarioParams(request.Company!.Value, request.Interests!, request.Atmosphere!.Value,
                request.BudgetPerPerson, request.DurationHours!.Value, request.WantEvent ?? WantEvent.Any,
                start.Value.Lat, start.Value.Lng, request.Start!.DistrictCode,
                request.StartAt?.ToUniversalTime() ?? KyivTime.NextQuarterHour(DateTime.UtcNow));

            Plan? plan = null;
            if (p.WantEvent == WantEvent.Yes && request.Start!.DistrictCode is { } eventDistrict
                && await AnchoredPlanAsync(p, start.Value, eventDistrict, ct) is { } anchored)
            {
                (plan, p, start) = anchored;
            }

            plan ??= await PlanAsync(p, start.Value, partialInterests: false, ct);
            if (plan.Routes.Count == 0 && request.Start!.DistrictCode is { } district
                && await DenseStartAsync(district, ct) is { } dense && dense != start.Value)
            {
                // М'який фолбек: центр мас окраїнного району часто там, де в межах 20 хв пішки майже нічого немає, —
                // стартуємо з найщільнішого скупчення місць того самого району.
                logger.LogInformation("Генерація: старт району {district} перенесено в щільнішу точку", district);
                p = p with { StartLat = dense.Lat, StartLng = dense.Lng };
                start = dense;
                plan = await PlanAsync(p, dense, partialInterests: false, ct);
            }

            if (plan.Routes.Count == 0 && p.Interests.Count > 1)
            {
                // Останній крок — маршрут лише з частиною обраних інтересів (краще, ніж жодного).
                plan = await PlanAsync(p, start.Value, partialInterests: true, ct);
            }

            var (pool, matrix, routes, notice) = plan;
            if (routes.Count == 0)
            {
                logger.LogInformation("Генерація: жодного маршруту ({count} кандидатів)", pool.Count);
                await SaveRequestAsync(p, userId, stopwatch, matrix.IsApproximate, ct);
                return Results.Ok(new Response([], NotEnoughPlaces));
            }

            var paths = new List<RoutePath>();
            foreach (var route in routes)
            {
                paths.Add(await RouteAsync([start.Value, .. route.Stops.Select(s => pool[s.Candidate].Point)], ct));
            }

            var texts = await writer.DescribeAsync(p, await SummarizeAsync(pool, routes, ct), ct);
            var approximate = matrix.IsApproximate || paths.Any(x => x.IsApproximate);
            var requestId = await SaveRequestAsync(p, userId, stopwatch, approximate, ct);

            var scenarios = routes.Select((route, i) => ToScenario(p, pool, route, paths[i], texts[i], requestId, approximate)).ToList();
            db.Scenarios.AddRange(scenarios);
            await db.SaveChangesAsync(ct);

            var variants = await ScenarioReader.LoadDtosAsync(db, scenarios.Select(s => s.Id).ToList(), userId, ct);
            logger.LogInformation("Генерація: {count} варіантів за {ms} мс, кандидатів {pool}, орієнтовно={approximate}",
                variants.Count, stopwatch.ElapsedMilliseconds, pool.Count, approximate);
            return Results.Ok(new Response(variants, notice));
        }

        private sealed record Plan(List<Candidate> Pool, RouteMatrix Matrix, IReadOnlyList<PlannedRoute> Routes, string? Notice);

        /// <summary>
        /// Кандидати → матриця → маршрути з поступовим послабленням: без обов'язкової події, без обов'язкової «кухні»,
        /// а з <paramref name="partialInterests"/> — ще й без обов'язкового покриття кожного обраного інтересу.
        /// </summary>
        private async Task<Plan> PlanAsync(ScenarioParams p, GeoPoint start, bool partialInterests, CancellationToken ct)
        {
            var all = await loader.LoadAsync(p, new CandidateQuery(start, p.RadiusMeters, p.StartAt,
                p.StartAt.AddHours(p.DurationHours), p.WantEvent != WantEvent.No, new HashSet<Guid>())
            {
                // Район задано — кандидати з району й прикордонні з буфера сусідніх (перша точка — лише з району).
                DistrictCode = p.StartDistrictCode,
                EventBufferMeters = p.WantEvent == WantEvent.Yes ? CandidateLoader.EventBufferMeters : null,
            }, ct);
            var pool = CandidatePool.Select(all, start, p);

            string? notice = null;
            var requireEvent = p.WantEvent == WantEvent.Yes;
            if (requireEvent && !pool.Any(c => c.IsEvent))
            {
                (notice, requireEvent) = (NoMatchingEvents, false);
            }

            var matrix = await TableAsync([start, .. pool.Select(c => c.Point)], ct);
            var options = new BuildOptions(p.StartAt, p.DurationHours * 60, p.BudgetPerPerson, p.PointCount, p.RequiresFood, requireEvent)
            {
                // Лише інтереси, для яких є кандидати в межах бюджету: з бюджетом 0 безкоштовних кав'ярень немає,
                // і обов'язкове покриття «їжі» зробило б будь-який маршрут неможливим.
                CoverInterests = p.Interests
                    .Where(i => pool.Any(c => c.Interest == i && (p.BudgetPerPerson is null || c.CostUah <= p.BudgetPerPerson)))
                    .ToList(),
                BarsAreFood = p.BarsAreFood,
                MaxGreenStops = p.MaxGreenStops,
            };
            var routes = ScenarioPlanner.BuildVariants(pool, matrix, options);
            if (requireEvent && routes.Count == 0 && options.RequireFood)
            {
                // Подію користувач обрав явно, а обов'язкова «кухня» — лише правило генератора: спершу жертвуємо нею.
                routes = ScenarioPlanner.BuildVariants(pool, matrix, options with { RequireFood = false });
            }

            if (requireEvent && routes.Count == 0)
            {
                notice = NoMatchingEvents;
                routes = ScenarioPlanner.BuildVariants(pool, matrix, options with { RequireEvent = false });
            }

            if (routes.Count == 0 && options.RequireFood)
            {
                // Напр. ніч: до відкриття кав'ярень маршрут не дотягує — краще сценарій без їжі, ніж жодного.
                routes = ScenarioPlanner.BuildVariants(pool, matrix, options with { RequireFood = false, RequireEvent = false });
            }

            if (routes.Count == 0 && partialInterests)
            {
                routes = ScenarioPlanner.BuildVariants(pool, matrix,
                    options with { RequireFood = false, RequireEvent = false, CoverInterests = [] });
            }

            return new Plan(pool, matrix, routes, notice);
        }

        /// <summary>
        /// Подія як якір (wantEvent = yes, старт — район): найкращі за балом події району й розширеного буфера, що
        /// вміщуються у вікно, по черзі. Якщо майданчик далеко від старту (центру мас району), старт переноситься
        /// в найближчу до майданчика опубліковану локацію того самого району — маршрут будується навколо події,
        /// а не зривається через далекий центр. null — жодну подію не вдалося вмістити (звичайна генерація).
        /// </summary>
        private async Task<(Plan Plan, ScenarioParams P, GeoPoint Start)?> AnchoredPlanAsync(
            ScenarioParams p, GeoPoint start, string district, CancellationToken ct)
        {
            var deadline = p.StartAt.AddMinutes(p.DurationHours * 66);
            var events = await loader.LoadEventsAsync(p, new CandidateQuery(start, AnchorSearchRadiusMeters, p.StartAt,
                p.StartAt.AddHours(p.DurationHours), IncludeEvents: true, new HashSet<Guid>())
            {
                DistrictCode = district,
                EventBufferMeters = CandidateLoader.EventBufferMeters,
            }, ct);
            var anchors = events
                .Where(e => e.FixedStartUtc!.Value.AddMinutes(e.VisitMinutes) <= deadline)
                .OrderByDescending(e => e.Score).ThenBy(e => e.FixedStartUtc).ThenBy(e => e.Id)
                .Take(MaxAnchors)
                .ToList();

            foreach (var anchor in anchors)
            {
                var anchorStart = start.DistanceMeters(anchor.Point) <= AnchorNearStartMeters
                    ? start
                    : await NearestInDistrictAsync(district, anchor.Point, ct) ?? start;
                var anchoredParams = p with { StartLat = anchorStart.Lat, StartLng = anchorStart.Lng };
                var plan = await PlanAsync(anchoredParams, anchorStart, partialInterests: false, ct);
                if (plan.Routes.Count > 0 && plan.Notice is null)
                {
                    logger.LogInformation("Генерація: подія-якір {event}, старт за {meters:0} м від майданчика",
                        anchor.Name, anchorStart.DistanceMeters(anchor.Point));
                    return (plan, anchoredParams, anchorStart);
                }
            }

            return null;
        }

        /// <summary>Опублікована локація району, найближча до точки (не ближче 150 м — не сам майданчик).</summary>
        private async Task<GeoPoint?> NearestInDistrictAsync(string districtCode, GeoPoint point, CancellationToken ct)
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(ct);
            }

            await using var command = new NpgsqlCommand(
                """
                SELECT ST_Y(l.point::geometry), ST_X(l.point::geometry) FROM locations l
                WHERE l.district_code = @code AND l.status = 'Published'
                  AND NOT ST_DWithin(l.point, ST_SetSRID(ST_MakePoint(@lng, @lat), 4326)::geography, 150)
                ORDER BY l.point <-> ST_SetSRID(ST_MakePoint(@lng, @lat), 4326)::geography, l.id
                LIMIT 1
                """,
                connection);
            command.Parameters.AddWithValue("code", districtCode);
            command.Parameters.AddWithValue("lng", point.Lng);
            command.Parameters.AddWithValue("lat", point.Lat);
            await using var reader = await command.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct) ? new GeoPoint(reader.GetDouble(0), reader.GetDouble(1)) : null;
        }

        /// <summary>Опублікована локація району з найбільшою кількістю сусідів у радіусі 1 км; null — у районі нічого немає.</summary>
        private async Task<GeoPoint?> DenseStartAsync(string districtCode, CancellationToken ct)
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(ct);
            }

            await using var command = new NpgsqlCommand(
                """
                SELECT ST_Y(l.point::geometry), ST_X(l.point::geometry) FROM locations l
                WHERE l.district_code = @code AND l.status = 'Published'
                ORDER BY (SELECT count(*) FROM locations o WHERE o.status = 'Published' AND ST_DWithin(o.point, l.point, 1000)) DESC, l.id
                LIMIT 1
                """,
                connection);
            command.Parameters.AddWithValue("code", districtCode);
            await using var reader = await command.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct) ? new GeoPoint(reader.GetDouble(0), reader.GetDouble(1)) : null;
        }

        private async Task<GeoPoint?> ResolveStartAsync(StartRequest start, CancellationToken ct)
        {
            if (start.DistrictCode is { } code)
            {
                // Центр мас видимих локацій району — там, де є куди йти (геометричний центр Голосіївського
                // району — ліс біля Конча-Заспи). Якщо він випав за межі району — точка всередині полігону.
                var connection = (NpgsqlConnection)db.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open)
                {
                    await connection.OpenAsync(ct);
                }

                await using var command = new NpgsqlCommand(
                    """
                    SELECT ST_Y(p), ST_X(p) FROM (
                        SELECT CASE WHEN c IS NOT NULL AND ST_Covers(d.geom::geometry, c) THEN c
                                    ELSE ST_PointOnSurface(d.geom::geometry) END AS p
                        FROM districts d
                        CROSS JOIN LATERAL (
                            SELECT ST_Centroid(ST_Collect(l.point::geometry)) AS c
                            FROM locations l WHERE l.district_code = d.code AND l.status = 'Published'
                        ) lc
                        WHERE d.code = @code) t
                    """,
                    connection);
                command.Parameters.AddWithValue("code", code);
                await using var reader = await command.ExecuteReaderAsync(ct);
                return await reader.ReadAsync(ct) ? new GeoPoint(reader.GetDouble(0), reader.GetDouble(1)) : null;
            }

            // Bbox уже перевірив валідатор; тут — точна перевірка полігоном районів.
            var location = KyivGeo.CreatePoint(start.Lat!.Value, start.Lng!.Value);
            var inKyiv = await db.Districts.AnyAsync(d => d.Geom.Covers(location), ct);
            return inKyiv ? new GeoPoint(start.Lat.Value, start.Lng.Value) : null;
        }

        private async Task<RouteMatrix> TableAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
        {
            try
            {
                return await routing.TableAsync(points, ct);
            }
            catch (RoutingException ex)
            {
                logger.LogWarning("OSRM table недоступний, рахуємо по прямій: {reason}", ex.Message);
                return StraightLineRouting.Table(points);
            }
        }

        private async Task<RoutePath> RouteAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct)
        {
            try
            {
                return await routing.RouteAsync(points, ct);
            }
            catch (RoutingException ex)
            {
                logger.LogWarning("OSRM route недоступний, лінія по прямій: {reason}", ex.Message);
                return StraightLineRouting.Route(points);
            }
        }

        private async Task<List<VariantSummary>> SummarizeAsync(
            List<Candidate> pool, IReadOnlyList<PlannedRoute> routes, CancellationToken ct)
        {
            var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.NameUk, ct);
            return routes.Select(r => new VariantSummary(
                r.Stops.Select(s => pool[s.Candidate])
                    .Select(c => (c.Name, categories.GetValueOrDefault(c.CategoryCode, c.CategoryCode), c.Tags))
                    .ToList(),
                r.Stops.Sum(s => s.WalkMeters))).ToList();
        }

        private async Task<Guid> SaveRequestAsync(ScenarioParams p, Guid? userId, Stopwatch stopwatch, bool approximate, CancellationToken ct)
        {
            var log = new ScenarioRequest
            {
                UserId = userId,
                Params = JsonSerializer.Serialize(p, ScenarioJson.Options),
                DurationMs = (int)stopwatch.ElapsedMilliseconds,
                RoutingFallback = approximate,
            };
            db.ScenarioRequests.Add(log);
            await db.SaveChangesAsync(ct);
            return log.Id;
        }

        private static Scenario ToScenario(
            ScenarioParams p, List<Candidate> pool, PlannedRoute route, RoutePath path, VariantText text, Guid requestId, bool approximate) =>
            new()
            {
                RequestId = requestId,
                Title = text.Title,
                AtmosphereText = text.Atmosphere,
                Params = JsonSerializer.Serialize(p, ScenarioJson.Options),
                StartPoint = KyivGeo.CreatePoint(p.StartLat, p.StartLng),
                StartAt = p.StartAt,
                TotalMinutes = (int)Math.Round((route.EndUtc - p.StartAt).TotalMinutes),
                TotalCostUah = route.TotalCost,
                RoutingIsApproximate = approximate,
                Points = route.Stops.Select((s, position) =>
                {
                    var c = pool[s.Candidate];
                    return new ScenarioPoint
                    {
                        Position = position,
                        LocationId = c.LocationId,
                        EventId = c.EventId,
                        ArriveAt = s.StartUtc,
                        StayMinutes = s.StayMinutes,
                        WalkMinutesFromPrev = (int)Math.Round(s.WalkSeconds / 60),
                        WalkMetersFromPrev = (int)Math.Round(s.WalkMeters),
                        EstCostUah = c.CostUah,
                        MatchScore = (float)c.Score,
                        IsFixedTime = c.IsEvent,
                    };
                }).ToList(),
                Route = new ScenarioRoute
                {
                    Polyline = JsonSerializer.Serialize(GeoJsonLine.From(path.Coordinates), ScenarioJson.Options),
                },
            };
    }
}
