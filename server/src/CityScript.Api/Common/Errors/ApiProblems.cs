using System.Diagnostics;

namespace CityScript.Api.Common.Errors;

/// <summary>
/// Помилка конкретного поля у відповіді API (spec §5, NFR-07):
/// <c>{ "field": "budgetPerPerson", "code": "out_of_range", "message": "…" }</c>.
/// </summary>
/// <param name="Field">Імʼя поля в camelCase (порожнє — помилка всього запиту).</param>
public sealed record FieldError(string Field, string Code, string Message);

/// <summary>
/// Значення поля <c>type</c> у ProblemDetails, на які спирається клієнт.
/// </summary>
public static class ProblemTypes
{
    public const string Validation = "validation_error";

    public const string BadRequest = "bad_request";

    public const string NotFound = "not_found";

    public const string Internal = "internal_error";
}

/// <summary>
/// Спільні утиліти для формування ProblemDetails.
/// </summary>
public static class ApiProblems
{
    /// <summary>
    /// Ідентифікатор запиту для логів і відповіді: W3C trace id активності або <see cref="HttpContext.TraceIdentifier"/>.
    /// </summary>
    public static string GetTraceId(HttpContext httpContext) =>
        Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;

    /// <summary>
    /// Відповідь 400 з масивом помилок полів у форматі spec §5.
    /// </summary>
    public static IResult Validation(IEnumerable<FieldError> errors) =>
        Results.Problem(
            type: ProblemTypes.Validation,
            title: "Некоректні дані",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["errors"] = errors.ToArray() });

    /// <summary>
    /// Типовий заголовок українською для HTTP-статусу (без технічних деталей, NFR-21).
    /// </summary>
    public static (string Type, string Title) Describe(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => (ProblemTypes.BadRequest, "Некоректний запит"),
        StatusCodes.Status401Unauthorized => ("unauthorized", "Потрібно увійти"),
        StatusCodes.Status403Forbidden => ("forbidden", "Недостатньо прав"),
        StatusCodes.Status404NotFound => (ProblemTypes.NotFound, "Не знайдено"),
        StatusCodes.Status405MethodNotAllowed => ("method_not_allowed", "Метод не підтримується"),
        StatusCodes.Status409Conflict => ("conflict", "Конфлікт стану"),
        StatusCodes.Status429TooManyRequests => ("too_many_requests", "Забагато запитів, спробуйте пізніше"),
        StatusCodes.Status503ServiceUnavailable => ("service_unavailable", "Сервіс тимчасово недоступний"),
        >= 500 => (ProblemTypes.Internal, "Внутрішня помилка сервера"),
        _ => ("error", "Помилка"),
    };
}
