using System.Text.Json;

namespace CityScript.Api.Infrastructure.Llm;

/// <summary>
/// Доступ до LLM лише через цей інтерфейс (CLAUDE.md): у робочому коді — Claude Haiku 5.5,
/// у тестах — фейк. Відповідь — JSON, що відповідає переданій JSON-схемі (structured output).
/// </summary>
public interface ILlmClient
{
    /// <summary>Надсилає запит і повертає JSON-відповідь моделі за схемою.</summary>
    /// <exception cref="LlmException">LLM недоступний, відмовив або повернув неповну відповідь.</exception>
    Task<JsonElement> CompleteJsonAsync(LlmJsonRequest request, CancellationToken cancellationToken);
}

/// <summary>Запит до LLM зі structured output.</summary>
/// <param name="Schema">JSON-схема відповіді (об'єкт з <c>additionalProperties: false</c>).</param>
public sealed record LlmJsonRequest(
    string System,
    string User,
    JsonElement Schema,
    int MaxTokens = 4096,
    TimeSpan? Timeout = null);

/// <summary>Помилка виклику LLM. Викликач має фолбек — недоступність LLM нічого не ламає.</summary>
public sealed class LlmException(string message, Exception? inner = null) : Exception(message, inner);
