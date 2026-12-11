using System.Diagnostics;
using System.Security.Claims;
using CityScript.Api.Common.Errors;
using Serilog;
using Serilog.Context;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace CityScript.Api.Common.Logging;

/// <summary>
/// Структурований журнал (NFR-22): Serilog, JSON у stdout; кожен запис запиту містить
/// <c>traceId</c>, <c>userRole</c>, <c>path</c>, <c>elapsedMs</c>.
/// </summary>
public static class LoggingSetup
{
    /// <summary>Підключає Serilog з JSON-виводом у консоль.</summary>
    public static IServiceCollection AddJsonLogging(this IServiceCollection services)
    {
        services.AddSerilog((sp, lc) => lc
            .ReadFrom.Configuration(sp.GetRequiredService<IConfiguration>())
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console(new RenderedCompactJsonFormatter()));

        return services;
    }

    /// <summary>
    /// Middleware: додає <c>traceId</c>/<c>userRole</c>/<c>path</c> у контекст усіх логів запиту
    /// і після завершення пише один запис з тривалістю.
    /// </summary>
    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("CityScript.Request");
            var path = ctx.Request.Path.Value ?? "/";
            var stopwatch = Stopwatch.StartNew();

            using (LogContext.PushProperty("traceId", ApiProblems.GetTraceId(ctx)))
            using (LogContext.PushProperty("path", path))
            {
                try
                {
                    await next(ctx);
                }
                finally
                {
                    stopwatch.Stop();
                    // Роль відома лише після автентифікації, тому читаємо її наприкінці запиту.
                    var role = ctx.User.Identity?.IsAuthenticated == true
                        ? ctx.User.FindFirstValue(ClaimTypes.Role) ?? "User"
                        : "Guest";

                    using (LogContext.PushProperty("userRole", role))
                    {
                        var level = ctx.Response.StatusCode >= 500 ? LogLevel.Error : LogLevel.Information;
                        logger.Log(level, "HTTP {method:l} {path:l} → {statusCode} за {elapsedMs} мс",
                            ctx.Request.Method, path, ctx.Response.StatusCode, stopwatch.Elapsed.TotalMilliseconds);
                    }
                }
            }
        });
}
