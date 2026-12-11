namespace CityScript.Api.Features.Locations.Shared;

/// <summary>Реєстрація спільних сервісів області «Локації».</summary>
public static class LocationsSetup
{
    /// <summary>Сховище фото, які завантажує адміністратор.</summary>
    public static IServiceCollection AddLocations(this IServiceCollection services) =>
        services.AddSingleton<LocationPhotoStore>();
}
