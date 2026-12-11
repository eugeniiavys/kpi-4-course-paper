using System.Reflection;

namespace CityScript.Api.Common.Endpoints;

/// <summary>
/// Автоматичне підключення вертикальних зрізів: endpoint'и та їхні <c>Handler</c>'и.
/// </summary>
public static class FeatureEndpointExtensions
{
    public const string ApiPrefix = "/api";

    private static readonly MethodInfo MapOneMethod =
        typeof(FeatureEndpointExtensions).GetMethod(nameof(MapOne), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// Реєструє в DI як scoped усі вкладені класи <c>Handler</c> зрізів з <c>CityScript.Api.Features</c>.
    /// Handler працює з <c>AppDbContext</c> напряму, без сервісного шару.
    /// </summary>
    public static IServiceCollection AddFeatureHandlers(this IServiceCollection services, Assembly assembly)
    {
        var handlers = assembly.GetTypes().Where(t =>
            t is { IsClass: true, IsAbstract: false, IsNested: true, Name: "Handler" }
            && t.Namespace?.StartsWith("CityScript.Api.Features", StringComparison.Ordinal) == true);

        foreach (var handler in handlers)
        {
            services.AddScoped(handler);
        }

        return services;
    }

    /// <summary>
    /// Знаходить усі типи, що реалізують <see cref="IFeatureEndpoint"/>, і викликає їхній
    /// <c>MapEndpoint</c> на групі <c>/api</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapFeatureEndpoints(this IEndpointRouteBuilder app, Assembly assembly)
    {
        var api = app.MapGroup(ApiPrefix);

        var slices = assembly.GetTypes().Where(t =>
            t is { IsClass: true, IsAbstract: false } && typeof(IFeatureEndpoint).IsAssignableFrom(t));

        foreach (var slice in slices)
        {
            // Статичний абстрактний метод інтерфейсу можна викликати лише через generic-параметр.
            MapOneMethod.MakeGenericMethod(slice).Invoke(null, [api]);
        }

        return app;
    }

    private static void MapOne<TSlice>(IEndpointRouteBuilder group) where TSlice : IFeatureEndpoint =>
        TSlice.MapEndpoint(group);
}
