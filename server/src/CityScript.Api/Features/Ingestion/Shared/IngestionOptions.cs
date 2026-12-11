namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Налаштування збору подій (секції <c>Ingestion</c> і <c>Moderation</c> конфігурації).
/// Пороги не редагуються в адмінці — лише конфігурацією (spec §3).
/// </summary>
public sealed class IngestionOptions
{
    /// <summary>Поріг упевненості, нижче якого подія йде в чергу модерації (S-06).</summary>
    public double ConfidenceThreshold { get; init; } = 0.75;

    /// <summary>Нижче цього порогу подія вважається шумом: пост позначається <c>Ignored</c>.</summary>
    public double IgnoreBelowConfidence { get; init; } = 0.45;

    /// <summary>Чи ставити планові запуски за <c>next_run_at</c> (у тестах вимкнено).</summary>
    public bool SchedulerEnabled { get; init; } = true;

    /// <summary>Пауза між HTTP-запитами до одного сайту (≥ 1 с за ТЗ).</summary>
    public TimeSpan RequestDelay { get; init; } = TimeSpan.FromSeconds(1.2);

    /// <summary>Скільки разів пробувати розібрати пост LLM, перш ніж позначити його <c>Failed</c>.</summary>
    public int MaxAttempts { get; init; } = 3;

    /// <summary>Зчитує опції з конфігурації.</summary>
    public static IngestionOptions From(IConfiguration configuration) => new()
    {
        ConfidenceThreshold = configuration.GetValue("Moderation:ConfidenceThreshold", 0.75),
        IgnoreBelowConfidence = configuration.GetValue("Moderation:IgnoreBelowConfidence", 0.45),
        SchedulerEnabled = configuration.GetValue("Ingestion:SchedulerEnabled", true),
        RequestDelay = TimeSpan.FromMilliseconds(Math.Max(1000, configuration.GetValue("Ingestion:RequestDelayMs", 1200))),
    };
}
