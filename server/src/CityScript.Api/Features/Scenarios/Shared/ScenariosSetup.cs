namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>Реєстрація спільних сервісів області «Сценарії».</summary>
public static class ScenariosSetup
{
    /// <summary>Завантаження кандидатів, описи атмосфери й очищення гостьових сценаріїв.</summary>
    public static IServiceCollection AddScenarios(this IServiceCollection services)
    {
        services.AddScoped<CandidateLoader>();
        services.AddScoped<AtmosphereWriter>();
        services.AddScoped<TimelineCalculator>();
        services.AddHostedService<GuestScenarioCleanup>();
        return services;
    }
}
