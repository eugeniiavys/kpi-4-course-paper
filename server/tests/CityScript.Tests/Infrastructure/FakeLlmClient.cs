using System.Text.Json;
using System.Text.RegularExpressions;
using CityScript.Api.Infrastructure.Llm;

namespace CityScript.Tests.Infrastructure;

/// <summary>
/// Фейковий <see cref="ILlmClient"/>: жодних реальних викликів Claude у тестах.
/// Відповідь формує делегат; для тегування є готовий <see cref="TagEveryPlace"/>.
/// </summary>
/// <param name="respond">Відповідь на запит; виняток імітує недоступність LLM.</param>
public sealed partial class FakeLlmClient(Func<LlmJsonRequest, CancellationToken, Task<JsonElement>> respond) : ILlmClient
{
    public FakeLlmClient(Func<LlmJsonRequest, JsonElement> respond)
        : this((request, _) => Task.FromResult(respond(request)))
    {
    }

    public int Calls { get; private set; }

    public LlmJsonRequest? LastRequest { get; private set; }

    /// <inheritdoc />
    public Task<JsonElement> CompleteJsonAsync(LlmJsonRequest request, CancellationToken cancellationToken)
    {
        Calls++;
        LastRequest = request;
        return respond(request, cancellationToken);
    }

    /// <summary>Відповідь із заданим JSON-об'єктом.</summary>
    public static FakeLlmClient Returning(object response) => new(_ => JsonSerializer.SerializeToElement(response));

    /// <summary>LLM, що не відповідає, доки запит не скасують (перевірка таймауту).</summary>
    public static FakeLlmClient Hanging() => new(async (_, ct) =>
    {
        await Task.Delay(Timeout.Infinite, ct);
        return default;
    });

    /// <summary>Тегування: кожному місцю зі списку «N. …» — заданий тег і впевненість.</summary>
    public static FakeLlmClient TagEveryPlace(string tag, double confidence = 0.8) => new(request =>
    {
        var ids = PlaceLine().Matches(request.User).Select(m => int.Parse(m.Groups[1].Value));
        return JsonSerializer.SerializeToElement(new
        {
            items = ids.Select(id => new { id, tags = new[] { tag }, confidence }).ToArray(),
        });
    });

    /// <summary>LLM недоступний.</summary>
    public static FakeLlmClient Failing() => new(_ => throw new LlmException("LLM недоступний (тест)"));

    [GeneratedRegex(@"^(\d+)\. ", RegexOptions.Multiline)]
    private static partial Regex PlaceLine();
}
