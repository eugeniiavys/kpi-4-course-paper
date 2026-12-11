namespace CityScript.Api.Common.Endpoints;

/// <summary>
/// Маркер вертикального зрізу: кожен зріз у <c>Features/&lt;Область&gt;/&lt;UseCase&gt;/</c>
/// реалізує цей інтерфейс і сам реєструє свій endpoint (spec §1.1).
/// </summary>
/// <remarks>
/// Метод статичний абстрактний, тому зріз не потрібно створювати як обʼєкт:
/// <see cref="FeatureEndpointExtensions.MapFeatureEndpoints"/> знаходить усі реалізації через рефлексію.
/// </remarks>
public interface IFeatureEndpoint
{
    /// <summary>Реєструє маршрут(и) зрізу. Шлях задається відносно префікса <c>/api</c>.</summary>
    static abstract void MapEndpoint(IEndpointRouteBuilder app);
}
