using Microsoft.Extensions.Http.Resilience;

namespace CityScript.Api.Infrastructure.Llm;

/// <summary>Реєстрація <see cref="ILlmClient"/> і HTTP-клієнта Claude з resilience-політикою.</summary>
public static class LlmSetup
{
    /// <summary>
    /// Підключає Claude Haiku, якщо задано <c>ANTHROPIC_API_KEY</c>; інакше — <see cref="UnavailableLlmClient"/>.
    /// </summary>
    public static IServiceCollection AddLlm(this IServiceCollection services, IConfiguration configuration)
    {
        var apiKey = configuration["ANTHROPIC_API_KEY"];
        var options = new LlmOptions
        {
            Model = configuration["Llm:Model"] ?? "claude-haiku-5-5",
            ApiKey = apiKey,
        };
        services.AddSingleton(options);

        services.AddHttpClient(ClaudeLlmClient.HttpClientName)
            .AddStandardResilienceHandler(o =>
            {
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(60);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(3);
                o.Retry.MaxRetryAttempts = 3;
            });

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            services.AddSingleton<ILlmClient, UnavailableLlmClient>();
        }
        else
        {
            services.AddTransient<ILlmClient, ClaudeLlmClient>();
        }

        return services;
    }
}
