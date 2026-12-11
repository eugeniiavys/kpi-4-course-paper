using System.Net;
using System.Net.Http.Json;
using CityScript.Tests.Infrastructure;

namespace CityScript.Tests.Features.Profile;

/// <summary>Інтеграційні тести профілю: перегляд, зміна імені й пароля.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ProfileEndpointsTests(PostgresFixture postgres)
{
    private const string NewPassword = "brandNew42";

    [Fact]
    public async Task Guest_Gets401_OnAllProfileEndpoints()
    {
        await using var factory = await CreateFactoryAsync();
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PatchAsJsonAsync("/api/profile", new { displayName = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/profile/change-password",
            new { currentPassword = AuthHelpers.Password, newPassword = NewPassword, confirmPassword = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task Get_ReturnsOwnProfile_AndPatchUpdatesDisplayNameEverywhere()
    {
        await using var factory = await CreateFactoryAsync();
        var (client, auth) = await AuthHelpers.RegisterAsync(factory, "olena@example.com");

        var profile = await client.GetFromJsonAsync<AuthHelpers.UserBody>("/api/profile");
        Assert.Equal(auth.User.Id, profile!.Id);
        Assert.Equal("olena@example.com", profile.Email);
        Assert.Equal("User", profile.Role);

        var response = await client.PatchAsJsonAsync("/api/profile", new { displayName = "  Олена К.  " });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Олена К.", (await response.Content.ReadFromJsonAsync<AuthHelpers.UserBody>())!.DisplayName);
        Assert.Equal("Олена К.", (await client.GetFromJsonAsync<AuthHelpers.UserBody>("/api/auth/me"))!.DisplayName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\u0000b")]
    [InlineData(null)]
    public async Task Patch_InvalidDisplayName_Returns400(string? name)
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "bad@example.com");

        var response = await client.PatchAsJsonAsync("/api/profile", new { displayName = name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"field\":\"displayName\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Patch_TooLongDisplayName_Returns400()
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "long@example.com");

        var response = await client.PatchAsJsonAsync("/api/profile", new { displayName = new string('я', 101) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"code\":\"too_long\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ChangePassword_Success_NewPasswordLogsIn_OldTokenAndPasswordStopWorking()
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "pass@example.com");

        var response = await client.PostAsJsonAsync("/api/profile/change-password",
            new { currentPassword = AuthHelpers.Password, newPassword = NewPassword, confirmPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fresh = (await response.Content.ReadFromJsonAsync<AuthHelpers.AuthBody>())!;
        Assert.Equal(HttpStatusCode.OK, (await AuthHelpers.WithToken(factory, fresh.AccessToken).GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/profile")).StatusCode);

        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await guest.PostAsJsonAsync("/api/auth/login", new { email = "pass@example.com", password = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await guest.PostAsJsonAsync("/api/auth/login", new { email = "pass@example.com", password = AuthHelpers.Password })).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrent_Returns400OnCurrentPassword()
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "wrong@example.com");

        var response = await client.PostAsJsonAsync("/api/profile/change-password",
            new { currentPassword = "notMine123", newPassword = NewPassword, confirmPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"field\":\"currentPassword\"", text);
        Assert.Contains("\"code\":\"invalid_password\"", text);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/profile")).StatusCode);
    }

    [Theory]
    [InlineData(NewPassword, "otherPass42", "mismatch")]
    [InlineData("short1", "short1", "too_short")]
    [InlineData("onlyletters", "onlyletters", "too_weak")]
    public async Task ChangePassword_InvalidNewPassword_Returns400(string newPassword, string confirm, string code)
    {
        await using var factory = await CreateFactoryAsync();
        var (client, _) = await AuthHelpers.RegisterAsync(factory, "rules@example.com");

        var response = await client.PostAsJsonAsync("/api/profile/change-password",
            new { currentPassword = AuthHelpers.Password, newPassword, confirmPassword = confirm });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"code\":\"{code}\"", await response.Content.ReadAsStringAsync());
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { email = "rules@example.com", password = AuthHelpers.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var factory = new ApiFactory(postgres.ConnectionString);
        await factory.ResetDataAsync();
        return factory;
    }
}
