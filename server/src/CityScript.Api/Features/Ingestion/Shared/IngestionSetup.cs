using CityScript.Api.Features.Ingestion.ImportOsm;
using Polly;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>Реєстрація спільних сервісів області «Збір даних».</summary>
public static class IngestionSetup
{
    /// <summary>
    /// Підключає збір подій (черга й воркер запусків, парсери Telegram і Concert.ua, розбір через LLM),
    /// тегування атмосфери й клієнт Overpass з resilience-політикою: публічний Overpass часто
    /// відповідає 429/502/504, тому повтори з експоненційною затримкою від 15 с і довгий таймаут спроби.
    /// </summary>
    public static IServiceCollection AddIngestion(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AtmosphereTagger>();
        services.AddScoped<OverpassClient>();

        services.AddSingleton(IngestionOptions.From(configuration));
        services.AddSingleton<SourceRunQueue>();
        services.AddHostedService<SourceRunWorker>();
        services.AddScoped<TelegramChannelClient>();
        services.AddScoped<ConcertUaClient>();
        services.AddScoped<EventExtractor>();
        services.AddScoped<VenueMatcher>();
        services.AddScoped<EventIntake>();
        services.AddScoped<EventCollector>();

        // Сайти подій: короткий таймаут і кілька повторів; недоступність джерела фіксується в журналі запусків.
        services.AddHttpClient(TelegramChannelClient.HttpClientName, c =>
            {
                c.DefaultRequestHeaders.UserAgent.ParseAdd("CityScript-coursework/1.0 (educational project)");
                c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("uk-UA,uk;q=0.9");
            })
            .AddStandardResilienceHandler(o =>
            {
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
                o.Retry.MaxRetryAttempts = 2;
                o.Retry.Delay = TimeSpan.FromSeconds(2);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(2);
            });

        services.AddHttpClient(OverpassClient.HttpClientName, c =>
                c.DefaultRequestHeaders.UserAgent.ParseAdd("CityScript-coursework/1.0 (educational project)"))
            .AddStandardResilienceHandler(o =>
            {
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(200);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(400);
                o.Retry.MaxRetryAttempts = 6;
                o.Retry.Delay = TimeSpan.FromSeconds(15);
                o.Retry.BackoffType = DelayBackoffType.Exponential;
                o.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(30);
            });

        return services;
    }
}
