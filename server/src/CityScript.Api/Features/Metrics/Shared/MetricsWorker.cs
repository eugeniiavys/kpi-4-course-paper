using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Metrics.Shared;

/// <summary>
/// Фонова задача показників (spec §4.7): раз на хвилину перевіряє, чи пора рахувати новий зріз —
/// якщо останньому більше години або з того часу з'явилися нові оцінки LLM-судді
/// (скрипт <c>build_eval_set.py</c>), — і пише його в <c>metric_snapshots</c>. Сторінка показників
/// лише читає готові зрізи, тож відкривається миттєво.
/// </summary>
public sealed class MetricsWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<MetricsWorker> logger)
    : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Metrics:WorkerEnabled", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(Tick);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (await IsDueAsync(db, DateTime.UtcNow, stoppingToken))
                {
                    await scope.ServiceProvider.GetRequiredService<MetricsCalculator>().ComputeAndSaveAsync(DateTime.UtcNow, stoppingToken);
                    logger.LogInformation("Показники якості перераховано");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Не вдалося перерахувати показники якості");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Чи потрібен новий зріз: його немає, він старший за <see cref="Interval"/> або є новіші оцінки судді.</summary>
    public static async Task<bool> IsDueAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var last = await db.MetricSnapshots.MaxAsync(m => (DateTime?)m.ComputedAt, ct);
        if (last is null || now - last >= Interval)
        {
            return true;
        }

        return await db.ScenarioJudgements.AnyAsync(j => j.CreatedAt > last, ct);
    }
}

/// <summary>Реєстрація сервісів області «Показники якості».</summary>
public static class MetricsSetup
{
    /// <summary>Калькулятор показників і фонова задача, що пише зрізи (вимикається <c>Metrics:WorkerEnabled=false</c>).</summary>
    public static IServiceCollection AddQualityMetrics(this IServiceCollection services)
    {
        services.AddScoped<MetricsCalculator>();
        services.AddHostedService<MetricsWorker>();
        return services;
    }
}
