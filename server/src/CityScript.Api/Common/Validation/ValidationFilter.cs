using System.Text.Json;
using System.Text.RegularExpressions;
using CityScript.Api.Common.Errors;
using FluentValidation;
using FluentValidation.Results;

namespace CityScript.Api.Common.Validation;

/// <summary>
/// Endpoint-фільтр: валідує аргумент типу <typeparamref name="TRequest"/> зареєстрованим
/// FluentValidation-валідатором і при помилках повертає 400 у форматі spec §5 (NFR-05…NFR-07).
/// </summary>
public sealed class ValidationFilter<TRequest> : IEndpointFilter
{
    /// <summary>Виконує валідацію перед викликом handler'а.</summary>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var validator = context.HttpContext.RequestServices.GetService<IValidator<TRequest>>();
        var request = context.Arguments.OfType<TRequest>().FirstOrDefault();

        if (validator is null || request is null)
        {
            return await next(context);
        }

        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        return result.IsValid
            ? await next(context)
            : ApiProblems.Validation(ValidationErrors.ToFieldErrors(result));
    }
}

/// <summary>
/// Перетворення результатів FluentValidation у <see cref="FieldError"/>.
/// </summary>
public static partial class ValidationErrors
{
    /// <summary>
    /// Мапить помилки валідації: поле — у camelCase, код — з <c>WithErrorCode</c>
    /// або зі стандартного коду валідатора у snake_case (<c>NotEmptyValidator</c> → <c>not_empty</c>).
    /// </summary>
    public static IReadOnlyList<FieldError> ToFieldErrors(ValidationResult result) =>
        result.Errors
            .Select(e => new FieldError(ToCamelCasePath(e.PropertyName), ToCode(e.ErrorCode), e.ErrorMessage))
            .ToList();

    private static string ToCamelCasePath(string propertyName) =>
        string.Join('.', propertyName.Split('.').Select(p => JsonNamingPolicy.CamelCase.ConvertName(p)));

    private static string ToCode(string errorCode)
    {
        if (string.IsNullOrEmpty(errorCode))
        {
            return "invalid";
        }

        var trimmed = errorCode.EndsWith("Validator", StringComparison.Ordinal) ? errorCode[..^"Validator".Length] : errorCode;
        return PascalBoundary().Replace(trimmed, "$1_$2").ToLowerInvariant();
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex PascalBoundary();
}

/// <summary>
/// Розширення для підключення валідації до endpoint'а зрізу.
/// </summary>
public static class ValidationFilterExtensions
{
    /// <summary>Додає <see cref="ValidationFilter{TRequest}"/> і опис відповіді 400 в OpenAPI.</summary>
    public static RouteHandlerBuilder WithValidation<TRequest>(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter<ValidationFilter<TRequest>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
}
