using System.Globalization;
using System.Text;
using System.Text.Json;
using CityScript.Api.Common.Questionnaire;
using CityScript.Api.Infrastructure.Llm;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Що знає опис про варіант: назви, категорії й теги точок і довжину пішого шляху.</summary>
public sealed record VariantSummary(IReadOnlyList<(string Name, string Category, IReadOnlyList<string> Tags)> Points, double WalkMeters);

/// <summary>Назва й опис атмосфери варіанта.</summary>
public sealed record VariantText(string Title, string Atmosphere);

/// <summary>
/// Опис атмосфери (G-08): один виклик Haiku на всі варіанти з таймаутом 8 с. Будь-яка помилка
/// чи прострочення — шаблон, щоб не затримувати генерацію (GEN-07).
/// </summary>
public sealed class AtmosphereWriter(ILlmClient llm, ILogger<AtmosphereWriter> logger, TimeSpan? timeout = null)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;

    private const string SystemPrompt = """
        You write short Ukrainian titles and mood descriptions for walking leisure scenarios in Kyiv.
        For each scenario, in the given order, return:
        - title: 2–5 words in Ukrainian, evocative, no quotes, no emoji, not just a list of place names;
        - atmosphere: 1–2 sentences in Ukrainian (max 220 characters) describing the mood of the walk,
          based only on the given places, categories and tags. Do not invent facts, prices or opening hours.
        Titles of different scenarios must differ.
        """;

    private static readonly JsonElement Schema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "variants": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": { "title": { "type": "string" }, "atmosphere": { "type": "string" } },
                "required": ["title", "atmosphere"],
                "additionalProperties": false
              }
            }
          },
          "required": ["variants"],
          "additionalProperties": false
        }
        """).RootElement.Clone();

    /// <summary>Тексти в порядку варіантів; для кожного невдалого — шаблон.</summary>
    public async Task<IReadOnlyList<VariantText>> DescribeAsync(
        ScenarioParams p, IReadOnlyList<VariantSummary> variants, CancellationToken ct)
    {
        var templates = variants.Select(v => Template(p, v)).ToList();
        if (variants.Count == 0)
        {
            return templates;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_timeout);
        try
        {
            var json = await llm.CompleteJsonAsync(
                new LlmJsonRequest(SystemPrompt, BuildUserMessage(p, variants), Schema, MaxTokens: 800, Timeout: _timeout),
                deadline.Token);
            var items = json.GetProperty("variants").EnumerateArray().ToList();
            return templates.Select((template, i) =>
            {
                if (i >= items.Count)
                {
                    return template;
                }

                var title = items[i].GetProperty("title").GetString()?.Trim();
                var text = items[i].GetProperty("atmosphere").GetString()?.Trim();
                return string.IsNullOrEmpty(title) || title.Length > 80 || string.IsNullOrEmpty(text) || text.Length > 400
                    ? template
                    : new VariantText(title, text);
            }).ToList();
        }
        catch (Exception ex) when (ex is LlmException or OperationCanceledException or KeyNotFoundException or InvalidOperationException
                                   && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Опис атмосфери: шаблон замість LLM ({reason})", ex.GetType().Name);
            return templates;
        }
    }

    /// <summary>Шаблон spec §4.1: «{інтерес} + {атмосфера}: {n} місць, {км} км пішки».</summary>
    public static VariantText Template(ScenarioParams p, VariantSummary v)
    {
        var km = (v.WalkMeters / 1000).ToString("0.0", CultureInfo.GetCultureInfo("uk-UA"));
        var title = v.Points.Count >= 2 ? $"Від «{v.Points[0].Name}» до «{v.Points[^1].Name}»" : InterestsLabel(p);
        if (title.Length > 80)
        {
            title = $"{InterestsLabel(p)}: {v.Points.Count} {Places(v.Points.Count)}";
        }

        return new VariantText(title,
            $"{InterestsLabel(p)} + {QuestionnaireOptions.Label(p.Atmosphere).ToLowerInvariant()}: "
            + $"{v.Points.Count} {Places(v.Points.Count)}, {km} км пішки.");
    }

    // «Культура», «Культура, природа»; сценарії до мультивибору — «Прогулянка».
    private static string InterestsLabel(ScenarioParams p) => p.Interests.Count == 0
        ? "Прогулянка"
        : string.Join(", ", p.Interests.Select((x, i) => i == 0
            ? QuestionnaireOptions.Label(x)
            : QuestionnaireOptions.Label(x).ToLowerInvariant()));

    private static string Places(int n) => n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? "місця" : n == 1 ? "місце" : "місць";

    private static string BuildUserMessage(ScenarioParams p, IReadOnlyList<VariantSummary> variants)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Company: {p.Company}. Interests: {InterestsLabel(p)}. "
                      + $"Mood: {QuestionnaireOptions.Label(p.Atmosphere)}. Duration: {p.DurationHours} h.");
        for (var i = 0; i < variants.Count; i++)
        {
            sb.AppendLine($"Scenario {i + 1} ({variants[i].WalkMeters / 1000:0.0} km on foot):");
            foreach (var (name, category, tags) in variants[i].Points)
            {
                sb.AppendLine($"- {name} ({category}){(tags.Count > 0 ? "; tags: " + string.Join(", ", tags) : "")}");
            }
        }

        return sb.ToString();
    }
}
