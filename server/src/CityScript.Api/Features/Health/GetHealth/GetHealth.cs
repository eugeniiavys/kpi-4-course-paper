using CityScript.Api.Common.Endpoints;
using CityScript.Api.Infrastructure;

namespace CityScript.Api.Features.Health;

/// <summary>
/// Зріз «Стан сервісу»: <c>GET /api/health</c> — чи працює API і чи доступна БД.
/// Використовується healthcheck'ом Docker і для перевірки розгортання.
/// </summary>
public sealed class GetHealth : IFeatureEndpoint
{
    /// <summary>Відповідь про стан.</summary>
    /// <param name="Status"><c>ok</c> або <c>degraded</c>.</param>
    /// <param name="Database"><c>up</c> або <c>down</c>.</param>
    public sealed record Response(string Status, string Database);

    /// <inheritdoc />
    public static void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/health", async (Handler handler, CancellationToken ct) =>
            {
                var response = await handler.HandleAsync(ct);
                return response.Database == "up"
                    ? Results.Ok(response)
                    : Results.Json(response, statusCode: StatusCodes.Status503ServiceUnavailable);
            })
            .WithName("GetHealth")
            .WithTags("Health")
            .WithSummary("Стан сервісу та підключення до БД")
            .Produces<Response>()
            .Produces<Response>(StatusCodes.Status503ServiceUnavailable);

    /// <summary>Перевіряє підключення до PostgreSQL.</summary>
    public sealed class Handler(AppDbContext db, ILogger<Handler> logger)
    {
        /// <summary>Повертає стан сервісу; недоступність БД не кидає виняток, а дає <c>down</c>.</summary>
        public async Task<Response> HandleAsync(CancellationToken ct)
        {
            bool canConnect;
            try
            {
                canConnect = await db.Database.CanConnectAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Health: БД недоступна");
                canConnect = false;
            }

            return canConnect ? new Response("ok", "up") : new Response("degraded", "down");
        }
    }
}
