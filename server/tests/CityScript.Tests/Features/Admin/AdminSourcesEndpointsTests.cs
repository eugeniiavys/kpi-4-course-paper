using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Features.Moderation.ApproveModerationItem;
using CityScript.Api.Features.Moderation.RejectModerationItem;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Admin;

/// <summary>
/// Інтеграційні тести адмінки «Джерела + черга модерації» і довідника майданчиків:
/// доступ гостя (401), користувача (403) й адміна, ручний запуск (202 / 409), схвалення й відхилення.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdminSourcesEndpointsTests(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static TheoryData<string, string> ProtectedEndpoints => new()
    {
        { "GET", "/api/admin/sources" },
        { "GET", "/api/admin/runs" },
        { "GET", $"/api/admin/runs/{Guid.NewGuid()}" },
        { "POST", $"/api/admin/sources/{SeedData.TelegramSourceId}/run" },
        { "GET", "/api/admin/moderation" },
        { "POST", $"/api/admin/moderation/{Guid.NewGuid()}/reject" },
        { "GET", "/api/admin/venues" },
        { "DELETE", $"/api/admin/venues/{Guid.NewGuid()}" },
    };

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task AdminEndpoints_RejectGuestAndUser(string method, string url)
    {
        await using var factory = await CreateFactoryAsync();
        var (user, _) = await AuthHelpers.RegisterAsync(factory, "user@example.com");

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode);
    }

    [Fact]
    public async Task Admin_ListsSources_RunsInBackground_AndGetsConflictWhileRunning()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");

        var sources = await admin.GetFromJsonAsync<List<SourceBody>>("/api/admin/sources", Json);
        Assert.Contains(sources!, s => s.Id == SeedData.TelegramSourceId && s.Kind == "Telegram");
        Assert.Contains(sources!, s => s.Id == SeedData.ConcertUaSourceId && s.Kind == "TicketSite");

        var run = await admin.PostAsync($"/api/admin/sources/{SeedData.TelegramSourceId}/run", null);
        Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
        var runId = (await run.Content.ReadFromJsonAsync<RunBody>(Json))!.RunId;

        // Фоновий воркер виконує запуск (фейкова сторінка каналу — порожня).
        RunDto? state = null;
        for (var i = 0; i < 100 && state?.Status is not ("Succeeded" or "Failed"); i++)
        {
            await Task.Delay(100);
            state = await admin.GetFromJsonAsync<RunDto>($"/api/admin/runs/{runId}", Json);
        }

        Assert.Equal("Succeeded", state!.Status);
        Assert.Equal("Admin", state.TriggeredBy);
        Assert.Contains((await admin.GetFromJsonAsync<List<RunDto>>("/api/admin/runs", Json))!, r => r.Id == runId);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.NotNull((await db.Sources.SingleAsync(s => s.Id == SeedData.TelegramSourceId)).NextRunAt);
            db.SourceRuns.Add(new SourceRun
            {
                SourceId = SeedData.TelegramSourceId, Status = SourceRunStatus.Running, StartedAt = DateTime.UtcNow,
                TriggeredBy = RunTrigger.Schedule,
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/admin/sources/{SeedData.TelegramSourceId}/run", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/admin/sources/{Guid.NewGuid()}/run", null)).StatusCode);
    }

    [Fact]
    public async Task Admin_ApprovesWithEdits_LearnsVenueAlias_AndRejects()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var venueId = await AddVenueAsync(factory);
        var first = await AddModerationItemAsync(factory, "Різдво при свічках", "Будинок архітектора");
        var second = await AddModerationItemAsync(factory, "Реклама курсу", null);

        var queue = await admin.GetFromJsonAsync<List<ModerationBody>>("/api/admin/moderation", Json);
        Assert.Equal(2, queue!.Count);
        Assert.Equal("NoVenueMatch", queue[0].Reason);

        var startsAt = DateTime.UtcNow.Date.AddDays(4).AddHours(16);
        var invalid = await admin.PostAsJsonAsync($"/api/admin/moderation/{first}/approve",
            new { title = "", startsAt, endsAt = startsAt.AddHours(-1), venueId });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var approve = await admin.PostAsJsonAsync($"/api/admin/moderation/{first}/approve",
            new { title = "Різдвяна музика при свічках", startsAt, endsAt = startsAt.AddHours(2), venueId, priceMin = 450 });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync($"/api/admin/moderation/{first}/approve", new { title = "x", startsAt, venueId })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/admin/moderation/{second}/reject", null)).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<List<ModerationBody>>("/api/admin/moderation", Json))!);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var e = await db.Events.SingleAsync();
        Assert.Equal(("Різдвяна музика при свічках", venueId, 450, Interest.Culture), (e.Title, e.VenueId, e.PriceMin, e.Interest));
        Assert.Equal(EventStatus.Published, e.Status);
        var item = await db.ModerationItems.SingleAsync(m => m.Id == first);
        Assert.Equal((ModerationStatus.Approved, e.Id), (item.Status, item.EventId));
        Assert.NotNull(item.ResolvedById);
        Assert.Equal(["Будинок архітектора"], await db.VenueAliases.Where(a => a.LocationId == venueId).Select(a => a.Alias).ToListAsync());
        Assert.Equal(ModerationStatus.Rejected, (await db.ModerationItems.SingleAsync(m => m.Id == second)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApproveOrReject_ItemResolvedConcurrently_Returns409_AndKeepsFirstDecision(bool approve)
    {
        await using var factory = await CreateFactoryAsync();
        var id = await AddModerationItemAsync(factory, "Подвійний клік", null);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Вікно гонки: обробник уже прочитав елемент як Pending, а інший запит тим часом його розглянув.
        await db.ModerationItems.SingleAsync(m => m.Id == id);
        var first = approve ? ModerationStatus.Rejected : ModerationStatus.Approved;
        await using (var other = factory.Services.CreateAsyncScope())
        {
            await other.ServiceProvider.GetRequiredService<AppDbContext>().ModerationItems.Where(m => m.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.Status, first).SetProperty(m => m.ResolvedAt, DateTime.UtcNow));
        }

        var result = approve
            ? await new ApproveModerationItem.Handler(db).HandleAsync(id,
                new ApproveModerationItem.Request("Подвійний клік", DateTime.UtcNow.AddDays(4), null, null, null, null), Guid.NewGuid(), default)
            : await new RejectModerationItem.Handler(db).HandleAsync(id, Guid.NewGuid(), default);

        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        await using var check = factory.Services.CreateAsyncScope();
        var fresh = check.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(first, (await fresh.ModerationItems.SingleAsync(m => m.Id == id)).Status);
        Assert.Equal(0, await fresh.Events.CountAsync());
    }

    [Fact]
    public async Task Admin_ManagesVenueAliases()
    {
        await using var factory = await CreateFactoryAsync();
        var admin = await AuthHelpers.RegisterAdminAsync(factory, "admin@example.com");
        var venueId = await AddVenueAsync(factory);

        var added = await admin.PostAsJsonAsync($"/api/admin/venues/{venueId}/aliases", new { alias = "Будинок архітектора" });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var aliasId = (await added.Content.ReadFromJsonAsync<AliasBody>(Json))!.Id;
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync($"/api/admin/venues/{venueId}/aliases", new { alias = "будинок АРХІТЕКТОРА" })).StatusCode);

        var found = await admin.GetFromJsonAsync<List<VenueBody>>("/api/admin/venues?query=архітектора", Json);
        Assert.Equal(venueId, Assert.Single(found!).Id);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/venues/{venueId}/aliases/{aliasId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/venues/{venueId}")).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<List<VenueBody>>("/api/admin/venues", Json))!);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/admin/venues", new { locationId = venueId })).StatusCode);
        Assert.Single((await admin.GetFromJsonAsync<List<VenueBody>>("/api/admin/venues", Json))!);
    }

    private sealed record SourceBody(Guid Id, string Kind, string Name);

    private sealed record RunBody(Guid RunId);

    private sealed record RunDto(Guid Id, string Status, string TriggeredBy);

    private sealed record ModerationBody(Guid Id, string Reason, string Status);

    private sealed record AliasBody(Guid Id, string Value);

    private sealed record VenueBody(Guid Id, string Name);

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var http = new FakeHttpHandler(_ => "<html></html>");
        var factory = new ApiFactory(postgres.ConnectionString, configureServices: services =>
        {
            services.AddSingleton<ILlmClient>(FakeLlmClient.Failing());
            services.AddHttpClient(TelegramChannelClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => http);
        });
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        return factory;
    }

    private static async Task<Guid> AddVenueAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var venue = new Location
        {
            Name = "Будинок архітектора (Спілка архітекторів)",
            CategoryCode = "arts_centre",
            DistrictCode = "podilskyi",
            Point = KyivGeo.CreatePoint(50.4521, 30.5010),
            VisitMinutes = 60,
            Source = LocationSource.Manual,
            IsVenue = true,
        };
        db.Locations.Add(venue);
        await db.SaveChangesAsync();
        return venue.Id;
    }

    private static async Task<Guid> AddModerationItemAsync(ApiFactory factory, string title, string? venueName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var extracted = new ExtractedEvent(title, DateTime.UtcNow.AddDays(4), null, venueName, null, null, "culture", ["romantic"],
            0.9, null, null, "https://t.me/afficherkyiv/1", null);
        var item = new ModerationItem
        {
            SourceId = SeedData.TelegramSourceId,
            Extracted = JsonSerializer.Serialize(extracted, EventIntake.Json),
            Reason = ModerationReason.NoVenueMatch,
            Status = ModerationStatus.Pending,
        };
        db.ModerationItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }
}
