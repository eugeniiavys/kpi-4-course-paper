using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace CityScript.Api.Infrastructure.Llm;

/// <summary>
/// <see cref="ILlmClient"/> на Claude Haiku 5.5 через офіційний Anthropic C# SDK.
/// HTTP-запити йдуть через <see cref="IHttpClientFactory"/> з resilience-політикою (retry + timeout),
/// тому власні повтори SDK вимкнено.
/// </summary>
public sealed class ClaudeLlmClient(
    IHttpClientFactory httpClientFactory,
    LlmOptions options,
    ILogger<ClaudeLlmClient> logger) : ILlmClient
{
    public const string HttpClientName = "anthropic";

    /// <inheritdoc />
    public async Task<JsonElement> CompleteJsonAsync(LlmJsonRequest request, CancellationToken cancellationToken)
    {
        var client = new AnthropicClient
        {
            ApiKey = options.ApiKey,
            HttpClient = httpClientFactory.CreateClient(HttpClientName),
            MaxRetries = 0,
            Timeout = request.Timeout ?? options.Timeout,
        };

        var schema = request.Schema.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

        Message message;
        try
        {
            message = await client.Messages.Create(new MessageCreateParams
            {
                Model = options.Model,
                MaxTokens = request.MaxTokens,
                System = request.System,
                Messages = [new UserMessageParam { Content = request.User }],
                // Класифікація й короткі описи: мислення не потрібне, найнижчий effort — найдешевше.
                Thinking = new ThinkingConfigDisabled(),
                OutputConfig = new OutputConfig
                {
                    Effort = Effort.Low,
                    Format = new JsonOutputFormat { Schema = schema },
                },
            }, cancellationToken);
        }
        catch (AnthropicApiException ex)
        {
            throw new LlmException($"Claude API повернув помилку: {ex.GetType().Name}", ex);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LlmException($"Claude API недоступний або не відповів вчасно ({ex.GetType().Name})", ex);
        }

        logger.LogInformation("LLM {model}: {input} вхідних і {output} вихідних токенів, stop={stop}",
            options.Model, message.Usage.InputTokens, message.Usage.OutputTokens, message.StopReason?.ToString());

        var stop = message.StopReason?.ToString();
        if (stop is not null && !stop.Contains("end_turn", StringComparison.OrdinalIgnoreCase)
            && !stop.Contains("EndTurn", StringComparison.OrdinalIgnoreCase))
        {
            throw new LlmException($"Неповна відповідь LLM (stop_reason = {stop})");
        }

        var text = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new LlmException("LLM повернув некоректний JSON", ex);
        }
    }
}

/// <summary>
/// Заглушка, коли <c>ANTHROPIC_API_KEY</c> не задано: кожен виклик — <see cref="LlmException"/>,
/// тож спрацьовують фолбеки (шаблонний опис, тегування відкладається).
/// </summary>
public sealed class UnavailableLlmClient : ILlmClient
{
    /// <inheritdoc />
    public Task<JsonElement> CompleteJsonAsync(LlmJsonRequest request, CancellationToken cancellationToken) =>
        throw new LlmException("LLM не налаштовано: змінна оточення ANTHROPIC_API_KEY порожня");
}

/// <summary>Налаштування LLM (секція <c>Llm</c>; ключ — лише зі змінної оточення).</summary>
public sealed class LlmOptions
{
    public string Model { get; init; } = "claude-haiku-5-5";

    public string? ApiKey { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(60);
}
