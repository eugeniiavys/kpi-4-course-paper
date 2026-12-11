using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityScript.Api.Infrastructure;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Auth;

/// <summary>Інтеграційні тести реєстрації, входу, виходу й перевірки токена.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthEndpointsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Register_ReturnsToken_ThatWorksForMe_AndStoresOnlyHash()
    {
        await using var factory = await CreateFactoryAsync();

        var (client, auth) = await AuthHelpers.RegisterAsync(factory, "Olena@Example.com");

        Assert.Equal("User", auth.User.Role);
        Assert.Equal("Olena", auth.User.DisplayName);
        var me = await client.GetFromJsonAsync<AuthHelpers.UserBody>("/api/auth/me");
        Assert.Equal(auth.User.Id, me!.Id);

        await using var scope = factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync();
        Assert.DoesNotContain(AuthHelpers.Password, user.PasswordHash);
    }

    [Fact]
    public async Task NulByteInBody_Returns400_Not500()
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "nul@example.com");
        var guest = factory.CreateClient();

        var login = await guest.PostAsJsonAsync("/api/auth/login", new { email = "a\u0000@example.com", password = "secret123" });
        var register = await guest.PostAsJsonAsync("/api/auth/register",
            new { email = "a\u0000@example.com", password = "secret123", confirmPassword = "secret123" });
        var search = await client.GetAsync("/api/scenarios/mine?search=a%00b");

        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, search.StatusCode);
    }

    [Fact]
    public async Task Register_SameEmailInOtherCase_IsTaken()
    {
        await using var factory = await CreateFactoryAsync();
        await AuthHelpers.RegisterAsync(factory, "taken@example.com");

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { email = "TAKEN@example.com", password = "another123", confirmPassword = "another123" });

        Assert.Contains(("email", "taken"), await ErrorsAsync(response));
    }

    [Fact]
    public async Task Register_ValidatesEmailPasswordAndConfirmation()
    {
        await using var factory = await CreateFactoryAsync();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { email = "not-an-email", password = "lettersonly", confirmPassword = "different1" });

        var errors = await ErrorsAsync(response);
        Assert.Contains(("email", "invalid_email"), errors);
        Assert.Contains(("password", "too_weak"), errors);
        Assert.Contains(("confirmPassword", "mismatch"), errors);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownEmail_ReturnsSameError()
    {
        await using var factory = await CreateFactoryAsync();
        await AuthHelpers.RegisterAsync(factory, "user@example.com");
        var client = factory.CreateClient();

        var wrongPassword = await client.PostAsJsonAsync("/api/auth/login", new { email = "user@example.com", password = "wrong1234" });
        var unknownEmail = await client.PostAsJsonAsync("/api/auth/login", new { email = "nobody@example.com", password = "wrong1234" });
        var ok = await client.PostAsJsonAsync("/api/auth/login", new { email = "USER@example.com", password = AuthHelpers.Password });

        Assert.Equal([("password", "invalid_credentials")], await ErrorsAsync(wrongPassword));
        Assert.Equal([("password", "invalid_credentials")], await ErrorsAsync(unknownEmail));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesAllTokensOfUser()
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "bye@example.com");

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/auth/me")]
    [InlineData("POST", "/api/auth/logout")]
    [InlineData("GET", "/api/scenarios/mine")]
    public async Task ProtectedEndpoints_WithoutToken_Return401ProblemDetails(string method, string path)
    {
        await using var factory = await CreateFactoryAsync();

        var response = await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ForgedToken_IsRejected()
    {
        await using var factory = await CreateFactoryAsync();

        var response = await AuthHelpers.WithToken(factory, "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.c2lnbmF0dXJl").GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var factory = new ApiFactory(postgres.ConnectionString);
        await factory.ResetDataAsync();
        return factory;
    }

    private static async Task<List<(string Field, string Code)>> ErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("errors").EnumerateArray()
            .Select(e => (e.GetProperty("field").GetString()!, e.GetProperty("code").GetString()!)).ToList();
    }
}
