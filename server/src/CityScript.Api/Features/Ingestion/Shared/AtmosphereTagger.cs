using System.Text;
using System.Text.Json;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Пакетне тегування атмосфери локацій через Claude Haiku (spec §4.4): 20 локацій на запит,
/// вихід — теги з фіксованого списку + впевненість. Прогрес зберігається після кожного батчу,
/// тож перерваний запуск продовжує з наступної непротегованої локації.
/// </summary>
/// <remarks>
/// «Непротегована» = <c>atmosphere_confidence IS NULL</c> і немає тегів адміністратора.
/// Теги з <see cref="TagSource.Admin"/> ніколи не перезаписуються.
/// </remarks>
public sealed class AtmosphereTagger(AppDbContext db, ILlmClient llm, ILogger<AtmosphereTagger> logger)
{
    public const int BatchSize = 20;

    /// <summary>Підсумок тегування.</summary>
    /// <param name="Remaining">Скільки ще лишилось (більше 0 — якщо LLM став недоступним).</param>
    public sealed record Result(int Tagged, int Remaining, string? Error);

    /// <summary>
    /// Тегує всі непротеговані локації, батч за батчем.
    /// </summary>
    /// <param name="hints">Додаткові дані для LLM за id локації (напр. OSM-теги поточного імпорту).</param>
    /// <param name="onBatchSaved">Викликається після збереження кожного батчу з кількістю протегованих.</param>
    public async Task<Result> TagPendingAsync(
        IReadOnlyDictionary<Guid, string>? hints,
        Func<int, Task>? onBatchSaved,
        CancellationToken ct)
    {
        var tags = await db.AtmosphereTags.AsNoTracking().OrderBy(t => t.Code).ToListAsync(ct);
        var system = BuildSystemPrompt(tags);
        var schema = BuildSchema(tags.Select(t => t.Code));
        var known = tags.Select(t => t.Code).ToHashSet();
        var tagged = 0;

        while (true)
        {
            var locations = await Pending()
                .Include(l => l.Category)
                .Include(l => l.Tags)
                .OrderBy(l => l.Id)
                .Take(BatchSize * Parallelism)
                .ToListAsync(ct);

            if (locations.Count == 0)
            {
                return new Result(tagged, 0, null);
            }

            // Кілька батчів паралельно (запити до LLM), збереження — одне на групу батчів.
            var batches = locations.Chunk(BatchSize).ToList();
            var calls = batches.Select(batch => CallAsync(system, schema, batch, hints, ct)).ToList();
            var responses = await Task.WhenAll(calls);

            string? error = null;
            for (var b = 0; b < batches.Count; b++)
            {
                if (responses[b].Error is not null)
                {
                    error ??= responses[b].Error;
                    continue;
                }

                Apply(batches[b], ParseAnswers(responses[b].Json, batches[b].Length), known);
                tagged += batches[b].Length;
            }

            await db.SaveChangesAsync(ct);
            if (onBatchSaved is not null)
            {
                await onBatchSaved(tagged);
            }

            if (error is not null)
            {
                logger.LogWarning("Тегування атмосфери зупинено: {reason}", error);
                return new Result(tagged, await Pending().CountAsync(ct), error);
            }
        }
    }

