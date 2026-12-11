using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace CityScript.Api.Common.Errors;

/// <summary>
/// Централізований обробник винятків (NFR-21): повний виняток — у лог з traceId,
/// клієнту — ProblemDetails без стек-трейсу й технічних деталей.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// Логує виняток і пише у відповідь ProblemDetails (400 для некоректного запиту, 500 для решти).
    /// </summary>
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Зламаний JSON, невірний тип параметра тощо — це помилка клієнта, а не сервера.
        var status = exception switch
        {
            BadHttpRequestException bad => bad.StatusCode,
            _ when IsInvalidText(exception) => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status500InternalServerError,
        };

        if (status >= 500)
        {
            logger.LogError(exception, "Необроблений виняток під час {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning(exception, "Некоректний запит {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }

        var (type, title) = ApiProblems.Describe(status);
        httpContext.Response.StatusCode = status;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Type = type, Title = title },
        });
    }

    /// <summary>
    /// PostgreSQL відкинув текст запиту (22021 — напр. нуль-байт <c>\u0000</c> у пошуку чи назві):
    /// це некоректні дані клієнта, а не збій сервера.
    /// </summary>
    internal static bool IsInvalidText(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.CharacterNotInRepertoire })
            {
                return true;
            }
        }

        return false;
    }
}
