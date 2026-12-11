namespace CityScript.Api.Domain;

/// <summary>
/// Зріз одного показника якості (spec §4.7, C-20): фонова задача раз на годину додає по рядку на кожен показник —
/// з цих рядків будуються сторінка показників (UI-16) і експорт CSV за період (A-28).
/// </summary>
public sealed class MetricSnapshot : Entity
{
    public required string MetricCode { get; set; }

    public double? Value { get; set; } // null — ще немає даних для обчислення

    public double Target { get; set; }

    public int SampleSize { get; set; }

    public DateTime ComputedAt { get; set; }
}

/// <summary>
/// Оцінка релевантності сценарію LLM-суддею (GEN-08, spec §4.8): 1–5 і коментарі за критеріями анкети.
/// Записує скрипт <c>scripts/build_eval_set.py</c>.
/// </summary>
public sealed class ScenarioJudgement : Entity
{
    public Guid ScenarioId { get; set; }

    public required string Model { get; set; }

    public short Score { get; set; }

    public string Reasons { get; set; } = "{}"; // jsonb: {company|interest|atmosphere|budget|time: {ok, comment}}

    public string? Summary { get; set; }

    public string? BatchId { get; set; }
}
