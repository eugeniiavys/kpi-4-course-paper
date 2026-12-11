using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CityScript.Api.Common.Geo;
using CityScript.Api.Common.Time;
using CityScript.Api.Domain;
using CityScript.Api.Features.Events.ListEvents;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Catalog;

/// <summary>
/// Інтеграційні тести каталогу (Етап 5): фільтри локацій, картка з усіма фото й зовнішніми посиланнями,
/// найближчі події майданчика, каталог подій і фільтри опублікованих сценаріїв. Усе — для гостя.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CatalogEndpointsTests(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Locations_OnlyPublished_FilteredByQueryCategoryDistrictTagsAndPrice()
    {
        await using var factory = await CreateFactoryAsync();
        var guest = factory.CreateClient();
        var cafe = await AddLocationAsync(factory, "Кав'ярня Сова", "cafe", "podilskyi", price: 1, tags: ["cozy", "romantic"], photos: ["a/1.jpg", "a/2.jpg"]);
        await AddLocationAsync(factory, "Кав'ярня Ліс", "cafe", "pecherskyi", price: 2, tags: ["cozy"]);
        await AddLocationAsync(factory, "Музей Води", "museum", "podilskyi", price: 1, tags: ["romantic"]);
        await AddLocationAsync(factory, "Кав'ярня Прихована", "cafe", "podilskyi", status: LocationStatus.Pending);

        var all = await guest.GetFromJsonAsync<LocationsPage>("/api/locations", Json);
        Assert.Equal(3, all!.Total);
        Assert.Equal(cafe, all.Items[0].Id); // «рекомендовані»: спершу з фото
        Assert.Equal((2, "/uploads/a/1.jpg"), (all.Items[0].PhotoCount, all.Items[0].PhotoUrl));

        Assert.Equal(2, (await guest.GetFromJsonAsync<LocationsPage>("/api/locations?query=кав", Json))!.Total);
        Assert.Equal(2, (await guest.GetFromJsonAsync<LocationsPage>("/api/locations?categories=cafe", Json))!.Total);
        Assert.Equal(3, (await guest.GetFromJsonAsync<LocationsPage>("/api/locations?categories=cafe,museum", Json))!.Total);
        Assert.Equal(1, (await guest.GetFromJsonAsync<LocationsPage>("/api/locations?interest=Culture", Json))!.Total);
        Assert.Equal(2, (await guest.GetFromJsonAsync<LocationsPage>("/api/locations?districts=podilskyi", Json))!.Total);
        Assert.Equal(cafe, Assert.Single((await guest.GetFromJsonAsync<LocationsPage>("/api/locations?tags=cozy&tags=romantic", Json))!.Items).Id);
        Assert.Equal(2, (await guest.GetFromJsonAsync<LocationsPage>("/api/locations?price=1", Json))!.Total);
        Assert.Equal(cafe, Assert.Single((await guest.GetFromJsonAsync<LocationsPage>("/api/locations?districts=podilskyi&categories=cafe&price=1", Json))!.Items).Id);

        var byName = await guest.GetFromJsonAsync<LocationsPage>("/api/locations?sort=name", Json);
        Assert.Equal(["Кав'ярня Ліс", "Кав'ярня Сова", "Музей Води"], byName!.Items.Select(i => i.Name));
    }

    [Theory]
    [InlineData("/api/locations?page=2147483647", HttpStatusCode.OK)]
    [InlineData("/api/events?page=2147483647", HttpStatusCode.OK)]
    [InlineData("/api/catalog/scenarios?page=2147483647", HttpStatusCode.OK)]
    [InlineData("/api/locations?query=a%00b", HttpStatusCode.BadRequest)]
    [InlineData("/api/events?query=a%00b", HttpStatusCode.BadRequest)]
    public async Task HugePageOrNulByte_IsClientError_Not500(string url, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        await AddLocationAsync(factory, "Кав'ярня Сова", "cafe", "podilskyi");

        var response = await factory.CreateClient().GetAsync(url);

        Assert.Equal(expected, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (expected == HttpStatusCode.OK)
        {
            Assert.Equal(0, json.RootElement.GetProperty("items").GetArrayLength());
        }
        else
        {
            Assert.Equal("bad_request", json.RootElement.GetProperty("type").GetString());
        }
    }

    [Fact]
    public async Task LocationCard_ReturnsAllPhotos_NormalizedLinks_AndUpcomingVenueEvents()
    {
        await using var factory = await CreateFactoryAsync();
        var guest = factory.CreateClient();
        var hill = await AddLocationAsync(factory, "Володимирська гірка", "viewpoint", "podilskyi",
            photos: ["locations/h/1.jpg", "locations/h/2.jpg", "locations/h/3.jpg"]);
        var bar = await AddLocationAsync(factory, "Бар Сова", "bar", "podilskyi", sourceUrl: "https://www.instagram.com/sova.bar/?hl=uk", isVenue: true);
        var museum = await AddLocationAsync(factory, "Музей Води", "museum", "podilskyi", sourceUrl: "www.museum.kyiv.ua");
        var hidden = await AddLocationAsync(factory, "Прихований", "cafe", "podilskyi", status: LocationStatus.Rejected);
        await AddEventAsync(factory, "Джаз у Сові", bar, DateTime.UtcNow.AddDays(2));
        await AddEventAsync(factory, "Минулий концерт", bar, DateTime.UtcNow.AddDays(-1));
        await AddEventAsync(factory, "Прихований концерт", bar, DateTime.UtcNow.AddDays(3), EventStatus.Hidden);

        var card = await guest.GetFromJsonAsync<LocationCardBody>($"/api/locations/{hill}", Json);
        Assert.Equal(["/uploads/locations/h/1.jpg", "/uploads/locations/h/2.jpg", "/uploads/locations/h/3.jpg"], card!.PhotoUrls);
        Assert.Equal((null, null), (card.WebsiteUrl, card.InstagramUrl));
        Assert.Empty(card.UpcomingEvents);

        var venue = await guest.GetFromJsonAsync<LocationCardBody>($"/api/locations/{bar}", Json);
        Assert.Equal((null, "https://instagram.com/sova.bar"), (venue!.WebsiteUrl, venue.InstagramUrl));
        Assert.Equal("placeholder", venue.PhotoSource);
        Assert.Equal("Джаз у Сові", Assert.Single(venue.UpcomingEvents).Title);

        var site = await guest.GetFromJsonAsync<LocationCardBody>($"/api/locations/{museum}", Json);
        Assert.Equal(("https://www.museum.kyiv.ua/", null), (site!.WebsiteUrl, site.InstagramUrl));

        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/locations/{hidden}")).StatusCode);
    }

    [Fact]
    public async Task Events_OnlyPublishedFuture_FilteredByDateInterestDistrictPriceAndQuery()
    {
        await using var factory = await CreateFactoryAsync();
        var guest = factory.CreateClient();
        var theatre = await AddLocationAsync(factory, "Театр на Подолі", "theatre", "podilskyi", isVenue: true);
        var club = await AddLocationAsync(factory, "Клуб Атлас", "nightclub", "pecherskyi", isVenue: true);
        var rejected = await AddLocationAsync(factory, "Закритий клуб", "nightclub", "podilskyi", isVenue: true, status: LocationStatus.Rejected);
        var now = DateTime.UtcNow;
        await AddEventAsync(factory, "Вистава «Сон»", theatre, now.AddDays(1), priceMin: 400, sourceUrl: "https://concert.ua/uk/event/son", ticketUrl: "https://concert.ua/uk/booking/son");
        await AddEventAsync(factory, "Вечірка Техно", club, now.AddDays(2), priceMin: 0, priceMax: 0, interest: Interest.Nightlife);
        await AddEventAsync(factory, "Вчорашня вистава", theatre, now.AddDays(-1));
        await AddEventAsync(factory, "Прихована вистава", theatre, now.AddDays(1), EventStatus.Hidden);
        await AddEventAsync(factory, "Подія закритого клубу", rejected, now.AddDays(1));

        var all = await guest.GetFromJsonAsync<EventsPage>("/api/events", Json);
        Assert.Equal(["Вистава «Сон»", "Вечірка Техно"], all!.Items.Select(e => e.Title));
        var first = all.Items[0];
        Assert.Equal(("https://concert.ua/uk/event/son", "https://concert.ua/uk/booking/son"), (first.SourceUrl, first.TicketUrl));
        Assert.Equal(("Театр на Подолі", "podilskyi"), (first.Venue!.Name, first.Venue.DistrictCode));

        Assert.Equal("Вечірка Техно", Assert.Single((await guest.GetFromJsonAsync<EventsPage>("/api/events?price=free", Json))!.Items).Title);
        Assert.Equal("Вистава «Сон»", Assert.Single((await guest.GetFromJsonAsync<EventsPage>("/api/events?price=paid", Json))!.Items).Title);
        Assert.Equal("Вистава «Сон»", Assert.Single((await guest.GetFromJsonAsync<EventsPage>("/api/events?district=podilskyi", Json))!.Items).Title);
        Assert.Equal("Вистава «Сон»", Assert.Single((await guest.GetFromJsonAsync<EventsPage>("/api/events?interest=culture", Json))!.Items).Title);
        Assert.Equal("Вечірка Техно", Assert.Single((await guest.GetFromJsonAsync<EventsPage>("/api/events?interest=Nightlife", Json))!.Items).Title);
        Assert.Equal("Вечірка Техно", Assert.Single((await guest.GetFromJsonAsync<EventsPage>("/api/events?query=атлас", Json))!.Items).Title);

        var day = DateOnly.FromDateTime(KyivTime.ToLocal(now.AddDays(2))).ToString("yyyy-MM-dd");
        Assert.Equal("Вечірка Техно", Assert.Single((await guest.GetFromJsonAsync<EventsPage>($"/api/events?when=date&date={day}", Json))!.Items).Title);

        var invalid = await guest.GetAsync("/api/events?when=date&date=10.12.2026&price=cheap");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var text = await invalid.Content.ReadAsStringAsync();
        Assert.Contains("\"field\":\"date\"", text);
        Assert.Contains("\"field\":\"price\"", text);
    }

    [Theory]
    [InlineData("2026-12-09T10:00:00Z", "2026-12-12T00:00:00+02:00", "2026-12-14T00:00:00+02:00")] // середа → найближчі сб–нд
    [InlineData("2026-12-13T10:00:00Z", "2026-12-13T10:00:00Z", "2026-12-14T00:00:00+02:00")] // неділя → до кінця дня
    public void WeekendRange_UsesKyivTime(string now, string from, string to)
    {
        var (f, t) = ListEvents.Range(ListEvents.When.Weekend, null, DateTimeOffset.Parse(now).UtcDateTime);
        Assert.Equal(DateTimeOffset.Parse(from).UtcDateTime, f);
        Assert.Equal(DateTimeOffset.Parse(to).UtcDateTime, t);
    }

    [Fact]
    public async Task ScenarioCatalog_FiltersByDistrictBudgetDurationAndInterest()
    {
        await using var factory = await CreateFactoryAsync();
        var guest = factory.CreateClient();
        await AddScenarioAsync(factory, "Подільський вечір", """{"startDistrictCode":"podilskyi","durationHours":3,"interests":["Food","Nightlife"]}""", cost: 800);
        await AddScenarioAsync(factory, "Печерськ безкоштовно", """{"startDistrictCode":"pecherskyi","durationHours":2,"interests":["History"]}""", cost: 0);
        await AddScenarioAsync(factory, "Чернетка", """{"startDistrictCode":"podilskyi","durationHours":3,"interests":["Food"]}""", cost: 0, inCatalog: false);

        Assert.Equal(2, (await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios", Json))!.Total);
        Assert.Equal("Подільський вечір", Assert.Single((await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios?district=podilskyi", Json))!.Items).Title);
        Assert.Equal("Печерськ безкоштовно", Assert.Single((await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios?maxBudget=0", Json))!.Items).Title);
        Assert.Equal("Подільський вечір", Assert.Single((await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios?duration=3", Json))!.Items).Title);
        Assert.Equal("Подільський вечір", Assert.Single((await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios?interest=Nightlife", Json))!.Items).Title);
        Assert.Equal(0, (await guest.GetFromJsonAsync<CatalogBody>("/api/catalog/scenarios?district=pecherskyi&interest=Food", Json))!.Total);
    }

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var factory = new ApiFactory(postgres.ConnectionString);
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        await factory.AddDistrictAsync("pecherskyi", 30.52, 50.40, 30.60, 50.44);
        return factory;
    }

    private static async Task<Guid> AddLocationAsync(
        ApiFactory factory, string name, string category, string district, short price = 1, string[]? tags = null, string[]? photos = null,
        string? sourceUrl = null, bool isVenue = false, LocationStatus status = LocationStatus.Published)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var location = new Location
        {
            Name = name,
            CategoryCode = category,
            DistrictCode = district,
            Point = district == "podilskyi" ? KyivGeo.CreatePoint(50.4650, 30.5150) : KyivGeo.CreatePoint(50.4300, 30.5500),
            PriceLevel = price,
            VisitMinutes = 40,
            Source = LocationSource.Manual,
            Status = status,
            IsVenue = isVenue,
            SourceUrl = sourceUrl,
            PhotoPaths = [.. photos ?? []],
        };
        foreach (var tag in tags ?? [])
        {
            location.Tags.Add(new LocationTag { TagCode = tag, Confidence = 1f, Source = TagSource.Admin });
        }

        db.Locations.Add(location);
        await db.SaveChangesAsync();
        return location.Id;
    }

    private static async Task AddEventAsync(
        ApiFactory factory, string title, Guid venueId, DateTime startsAt, EventStatus status = EventStatus.Published,
        int? priceMin = null, int? priceMax = null, Interest? interest = null, string? sourceUrl = null, string? ticketUrl = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Events.Add(new Event
        {
            Title = title,
            VenueId = venueId,
            StartsAt = startsAt,
            PriceMin = priceMin,
            PriceMax = priceMax,
            Interest = interest,
            SourceId = SeedData.OsmSourceId,
            SourceUrl = sourceUrl,
            TicketUrl = ticketUrl,
            Status = status,
        });
        await db.SaveChangesAsync();
    }

    private static async Task AddScenarioAsync(ApiFactory factory, string title, string paramsJson, int cost, bool inCatalog = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Scenarios.Add(new Scenario
        {
            Title = title,
            Params = paramsJson,
            StartPoint = KyivGeo.CreatePoint(50.4650, 30.5150),
            StartAt = DateTime.UtcNow,
            TotalCostUah = cost,
            IsSaved = true,
            PublicSlug = "s" + Guid.NewGuid().ToString("N")[..10],
            PublishedAt = DateTime.UtcNow,
            IsInCatalog = inCatalog,
        });
        await db.SaveChangesAsync();
    }

    private sealed record LocationItem(Guid Id, string Name, string? PhotoUrl, int PhotoCount);

    private sealed record LocationsPage(List<LocationItem> Items, int Total);

    private sealed record UpcomingEvent(Guid Id, string Title);

    private sealed record LocationCardBody(
        List<string> PhotoUrls, string PhotoSource, string? WebsiteUrl, string? InstagramUrl, List<UpcomingEvent> UpcomingEvents);

    private sealed record VenueBody(Guid Id, string Name, string DistrictCode);

    private sealed record EventItem(string Title, string? SourceUrl, string? TicketUrl, VenueBody? Venue);

    private sealed record EventsPage(List<EventItem> Items, int Total);

    private sealed record CatalogItem(string Title);

    private sealed record CatalogBody(List<CatalogItem> Items, int Total);
}
