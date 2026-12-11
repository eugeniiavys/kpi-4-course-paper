using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Admin;

/// <summary>
/// Інтеграційні тести решти адмінки (Етап 8): доступ гість/користувач/адмін, локації за статусом і масова публікація,
/// ручне створення й редагування локації, фото, пропозиція тегів, користувачі, приховування сценаріїв і подій.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdminCatalogEndpointsTests(PostgresFixture postgres) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];

    private readonly string _uploads = Directory.CreateTempSubdirectory("cityscript-uploads-").FullName;

    public static TheoryData<string, string> ProtectedEndpoints => new()
    {
        { "GET", "/api/admin/locations" },
        { "GET", $"/api/admin/locations/{Guid.NewGuid()}" },
        { "POST", "/api/admin/locations" },
        { "PUT", $"/api/admin/locations/{Guid.NewGuid()}" },
        { "PUT", $"/api/admin/locations/{Guid.NewGuid()}/status" },
        { "POST", "/api/admin/locations/publish" },
        { "POST", "/api/admin/locations/suggest-tags" },
        { "POST", $"/api/admin/locations/{Guid.NewGuid()}/photos" },
        { "DELETE", $"/api/admin/locations/{Guid.NewGuid()}/photos/0" },
        { "PUT", $"/api/admin/locations/{Guid.NewGuid()}/photos/order" },
        { "GET", "/api/admin/users" },
        { "GET", $"/api/admin/users/{Guid.NewGuid()}" },
        { "GET", "/api/admin/scenarios" },
        { "POST", $"/api/admin/scenarios/{Guid.NewGuid()}/hide" },
        { "POST", $"/api/admin/scenarios/{Guid.NewGuid()}/unhide" },
        { "GET", "/api/admin/events" },
        { "POST", $"/api/admin/events/{Guid.NewGuid()}/hide" },
        { "POST", $"/api/admin/events/{Guid.NewGuid()}/unhide" },
    };

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task AdminEndpoints_GuestGets401_UserGets403_AdminPasses(string method, string url)
    {
        await using var factory = await CreateFactoryAsync();
        var (user, _) = await AuthHelpers.RegisterAsync(factory, "user@example.com");
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode);

        // Адмін проходить авторизацію: далі — 200 для списків, а для вигаданих id чи порожнього тіла — 404/400.
        var status = (await admin.SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode;
        Assert.NotEqual(HttpStatusCode.Unauthorized, status);
        Assert.NotEqual(HttpStatusCode.Forbidden, status);
        if (method == "GET" && !url.Contains("-"))
        {
            Assert.Equal(HttpStatusCode.OK, status);
        }
    }

    [Fact]
    public async Task Admin_FiltersLocationsByStatus_ChangesStatus_AndPublishesSelected()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var a = await AddLocationAsync(factory, "Кав'ярня Сова", LocationStatus.Pending);
        var b = await AddLocationAsync(factory, "Кав'ярня Ліс", LocationStatus.Pending);
        var c = await AddLocationAsync(factory, "Музей Води", LocationStatus.Published);

        var pending = await admin.GetFromJsonAsync<LocationsPage>("/api/admin/locations?status=Pending", Json);
        Assert.Equal(2, pending!.Total);
        Assert.Equal(new Counts(2, 1, 0), pending.Counts);
        Assert.Equal(c, Assert.Single((await admin.GetFromJsonAsync<LocationsPage>("/api/admin/locations?query=води", Json))!.Items).Id);

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PutAsJsonAsync($"/api/admin/locations/{c}/status", new { status = "Rejected" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/admin/locations/{c}/status", new { })).StatusCode);

        var publish = await admin.PostAsJsonAsync("/api/admin/locations/publish", new { ids = new[] { a, b, c } });
        Assert.Equal(3, (await publish.Content.ReadFromJsonAsync<PublishBody>(Json))!.Published);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/locations/publish", new { ids = Array.Empty<Guid>() })).StatusCode);

        var all = await admin.GetFromJsonAsync<LocationsPage>("/api/admin/locations", Json);
        Assert.Equal(new Counts(0, 3, 0), all!.Counts);
    }

    [Fact]
    public async Task Admin_CreatesManualLocation_WithDistrictAndAdminTags_AndValidates()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");

        var outside = await admin.PostAsJsonAsync("/api/admin/locations", Form(lat: 49.84, lng: 24.03));
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
        Assert.Contains("\"lat\"", await outside.Content.ReadAsStringAsync());

        var badHours = await admin.PostAsJsonAsync("/api/admin/locations", Form(openingHours: "щодня з ранку"));
        Assert.Contains("\"openingHours\"", await badHours.Content.ReadAsStringAsync());

        var unknown = await admin.PostAsJsonAsync("/api/admin/locations", Form(categoryCode: "spaceport", tags: ["romantic", "nope"]));
        var unknownText = await unknown.Content.ReadAsStringAsync();
        Assert.Contains("\"categoryCode\"", unknownText);
        Assert.Contains("\"tags\"", unknownText);

        var created = await admin.PostAsJsonAsync("/api/admin/locations", Form());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dto = (await created.Content.ReadFromJsonAsync<LocationBody>(Json))!;
        Assert.Equal(("podilskyi", "Published", "Manual", true), (dto.DistrictCode, dto.Status, dto.Source, dto.IsVenue));
        Assert.Equal(["cozy", "romantic"], dto.Tags);
        Assert.Equal((short)1, dto.PriceLevel); // типовий для категорії cafe
        Assert.Equal(40, dto.VisitMinutes);

        var duplicate = await admin.PostAsJsonAsync("/api/admin/locations", Form());
        Assert.Contains("duplicate", await duplicate.Content.ReadAsStringAsync());

        // Одразу видима гостю й бере участь у генерації (Published).
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync($"/api/locations/{dto.Id}")).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tags = await db.LocationTags.Where(t => t.LocationId == dto.Id).ToListAsync();
        Assert.All(tags, t => Assert.Equal((TagSource.Admin, 1f), (t.Source, t.Confidence)));
        var location = await db.Locations.SingleAsync(l => l.Id == dto.Id);
        Assert.Null(location.OsmId);
    }

    [Fact]
    public async Task Admin_EditsLocation_KeepsUnchangedLlmTags_AndReplacesChangedOnes()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var id = await AddLocationAsync(factory, "Кав'ярня Сова", LocationStatus.Pending, llmTag: "quiet");

        var same = await admin.PutAsJsonAsync($"/api/admin/locations/{id}",
            Form(name: "Сова", tags: ["quiet"], lat: 50.47, lng: 30.50, openingHours: "Mo-Su 09:00-21:00"));
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        var dto = (await same.Content.ReadFromJsonAsync<LocationBody>(Json))!;
        Assert.Equal(("Сова", "Mo-Su 09:00-21:00", "Pending"), (dto.Name, dto.OpeningHours, dto.Status));
        Assert.Equal(50.47, dto.Lat, 5);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(TagSource.Llm, (await db.LocationTags.SingleAsync(t => t.LocationId == id)).Source);
        }

        var changed = await admin.PutAsJsonAsync($"/api/admin/locations/{id}", Form(name: "Сова", tags: ["quiet", "art"]));
        Assert.Equal(["art", "quiet"], (await changed.Content.ReadFromJsonAsync<LocationBody>(Json))!.Tags);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.All(await db.LocationTags.Where(t => t.LocationId == id).ToListAsync(), t => Assert.Equal(TagSource.Admin, t.Source));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/admin/locations/{Guid.NewGuid()}", Form())).StatusCode);
    }

    [Fact]
    public async Task Admin_UploadsReordersAndDeletesPhotos()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var id = await AddLocationAsync(factory, "Кав'ярня Сова", LocationStatus.Published, photo: "locations/curated.jpg");

        var notImage = await admin.PostAsync($"/api/admin/locations/{id}/photos", Upload("x.jpg", "GIF89a"u8.ToArray()));
        Assert.Equal(HttpStatusCode.BadRequest, notImage.StatusCode);

        var uploaded = await admin.PostAsync($"/api/admin/locations/{id}/photos", Upload("sova.jpg", Jpeg));
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var photos = (await uploaded.Content.ReadFromJsonAsync<LocationBody>(Json))!.Photos;
        Assert.Equal(2, photos.Count);
        Assert.Equal("locations/curated.jpg", photos[0].Path);
        Assert.StartsWith($"locations/{id}/admin_", photos[1].Path);
        var file = Path.Combine(_uploads, photos[1].Path);
        Assert.True(File.Exists(file));
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(photos[1].Url)).StatusCode);

        var reordered = await admin.PutAsJsonAsync($"/api/admin/locations/{id}/photos/order", new { paths = new[] { photos[1].Path, photos[0].Path } });
        Assert.Equal(photos[1].Path, (await reordered.Content.ReadFromJsonAsync<LocationBody>(Json))!.Photos[0].Path);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PutAsJsonAsync($"/api/admin/locations/{id}/photos/order", new { paths = new[] { photos[0].Path } })).StatusCode);

        var deleted = await admin.DeleteAsync($"/api/admin/locations/{id}/photos/0");
        Assert.Equal("locations/curated.jpg", Assert.Single((await deleted.Content.ReadFromJsonAsync<LocationBody>(Json))!.Photos).Path);
        Assert.False(File.Exists(file));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/admin/locations/{id}/photos/5")).StatusCode);
    }

    [Fact]
    public async Task Admin_GetsSuggestedTags_OrServiceUnavailableWhenLlmFails()
    {
        await using var factory = await CreateFactoryAsync(FakeLlmClient.TagEveryPlace("cozy", 0.9));
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");

        var response = await admin.PostAsJsonAsync("/api/admin/locations/suggest-tags", new { name = "Сова", categoryCode = "cafe" });
        var body = (await response.Content.ReadFromJsonAsync<SuggestBody>(Json))!;
        Assert.Equal(["cozy"], body.Tags);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/locations/suggest-tags", new { name = "" })).StatusCode);

        await using var failing = await CreateFactoryAsync(FakeLlmClient.Failing());
        var admin2 = await AuthHelpers.RegisterAdminAsync(failing, "admin2@example.com");
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await admin2.PostAsJsonAsync("/api/admin/locations/suggest-tags", new { name = "Сова", categoryCode = "cafe" })).StatusCode);
    }

    [Fact]
    public async Task Admin_ListsUsers_WithSearchRoleFilterAndCounts()
    {
        await using var factory = await CreateFactoryAsync();
        var (_, userAuth) = await AuthHelpers.RegisterAsync(factory, "olena@example.com");
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        await AddScenarioAsync(factory, userAuth.User.Id, "Вечір на Подолі", published: true);

        var all = await admin.GetFromJsonAsync<UsersPage>("/api/admin/users", Json);
        Assert.Equal(2, all!.Total);
        var olena = Assert.Single((await admin.GetFromJsonAsync<UsersPage>("/api/admin/users?query=OLENA", Json))!.Items);
        Assert.Equal((1, 1, "User"), (olena.SavedCount, olena.PublishedCount, olena.Role));
        Assert.Equal("admin@example.com", Assert.Single((await admin.GetFromJsonAsync<UsersPage>("/api/admin/users?role=Admin", Json))!.Items).Email);

        var card = await admin.GetFromJsonAsync<UserCard>($"/api/admin/users/{olena.Id}", Json);
        Assert.Equal("Вечір на Подолі", Assert.Single(card!.Scenarios).Title);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/admin/users/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Admin_HidesScenarioWithReason_AndItDisappearsFromCatalogAndPublicLink()
    {
        await using var factory = await CreateFactoryAsync();
        var (_, userAuth) = await AuthHelpers.RegisterAsync(factory, "olena@example.com");
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var (id, slug) = await AddScenarioAsync(factory, userAuth.User.Id, "Вечір на Подолі", published: true);
        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/p/{slug}")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/scenarios/{id}/hide", new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/admin/scenarios/{id}/hide", new { reason = "Спам" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/p/{slug}")).StatusCode);
        var hidden = Assert.Single((await admin.GetFromJsonAsync<ScenariosPage>("/api/admin/scenarios?hidden=true", Json))!.Items);
        Assert.Equal(("Спам", "olena@example.com"), (hidden.HiddenReason, hidden.OwnerEmail));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/admin/scenarios/{id}/unhide", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/p/{slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/admin/scenarios/{Guid.NewGuid()}/hide", new { reason = "x" })).StatusCode);
    }

    [Fact]
    public async Task Admin_HidesAndRestoresEvent()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var venue = await AddLocationAsync(factory, "Жовтневий палац", LocationStatus.Published);
        Guid eventId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var e = new Event
            {
                Title = "Концерт органної музики", VenueId = venue, StartsAt = DateTime.UtcNow.AddDays(2),
                SourceId = SeedData.ConcertUaSourceId, Status = EventStatus.Published, SourceUrl = "https://concert.ua/x",
            };
            db.Events.Add(e);
            await db.SaveChangesAsync();
            eventId = e.Id;
        }

        var listed = Assert.Single((await admin.GetFromJsonAsync<EventsPage>("/api/admin/events?query=палац", Json))!.Items);
        Assert.Equal(("Жовтневий палац", "Published"), (listed.VenueName, listed.Status));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/admin/events/{eventId}/hide", null)).StatusCode);
        Assert.Equal("Hidden", Assert.Single((await admin.GetFromJsonAsync<EventsPage>("/api/admin/events?status=Hidden", Json))!.Items).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/admin/events/{eventId}/unhide", null)).StatusCode);
        Assert.Equal("Published", Assert.Single((await admin.GetFromJsonAsync<EventsPage>("/api/admin/events", Json))!.Items).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/admin/events/{Guid.NewGuid()}/hide", null)).StatusCode);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_uploads, recursive: true);
        }
        catch (IOException)
        {
            // Тимчасова тека — не критично, якщо файл ще зайнятий.
        }
    }

    private sealed record Counts(int Pending, int Published, int Rejected);

    private sealed record LocationItem(Guid Id, string Name, string Status);

    private sealed record LocationsPage(List<LocationItem> Items, int Total, Counts Counts);

    private sealed record PublishBody(int Published);

    private sealed record PhotoBody(string Path, string Url);

    private sealed record LocationBody(
        Guid Id, string Name, string DistrictCode, double Lat, string? OpeningHours, short PriceLevel, int VisitMinutes,
        List<string> Tags, List<PhotoBody> Photos, bool IsVenue, string Status, string Source);

    private sealed record SuggestBody(List<string> Tags, float Confidence);

    private sealed record UserItem(Guid Id, string Email, string Role, int SavedCount, int PublishedCount);

    private sealed record UsersPage(List<UserItem> Items, int Total);

    private sealed record UserScenario(Guid Id, string Title);

    private sealed record UserCard(Guid Id, List<UserScenario> Scenarios);

    private sealed record ScenarioItem(Guid Id, string? OwnerEmail, bool IsHiddenByAdmin, string? HiddenReason);

    private sealed record ScenariosPage(List<ScenarioItem> Items, int Total);

    private sealed record EventItem(Guid Id, string Title, string? VenueName, string Status);

    private sealed record EventsPage(List<EventItem> Items, int Total);

    private static object Form(
        string name = "Кав'ярня «Сова»",
        string categoryCode = "cafe",
        double lat = 50.4650,
        double lng = 30.5150,
        string? openingHours = null,
        string[]? tags = null) => new
    {
        name,
        description = "Затишна кав'ярня на Подолі",
        categoryCode,
        address = "вул. Сагайдачного, 1",
        lat,
        lng,
        openingHours,
        tags = tags ?? ["romantic", "cozy"],
        isVenue = true,
    };

    private static MultipartFormDataContent Upload(string fileName, byte[] bytes) =>
        new() { { new ByteArrayContent(bytes), "file", fileName } };

    private async Task<ApiFactory> CreateFactoryAsync(ILlmClient? llm = null)
    {
        var factory = new ApiFactory(postgres.ConnectionString,
            new Dictionary<string, string?> { ["Uploads:Path"] = _uploads },
            services => services.AddSingleton(llm ?? FakeLlmClient.Failing()));
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        return factory;
    }

    private static async Task<Guid> AddLocationAsync(ApiFactory factory, string name, LocationStatus status, string? llmTag = null, string? photo = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var location = new Location
        {
            Name = name,
            CategoryCode = "cafe",
            DistrictCode = "podilskyi",
            Point = KyivGeo.CreatePoint(50.4650, 30.5150),
            VisitMinutes = 40,
            Source = LocationSource.Osm,
            OsmType = "node",
            OsmId = Random.Shared.NextInt64(1, long.MaxValue),
            Status = status,
            PhotoPaths = photo is null ? [] : [photo],
        };
        if (llmTag is not null)
        {
            location.Tags.Add(new LocationTag { TagCode = llmTag, Confidence = 0.7f, Source = TagSource.Llm });
            location.AtmosphereConfidence = 0.7f;
        }

        db.Locations.Add(location);
        await db.SaveChangesAsync();
        return location.Id;
    }

    private static async Task<(Guid Id, string Slug)> AddScenarioAsync(ApiFactory factory, Guid ownerId, string title, bool published)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var slug = "s" + Guid.NewGuid().ToString("N")[..10];
        var scenario = new Scenario
        {
            OwnerId = ownerId,
            Title = title,
            Params = "{}",
            StartPoint = KyivGeo.CreatePoint(50.4650, 30.5150),
            StartAt = DateTime.UtcNow,
            IsSaved = true,
            PublicSlug = published ? slug : null,
            PublishedAt = published ? DateTime.UtcNow : null,
            IsInCatalog = published,
        };
        db.Scenarios.Add(scenario);
        await db.SaveChangesAsync();
        return (scenario.Id, slug);
    }
}
