using System.Net;
using System.Text.Json;
using CityScript.Api.Common.Errors;
using CityScript.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CityScript.Tests.Common;

/// <summary>Тести єдиного формату помилок ProblemDetails (spec §5, NFR-21).</summary>
public sealed class ErrorHandlingTests
{
    [Fact]
    public async Task UnknownRoute_Returns404ProblemDetails()
    {
        // Для 404 БД не потрібна — підключення ліниве.
        await using var factory = new ApiFactory("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/no-such-route");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.NotFound, json.RootElement.GetProperty("type").GetString());
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task UnhandledException_Returns500WithoutTechnicalDetails()
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetailsForTest().BuildServiceProvider();
        var ctx = new DefaultHttpContext { RequestServices = services };
        ctx.Response.Body = new MemoryStream();
        var handler = new GlobalExceptionHandler(
            services.GetRequiredService<IProblemDetailsService>(), NullLogger<GlobalExceptionHandler>.Instance);

        var handled = await handler.TryHandleAsync(ctx, new InvalidOperationException("секретна деталь"), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var body = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        Assert.Contains(ProblemTypes.Internal, body);
        Assert.Contains("traceId", body);
        Assert.DoesNotContain("секретна деталь", body);
        Assert.DoesNotContain("InvalidOperationException", body);
    }
}

/// <summary>Допоміжне розширення для unit-тестів обробника помилок.</summary>
internal static class TestServiceCollectionExtensions
{
    public static IServiceCollection AddProblemDetailsForTest(this IServiceCollection services) =>
        services.AddApiProblemDetails();
}
