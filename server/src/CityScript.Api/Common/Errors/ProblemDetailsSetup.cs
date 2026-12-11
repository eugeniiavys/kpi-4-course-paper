namespace CityScript.Api.Common.Errors;

/// <summary>
/// Налаштування єдиного формату помилок <c>application/problem+json</c> (C-07, NFR-07, spec §5).
/// </summary>
public static class ProblemDetailsSetup
{
    /// <summary>
    /// Підключає ProblemDetails, глобальний обробник винятків і доповнення кожної помилки полем <c>traceId</c>.
    /// </summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = ctx =>
            {
                var status = ctx.ProblemDetails.Status ?? ctx.HttpContext.Response.StatusCode;

                // Порожні відповіді статус-кодів (404 невідомого маршруту тощо) отримують наш type/title.
                if (string.IsNullOrEmpty(ctx.ProblemDetails.Type) || ctx.ProblemDetails.Type.StartsWith("https://", StringComparison.Ordinal))
                {
                    var (type, title) = ApiProblems.Describe(status);
                    ctx.ProblemDetails.Type = type;
                    ctx.ProblemDetails.Title = title;
                }

                // Деталі винятків клієнту не показуємо (NFR-21).
                ctx.ProblemDetails.Detail = null;
                ctx.ProblemDetails.Extensions.Remove("exception");
                ctx.ProblemDetails.Extensions["traceId"] = ApiProblems.GetTraceId(ctx.HttpContext);
            };
        });

        services.AddExceptionHandler<GlobalExceptionHandler>();
        return services;
    }
}
