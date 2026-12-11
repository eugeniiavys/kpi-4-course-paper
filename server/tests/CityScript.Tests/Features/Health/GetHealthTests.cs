using System.Net;
using System.Net.Http.Json;
using CityScript.Api.Features.Health;
using CityScript.Tests.Infrastructure;

namespace CityScript.Tests.Features.Health;

/// <summary>Інтеграційні тести зрізу <see cref="GetHealth"/>.</summary>
[Collection(PostgresCollection.Name)]
public sealed class GetHealthTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Returns200_WhenDatabaseIsUp()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<GetHealth.Response>();
        Assert.Equal(new GetHealth.Response("ok", "up"), body);
    }

    [Fact]
    public async Task Returns503_WhenDatabaseIsDown()
    {
        // Порт 1 — гарантовано нікого немає; таймаут короткий, щоб тест не висів.
        await using var factory = new ApiFactory("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<GetHealth.Response>();
        Assert.Equal(new GetHealth.Response("degraded", "down"), body);
    }
}
