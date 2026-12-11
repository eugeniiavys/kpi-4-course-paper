using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Routing;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>
/// Інтеграційні тести збережених сценаріїв: збереження гостьового, доступ до чужих (гість / користувач / адмін),
/// редагування, публікація, каталог, копіювання й експорт.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SavedScenarioEndpointsTests(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static readonly object Questionnaire = new
    {
        company = "Couple", interests = new[] { "Culture" }, atmosphere = "Romantic", budgetPerPerson = 1500,
        durationHours = 4, start = new { districtCode = "podilskyi" }, startAt = "2026-12-12T08:00:00Z",
    };

    [Fact]
    public async Task Save_RequiresAuth_ThenBindsGuestScenarioToUser()
    {
        await using var factory = await CreateFactoryAsync();
        var guest = factory.CreateClient();
        var id = (await GenerateAsync(guest))[0].Id;

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync($"/api/scenarios/{id}/save", null)).StatusCode);

        var (owner, _) = await AuthHelpers.RegisterAsync(factory, "owner@example.com");
        var saved = await ReadAsync<ScenarioDto>(await owner.PostAsync($"/api/scenarios/{id}/save", null));
        Assert.True(saved.IsSaved);
        Assert.True(saved.IsMine);

        // Повторне збереження — без змін; іншим користувачем — 404.
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/scenarios/{id}/save", null)).StatusCode);
        var (other, _) = await AuthHelpers.RegisterAsync(factory, "other@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/scenarios/{id}/save", null)).StatusCode);

        var mine = await owner.GetFromJsonAsync<List<ScenarioCardDto>>("/api/scenarios/mine", Json);
        Assert.Equal(id, Assert.Single(mine!).Id);
        Assert.Empty((await other.GetFromJsonAsync<List<ScenarioCardDto>>("/api/scenarios/mine", Json))!);
    }

    [Fact]
    public async Task Save_ExpiredGuestScenario_Returns404()
    {
        await using var factory = await CreateFactoryAsync();
        var id = (await GenerateAsync(factory.CreateClient()))[0].Id;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Scenarios.Where(s => s.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.CreatedAt, DateTime.UtcNow.AddHours(-25)));
        }

        var (user, _) = await AuthHelpers.RegisterAsync(factory, "late@example.com");

        Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync($"/api/scenarios/{id}/save", null)).StatusCode);
    }

    [Fact]
    public async Task SavedScenario_IsVisibleAndEditableOnlyByOwner_AdminCanView()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "owner@example.com");
        var (other, _) = await AuthHelpers.RegisterAsync(factory, "other@example.com");
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var guest = factory.CreateClient();
        var patch = JsonContent.Create(new { title = "Чужий" });

        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/scenarios/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/scenarios/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/scenarios/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/scenarios/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PatchAsync($"/api/scenarios/{id}", patch)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PatchAsync($"/api/scenarios/{id}", patch)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsync($"/api/scenarios/{id}", patch)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/scenarios/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.PostAsJsonAsync($"/api/scenarios/{id}/publish", new { inCatalog = true })).StatusCode);
        // Заміна точки збереженого сценарію — теж лише власником (гостьові можна змінювати за id).
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.GetAsync($"/api/scenarios/{id}/points/0/alternatives")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync($"/api/scenarios/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/scenarios/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/scenarios/{id}")).StatusCode);
    }

    [Fact]
    public async Task Update_RenamesReordersRemovesAddsAndRecalculates()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "editor@example.com");
        var before = await owner.GetFromJsonAsync<ScenarioDto>($"/api/scenarios/{id}", Json);
        var ids = before!.Points.Select(p => p.Place.Id).ToList();
        Guid extra;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            extra = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Locations
                .Where(l => !ids.Contains(l.Id)).Select(l => l.Id).FirstAsync();
        }

        // Остання точка — першою, друга видалена, нова — в кінці.
        List<Guid> order = [ids[^1], ids[0], .. ids.Skip(2).Take(ids.Count - 3), extra];
        var updated = await ReadAsync<ScenarioDto>(await owner.PatchAsJsonAsync($"/api/scenarios/{id}", new
        {
            title = "  Мій вечір  ",
            startAt = "2026-12-13T10:00:00Z",
            points = order.Select(x => new { locationId = x }),
        }));

        Assert.Equal("Мій вечір", updated.Title);
        Assert.Equal(order, updated.Points.Select(p => p.Place.Id).ToList());
        Assert.Equal(Enumerable.Range(0, order.Count), updated.Points.Select(p => p.Position));
        Assert.Equal(new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc), updated.StartAt);
        Assert.True(updated.Points[0].ArriveAt >= updated.StartAt);
        Assert.All(updated.Points.Zip(updated.Points.Skip(1)), pair => Assert.True(pair.Second.ArriveAt > pair.First.ArriveAt));
        Assert.Equal(updated.Points.Sum(p => p.EstCostUah), updated.TotalCostUah);
    }

    [Fact]
    public async Task Update_ValidatesPointCountDuplicatesAndUnknownPlaces()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "editor@example.com");
        var first = (await owner.GetFromJsonAsync<ScenarioDto>($"/api/scenarios/{id}", Json))!.Points[0].Place.Id;

        var tooFew = await owner.PatchAsJsonAsync($"/api/scenarios/{id}", new { points = new[] { new { locationId = first } } });
        var duplicate = await owner.PatchAsJsonAsync($"/api/scenarios/{id}",
            new { points = new[] { new { locationId = first }, new { locationId = first } } });
        var unknown = await owner.PatchAsJsonAsync($"/api/scenarios/{id}",
            new { points = new[] { new { locationId = first }, new { locationId = Guid.NewGuid() } } });

        Assert.Contains("\"points\"", await ProblemAsync(tooFew, "out_of_range"));
        Assert.Contains("\"points\"", await ProblemAsync(duplicate, "duplicate"));
        Assert.Contains("points[1].locationId", await ProblemAsync(unknown, "not_found"));
    }

    [Fact]
    public async Task Publish_GivesPublicLink_Catalog_CopyAndUnpublish()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "author@example.com");
        var guest = factory.CreateClient();

        var link = await ReadAsync<PublishBody>(await owner.PostAsJsonAsync($"/api/scenarios/{id}/publish", new { inCatalog = false }));
        Assert.Matches("^[a-z0-9]{10}$", link.Slug);
        var page = await guest.GetFromJsonAsync<PublicBody>($"/api/p/{link.Slug}", Json);
        Assert.Equal("author", page!.AuthorName);
        Assert.False(page.Scenario.IsMine);
        Assert.Equal(1, page.ViewsCount);
        Assert.Equal(0, (await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios", Json))!.Total);

        var again = await ReadAsync<PublishBody>(await owner.PostAsJsonAsync($"/api/scenarios/{id}/publish", new { inCatalog = true }));
        Assert.Equal(link.Slug, again.Slug);
        var catalog = await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios?sort=popular", Json);
        Assert.Equal(link.Slug, Assert.Single(catalog!.Items).PublicSlug);

        // Копіювати може лише зареєстрований; копія — власний збережений сценарій.
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync($"/api/p/{link.Slug}/copy", null)).StatusCode);
        var (reader, _) = await AuthHelpers.RegisterAsync(factory, "reader@example.com");
        var copy = await ReadAsync<ScenarioDto>(await reader.PostAsync($"/api/p/{link.Slug}/copy", null));
        Assert.NotEqual(id, copy.Id);
        Assert.True(copy.IsMine);
        Assert.Null(copy.PublicSlug);
        Assert.Equal(page.Scenario.Points.Select(p => p.Place.Id), copy.Points.Select(p => p.Place.Id));
        Assert.Equal(1, (await guest.GetFromJsonAsync<PublicBody>($"/api/p/{link.Slug}", Json))!.CopiesCount);

        // Експорт — лише для зареєстрованих, зокрема для чужого опублікованого.
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/scenarios/{id}/export/google-maps")).StatusCode);
        var export = await reader.GetFromJsonAsync<ExportBody>($"/api/scenarios/{id}/export/google-maps", Json);
        Assert.StartsWith("https://www.google.com/maps/dir/?api=1&origin=", export!.Url);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/scenarios/{id}/unpublish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/p/{link.Slug}")).StatusCode);
        Assert.Equal(0, (await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios", Json))!.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"/api/scenarios/{id}/export/google-maps")).StatusCode);
    }

    [Fact]
    public async Task ListMine_SearchesByTitleAndFiltersByPublication()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, _) = await AuthHelpers.RegisterAsync(factory, "lister@example.com");
        var variants = await GenerateAsync(owner);
        foreach (var v in variants)
        {
            await owner.PostAsync($"/api/scenarios/{v.Id}/save", null);
        }

        await owner.PatchAsJsonAsync($"/api/scenarios/{variants[0].Id}", new { title = "Вечір на Подолі_100%" });
        await owner.PostAsJsonAsync($"/api/scenarios/{variants[1].Id}/publish", new { inCatalog = false });

        var found = await owner.GetFromJsonAsync<List<ScenarioCardDto>>("/api/scenarios/mine?search=%D0%BF%D0%BE%D0%B4%D0%BE%D0%BB%D1%96_100%25", Json);
        var published = await owner.GetFromJsonAsync<List<ScenarioCardDto>>("/api/scenarios/mine?published=true", Json);
        var drafts = await owner.GetFromJsonAsync<List<ScenarioCardDto>>("/api/scenarios/mine?published=false&sort=oldest", Json);

        Assert.Equal(variants[0].Id, Assert.Single(found!).Id);
        Assert.Equal(variants[1].Id, Assert.Single(published!).Id);
        Assert.Equal(2, drafts!.Count);
        Assert.True(drafts[0].CreatedAt <= drafts[1].CreatedAt);
    }

    [Fact]
    public async Task Rate_CreatesThenUpdates_AndIsReturnedOnlyToOwner()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "rater@example.com");
        Assert.Null((await owner.GetFromJsonAsync<ScenarioDto>($"/api/scenarios/{id}", Json))!.MyRating);

        var first = await ReadAsync<ScenarioRatingDto>(
            await owner.PutAsJsonAsync($"/api/scenarios/{id}/rating", new { score = 4, comment = "  Гарно, але далеко  " }));
        Assert.Equal(4, first.Score);
        Assert.Equal("Гарно, але далеко", first.Comment);

        var second = await ReadAsync<ScenarioRatingDto>(await owner.PutAsJsonAsync($"/api/scenarios/{id}/rating", new { score = 2 }));
        Assert.Equal(2, second.Score);
        Assert.Null(second.Comment);
        Assert.True(second.UpdatedAt >= first.UpdatedAt);

        var dto = await owner.GetFromJsonAsync<ScenarioDto>($"/api/scenarios/{id}", Json);
        Assert.Equal(2, dto!.MyRating!.Score);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().ScenarioRatings.CountAsync());
        }

        // На публічній сторінці оцінка власника не показується.
        var link = await ReadAsync<PublishBody>(await owner.PostAsJsonAsync($"/api/scenarios/{id}/publish", new { inCatalog = false }));
        var page = await owner.GetFromJsonAsync<PublicBody>($"/api/p/{link.Slug}", Json);
        Assert.Null(page!.Scenario.MyRating);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(null)]
    public async Task Rate_ScoreOutOfRange_Returns400(int? score)
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "range@example.com");

        var response = await owner.PutAsJsonAsync($"/api/scenarios/{id}/rating", new { score });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"field\":\"score\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Rate_TooLongComment_Returns400()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "comment@example.com");

        await ProblemAsync(await owner.PutAsJsonAsync($"/api/scenarios/{id}/rating", new { score = 3, comment = new string('a', 501) }), "too_long");
    }

    [Fact]
    public async Task Rate_GuestGets401_OtherUserAndUnknownGet404_UnsavedGets404()
    {
        await using var factory = await CreateFactoryAsync();
        var (owner, id) = await CreateSavedAsync(factory, "mine@example.com");
        var (other, _) = await AuthHelpers.RegisterAsync(factory, "stranger@example.com");
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "boss@example.com");
        var body = new { score = 5 };

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PutAsJsonAsync($"/api/scenarios/{id}/rating", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/scenarios/{id}/rating", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/scenarios/{id}/rating", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/api/scenarios/{Guid.NewGuid()}/rating", body)).StatusCode);

        // Гостьовий (незбережений) сценарій оцінити не можна.
        var guestId = (await GenerateAsync(factory.CreateClient()))[0].Id;
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/scenarios/{guestId}/rating", body)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().ScenarioRatings.AnyAsync());
    }

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var factory = new ApiFactory(postgres.ConnectionString, null, services =>
        {
            services.AddSingleton<IRoutingClient>(new FakeRoutingClient());
            services.AddSingleton<ILlmClient>(FakeLlmClient.Failing());
        });
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        await ScenarioEndpointsTests.SeedPlacesAsync(factory);
        return factory;
    }

    private static async Task<(HttpClient Owner, Guid Id)> CreateSavedAsync(ApiFactory factory, string email)
    {
        var (owner, _) = await AuthHelpers.RegisterAsync(factory, email);
        var id = (await GenerateAsync(owner))[0].Id;
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/scenarios/{id}/save", null)).StatusCode);
        return (owner, id);
    }

    private static async Task<List<ScenarioDto>> GenerateAsync(HttpClient client)
    {
        var body = await ReadAsync<GenerateBody>(await client.PostAsJsonAsync("/api/scenarios/generate", Questionnaire));
        Assert.NotEmpty(body.Variants);
        return body.Variants;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static async Task<string> ProblemAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains($"\"code\":\"{code}\"", text);
        return text;
    }

    private sealed record GenerateBody(List<ScenarioDto> Variants, string? Notice);

    private sealed record PublishBody(string Slug, bool InCatalog, DateTime PublishedAt);

    private sealed record PublicBody(ScenarioDto Scenario, string AuthorName, DateTime PublishedAt, int ViewsCount, int CopiesCount);

    private sealed record CatalogBody(List<ScenarioCardDto> Items, int Total, int Page, int PageSize);

    private sealed record ExportBody(string Url);
}
