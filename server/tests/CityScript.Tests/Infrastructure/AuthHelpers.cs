using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Infrastructure;

/// <summary>Реєстрація, вхід і клієнти з JWT для інтеграційних тестів.</summary>
public static class AuthHelpers
{
    public const string Password = "secret123";

    public sealed record AuthBody(string AccessToken, UserBody User);

    public sealed record UserBody(Guid Id, string Email, string DisplayName, string Role);

    /// <summary>Реєструє користувача й повертає клієнт з його токеном.</summary>
    public static async Task<(HttpClient Client, AuthBody Auth)> RegisterAsync(ApiFactory factory, string email)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { email, password = Password, confirmPassword = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthBody>())!;
        return (WithToken(factory, auth.AccessToken), auth);
    }

    /// <summary>Реєструє користувача, робить адміністратором і входить заново (роль — у токені).</summary>
    public static async Task<HttpClient> RegisterAdminAsync(ApiFactory factory, string email)
    {
        await RegisterAsync(factory, email);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(u => u.SetProperty(x => x.Role, UserRole.Admin));
        }

        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var auth = (await login.Content.ReadFromJsonAsync<AuthBody>())!;
        Assert.Equal("Admin", auth.User.Role);
        return WithToken(factory, auth.AccessToken);
    }

    /// <summary>Клієнт із заголовком <c>Authorization: Bearer</c>.</summary>
    public static HttpClient WithToken(ApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
