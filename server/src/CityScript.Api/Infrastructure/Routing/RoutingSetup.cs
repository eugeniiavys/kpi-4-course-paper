namespace CityScript.Api.Infrastructure.Routing;

/// <summary>Реєстрація клієнта OSRM.</summary>
public static class RoutingSetup
{
    /// <summary>
    /// OSRM локальний і швидкий, тож короткі таймаути: якщо він не відповів за секунди,
    /// генератор переходить на фолбек «по прямій», а не змушує користувача чекати.
    /// </summary>
    public static IServiceCollection AddWalkingRouting(this IServiceCollection services, IConfiguration configuration)
    {
        var baseUrl = configuration["Osrm:BaseUrl"] ?? "http://localhost:5000";
        services.AddHttpClient(OsrmRoutingClient.HttpClientName, c => c.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"))
            .AddStandardResilienceHandler(o =>
            {
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
                o.Retry.MaxRetryAttempts = 1;
                o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(12);
            });
        services.AddTransient<IRoutingClient, OsrmRoutingClient>();
        return services;
    }
}