    /// <summary>
    /// Пропозиція тегів для однієї локації (кнопка «Запропонувати» у формі адміна, spec §4.4a): один запит до Haiku
    /// з тим самим промптом, що й пакетне тегування. Нічого не зберігає.
    /// </summary>
    /// <exception cref="LlmException">LLM недоступний — адмін обирає теги вручну.</exception>
    public async Task<(IReadOnlyList<string> Codes, float Confidence)> SuggestAsync(
        string name, string categoryCode, string? description, string? openingHours, CancellationToken ct)
    {
        var tags = await db.AtmosphereTags.AsNoTracking().OrderBy(t => t.Code).ToListAsync(ct);
        var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Code == categoryCode, ct);
        var place = new Location
        {
            Name = name, CategoryCode = categoryCode, Category = category, DistrictCode = "", Point = null!,
            Description = description, OpeningHours = openingHours,
        };
        var json = await llm.CompleteJsonAsync(
            new LlmJsonRequest(BuildSystemPrompt(tags), BuildUserMessage([place], null), BuildSchema(tags.Select(t => t.Code)),
                MaxTokens: 500, Timeout: TimeSpan.FromSeconds(20)), ct);
        var (codes, confidence) = ParseAnswers(json, 1).GetValueOrDefault(1, ([], 0f));
        var known = tags.Select(t => t.Code).ToHashSet();
        return (codes.Where(known.Contains).Distinct().ToList(), confidence);
    }

    public const int Parallelism = 4;

    private async Task<(JsonElement Json, string? Error)> CallAsync(
        string system, JsonElement schema, Location[] batch, IReadOnlyDictionary<Guid, string>? hints, CancellationToken ct)
    {
        try
        {
            var json = await llm.CompleteJsonAsync(
                new LlmJsonRequest(system, BuildUserMessage(batch, hints), schema, MaxTokens: 4000), ct);
            return (json, null);
        }
        catch (LlmException ex)
        {
            logger.LogWarning(ex, "LLM: батч тегування не виконано");
            return (default, ex.Message);
        }
    }

    private static void Apply(Location[] batch, Dictionary<int, (string[] Codes, float Confidence)> answers, HashSet<string> known)
    {
        for (var i = 0; i < batch.Length; i++)
        {
            var location = batch[i];
            var (codes, confidence) = answers.GetValueOrDefault(i + 1, ([], 0f));

            location.Tags.RemoveAll(t => t.Source == TagSource.Llm);
            foreach (var code in codes.Where(known.Contains).Distinct())
            {
                if (location.Tags.All(t => t.TagCode != code))
                {
                    location.Tags.Add(new LocationTag { TagCode = code, Confidence = confidence, Source = TagSource.Llm });
                }
            }

            // 0 — «оброблено, але без впевненості»: не дає зациклитися на локації, яку LLM пропустив.
            location.AtmosphereConfidence = confidence;
        }
    }

    private IQueryable<Location> Pending() =>
        db.Locations.Where(l => l.AtmosphereConfidence == null && !l.Tags.Any(t => t.Source == TagSource.Admin));

    private static Dictionary<int, (string[] Codes, float Confidence)> ParseAnswers(JsonElement response, int count)
    {
        var result = new Dictionary<int, (string[], float)>();
        if (!response.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("id", out var idElement) || !idElement.TryGetInt32(out var id) || id < 1 || id > count)
            {
                continue;
            }

            var codes = item.TryGetProperty("tags", out var tagsElement) && tagsElement.ValueKind == JsonValueKind.Array
                ? tagsElement.EnumerateArray().Select(t => t.GetString() ?? "").ToArray()
                : [];
            var confidence = item.TryGetProperty("confidence", out var c) && c.TryGetDouble(out var value)
                ? (float)Math.Clamp(value, 0, 1)
                : 0f;
            result[id] = (codes, confidence);
        }

        return result;
    }

    private static string BuildSystemPrompt(IEnumerable<AtmosphereTag> tags)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You label places in Kyiv, Ukraine, for a leisure-planning app.");
        sb.AppendLine("For every numbered place, choose the atmosphere tags that clearly fit it, using only these codes:");
        foreach (var tag in tags)
        {
            sb.Append("- ").Append(tag.Code).Append(": ").AppendLine(tag.NameUk);
        }

        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("- Base the choice on the name, category, OSM tags and description; use what you know about well-known Kyiv places.");
        sb.AppendLine("- Prefer 1-3 tags. An empty list is fine when nothing clearly fits; do not guess.");
        sb.AppendLine("- hidden_gem: small or lesser-known places, not famous landmarks. with_kids: suitable for families with children.");
        sb.AppendLine("- loud/lively and quiet/introvert are mutually exclusive.");
        sb.AppendLine("- confidence (0..1) is how sure you are about the chosen tags for that place.");
        sb.AppendLine("- Return one item per place, with the same id.");
        return sb.ToString();
    }

    private static string BuildUserMessage(IReadOnlyList<Location> batch, IReadOnlyDictionary<Guid, string>? hints)
    {
        var sb = new StringBuilder("Places:\n");
        for (var i = 0; i < batch.Count; i++)
        {
            var l = batch[i];
            sb.Append(i + 1).Append(". ").Append(l.Name)
                .Append(" | category: ").Append(l.Category?.NameUk ?? l.CategoryCode);
            if (hints is not null && hints.TryGetValue(l.Id, out var hint) && hint.Length > 0)
            {
                sb.Append(" | osm: ").Append(hint);
            }

            if (!string.IsNullOrWhiteSpace(l.OpeningHours))
            {
                sb.Append(" | hours: ").Append(l.OpeningHours);
            }

            if (!string.IsNullOrWhiteSpace(l.Description))
            {
                sb.Append(" | description: ").Append(l.Description.Length > 300 ? l.Description[..300] : l.Description);
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static JsonElement BuildSchema(IEnumerable<string> codes) => JsonSerializer.SerializeToElement(new Dictionary<string, object>
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new[] { "items" },
        ["properties"] = new Dictionary<string, object>
        {
            ["items"] = new Dictionary<string, object>
            {
                ["type"] = "array",
                ["items"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new[] { "id", "tags", "confidence" },
                    ["properties"] = new Dictionary<string, object>
                    {
                        ["id"] = new Dictionary<string, object> { ["type"] = "integer" },
                        ["tags"] = new Dictionary<string, object>
                        {
                            ["type"] = "array",
                            ["items"] = new Dictionary<string, object> { ["type"] = "string", ["enum"] = codes.ToArray() },
                        },
                        ["confidence"] = new Dictionary<string, object> { ["type"] = "number" },
                    },
                },
            },
        },
    });
}
