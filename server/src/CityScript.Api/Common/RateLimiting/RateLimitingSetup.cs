using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;

namespace CityScript.Api.Common.RateLimiting;

/// <summary>Rate limiting (NFR-11, spec §5): ліміти на IP за хвилину; перевищення — 429 ProblemDetails.</summary>
public static class RateLimitingSetup
{
    public const string GeneratePolicy = "generate";

    public const string ReplacePolicy = "replace";

    public const string SourceRunPolicy = "source-run";

    /// <summary>Політики <see cref="GeneratePolicy"/> (10/хв) і <see cref="ReplacePolicy"/> (30/хв), <see cref="SourceRunPolicy"/> (ручний запуск джерела, 1/хв); ліміти — з <c>RateLimiting:*</c>.</summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var generate = configuration.GetValue("RateLimiting:GeneratePerMinute", 10);
        var replace = configuration.GetValue("RateLimiting:ReplacePerMinute", 30);
        var sourceRun = configuration.GetValue("RateLimiting:SourceRunPerMinute", 1);

        services.AddRateLimiter(o =>
        {
            // Тіло не пишемо: UseStatusCodePages перетворить порожню 429 на ProblemDetails.
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(GeneratePolicy, http => PerIp(http, generate));
            o.AddPolicy(ReplacePolicy, http => PerIp(http, replace));
            o.AddPolicy(SourceRunPolicy, http => PerIp(http, sourceRun));
        });

        // У Docker запити приходять від nginx — реальний IP клієнта лише в X-Forwarded-For.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        return services;
    }

    private static RateLimitPartition<string> PerIp(HttpContext http, int permitPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
