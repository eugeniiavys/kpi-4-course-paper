using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using CityScript.Api.Common.Geo;
using CityScript.Api.Common.Time;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Seed;
using CityScript.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Ingestion;

/// <summary>
/// Інтеграційні тести збору подій: сторінки t.me/s і Concert.ua — з фейкового HTTP, Haiku — фейк.
/// Перевіряють префільтр, відсів LLM, публікацію, чергу модерації, дублікати й ідемпотентність.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EventCollectorTests(PostgresFixture postgres)
{
    private const string Footer = "🍁 Аффішер Києва підкаже, куди сьогодні піти. Підписуйся!";

    private static readonly DateTime EventDay = DateTime.UtcNow.Date.AddDays(3);

    [Fact]
    public async Task Telegram_FiltersSpam_PublishesMatchedEvents_QueuesUnknownVenues_AndIsIdempotent()
    {
        var posts = new (int Id, string Text, bool Photo)[]
        {
            (101, $"🔥 «Сусіди Стерплять»: додатковий концерт!\n📍 ATLAS, вул. Січових Стрільців, 37\n💰 від 650 грн\n\n{Footer}", true),
            (102, $"🎄 Вечір різдвяної музики при свічках\n📍 Будинок архітектора\n\n{Footer}", true),
            (103, "Знижка 30% на суші з доставкою по всьому Києву — замовляйте вже сьогодні!", true),
            (104, "Сніжний Київ", false),
            (105, "Мега розпродаж зимового одягу у ТРЦ, поспішайте! #реклама", true),
            (106, $"Фотозвіт з минулої вечірки в Atlas — дякуємо, що були з нами!\n\n{Footer}", true),
            (107, "Щось цікаве відбудеться десь у місті на вихідних, стежте за новинами", false),
            (108, $"Нагадуємо: «Сусіди Стерплять» уже скоро в ATLAS!\n\n{Footer}", true),
        };
        var llm = new FakeLlmClient(request => Respond(request.User));
        var http = new FakeHttpHandler(uri => uri.AbsoluteUri.StartsWith("https://t.me/s/afficherkyiv") ? Page(posts) : null);
        await using var factory = await CreateFactoryAsync(llm, http);

        var first = await RunAsync(factory, SeedData.TelegramSourceId);

        Assert.Equal(SourceRunStatus.Succeeded, first.Status);
        Assert.Null(first.ErrorText);
        Assert.Equal(8, first.ItemsFetched);
        Assert.Equal(2, first.ItemsSkipped);
        Assert.Equal(3, first.ItemsIgnored);
        Assert.Equal(1, first.ItemsCreated);
        Assert.Equal(1, first.ItemsQueued);
        Assert.Equal(6, llm.Calls);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var raw = await db.RawPosts.ToDictionaryAsync(p => p.ExternalId);
            Assert.Equal((RawPostStatus.Processed, null), (raw["101"].ProcessingStatus, raw["101"].SkipReason));
            Assert.Equal((RawPostStatus.Ignored, "ad"), (raw["103"].ProcessingStatus, raw["103"].SkipReason));
            Assert.Equal((RawPostStatus.Skipped, PostPrefilter.TooShort), (raw["104"].ProcessingStatus, raw["104"].SkipReason));
            Assert.Equal((RawPostStatus.Skipped, PostPrefilter.AdMarker), (raw["105"].ProcessingStatus, raw["105"].SkipReason));
            Assert.Equal((RawPostStatus.Ignored, "past_recap"), (raw["106"].ProcessingStatus, raw["106"].SkipReason));
            Assert.Equal((RawPostStatus.Ignored, "low_confidence"), (raw["107"].ProcessingStatus, raw["107"].SkipReason));
            Assert.Equal(RawPostStatus.Processed, raw["108"].ProcessingStatus); // дублікат 101 — без нової події

            var e = await db.Events.Include(x => x.Venue).SingleAsync();
            Assert.Equal("Сусіди Стерплять", e.Title);
            Assert.Equal("Atlas", e.Venue!.Name);
            Assert.Equal(Interest.Nightlife, e.Interest); // з категорії майданчика, а не від LLM
            Assert.Equal(EventStatus.Published, e.Status);
            Assert.Equal("https://t.me/afficherkyiv/101", e.SourceUrl);
            Assert.Equal(KyivTime.ToUtc(EventDay.AddHours(18).AddMinutes(30)), e.StartsAt);

            var item = await db.ModerationItems.SingleAsync();
            Assert.Equal(ModerationReason.NoVenueMatch, item.Reason);
            Assert.Equal(raw["102"].Id, item.RawPostId);
            Assert.Contains("Будинок архітектора", item.Extracted);
        }

        // Футер каналу не потрапляє в Haiku.
        Assert.DoesNotContain("Аффішер Києва підкаже", llm.LastRequest!.User);

        var second = await RunAsync(factory, SeedData.TelegramSourceId);
        Assert.Equal((0, 0, 0, 0), (second.ItemsCreated, second.ItemsQueued, second.ItemsSkipped, second.ItemsIgnored));
        Assert.Equal(6, llm.Calls);
    }

    [Fact]
    public async Task Telegram_LlmFailure_LeavesPostPendingForRetry()
    {
        var posts = new[] { (201, "🔥 «Сусіди Стерплять»: додатковий концерт у ATLAS цієї суботи о 18:30!", true) };
        var http = new FakeHttpHandler(uri => uri.AbsoluteUri.StartsWith("https://t.me/s/") ? Page(posts) : null);
        await using var factory = await CreateFactoryAsync(FakeLlmClient.Failing(), http);

        var run = await RunAsync(factory, SeedData.TelegramSourceId);

        Assert.Equal(SourceRunStatus.Succeeded, run.Status);
        Assert.Contains("повторено", run.ErrorText);
        await using var scope = factory.Services.CreateAsyncScope();
        var raw = await scope.ServiceProvider.GetRequiredService<AppDbContext>().RawPosts.SingleAsync();
        Assert.Equal((RawPostStatus.Pending, 1), (raw.ProcessingStatus, raw.Attempts));
        Assert.NotNull(raw.LastError);
    }

    [Fact]
    public async Task TicketSite_PublishesJsonLdEventsAtKnownVenues_AndQueuesTheRest()
    {
        var start = new DateTimeOffset(EventDay.AddHours(17), TimeSpan.Zero).ToOffset(TimeSpan.FromHours(2));
        var html = $"""
            <script type="application/ld+json">{LdEvent("YUKO. ВСЕ!", "yuko", start, "Atlas")}</script>
            <script type="application/ld+json">{LdEvent("Вечори на хуторі", "hutir", start.AddDays(1), "МЦКМ")}</script>
            <script type="application/ld+json">{LdEvent("Онлайн-лекція", "online", start, "Zoom", online: true)}</script>
            """;
        var http = new FakeHttpHandler(uri => uri.AbsoluteUri.StartsWith("https://concert.ua/") ? html : null);
        var llm = FakeLlmClient.Returning(new { items = new[] { new { id = 1, interestCode = "culture", atmosphereTags = new[] { "loud" } } } });
        await using var factory = await CreateFactoryAsync(llm, http);

        var run = await RunAsync(factory, SeedData.ConcertUaSourceId);

        Assert.Equal(SourceRunStatus.Succeeded, run.Status);
        Assert.Equal((3, 1, 1, 1), (run.ItemsFetched, run.ItemsCreated, run.ItemsQueued, run.ItemsSkipped));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var e = await db.Events.SingleAsync();
        Assert.Equal(("YUKO. ВСЕ!", 650, "https://concert.ua/uk/event/yuko"), (e.Title, e.PriceMin, e.SourceUrl));
        Assert.Equal(["loud"], e.AtmosphereTags);
        Assert.Equal(start.UtcDateTime, e.StartsAt);
        Assert.Equal(ModerationReason.NoVenueMatch, (await db.ModerationItems.SingleAsync()).Reason);
    }

    private static string LdEvent(string title, string slug, DateTimeOffset start, string venue, bool online = false) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["@context"] = "http://schema.org",
            ["@type"] = "MusicEvent",
            ["name"] = title,
            ["url"] = $"https://concert.ua/uk/event/{slug}",
            ["startDate"] = start.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
            ["eventAttendanceMode"] = online ? "https://schema.org/OnlineEventAttendanceMode" : "https://schema.org/OfflineEventAttendanceMode",
            ["location"] = new { name = venue, address = new { addressLocality = "Київ" } },
            ["offers"] = new { price = 650, priceCurrency = "UAH" },
        });

    // Фейковий Haiku: відповідь за ключовими словами поста.
    private static JsonElement Respond(string user)
    {
        var local = EventDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        object Event(string title, string start, string? venue, double confidence) => new
        {
            title, startsAt = start, endsAt = (string?)null, venueName = venue, address = (string?)null, priceMinUah = 650,
            interestCode = "culture", atmosphereTags = new[] { "loud" }, confidence, ticketUrl = (string?)null, description = (string?)null,
        };

        object answer = user switch
        {
            _ when user.Contains("Сусіди Стерплять") =>
                new { isRelevant = true, skipReason = (string?)null, events = new[] { Event("Сусіди Стерплять", $"{local}T18:30", "ATLAS", 0.95) } },
            _ when user.Contains("Будинок архітектора") =>
                new { isRelevant = true, skipReason = (string?)null, events = new[] { Event("Різдвяна музика при свічках", $"{local}T18:30", "Будинок архітектора", 0.9) } },
            _ when user.Contains("суші") => new { isRelevant = false, skipReason = "ad", events = Array.Empty<object>() },
            _ when user.Contains("Фотозвіт") =>
                new { isRelevant = true, skipReason = (string?)null, events = new[] { Event("Вечірка", "2025-01-01T20:00", "Atlas", 0.9) } },
            _ => new { isRelevant = true, skipReason = (string?)null, events = new[] { Event("Щось", $"{local}T12:00", null, 0.3) } },
        };
        return JsonSerializer.SerializeToElement(answer);
    }

    private static string Page(IEnumerable<(int Id, string Text, bool Photo)> posts)
    {
        var sb = new StringBuilder();
        foreach (var (id, text, photo) in posts)
        {
            var postedAt = DateTime.UtcNow.AddHours(-2).AddMinutes(id % 100)
                .ToString("yyyy-MM-ddTHH:mm:ss+00:00", CultureInfo.InvariantCulture);
            sb.Append("<div class=\"tgme_widget_message_wrap js-widget_message_wrap\"><div class=\"tgme_widget_message\" data-post=\"afficherkyiv/")
                .Append(id).Append("\">");
            if (photo)
            {
                sb.Append("<a class=\"tgme_widget_message_photo_wrap\" style=\"background-image:url('https://cdn4.telesco.pe/file/")
                    .Append(id).Append(".jpg')\"></a>");
            }

            sb.Append("<div class=\"tgme_widget_message_text js-message_text\" dir=\"auto\">")
                .Append(WebUtility.HtmlEncode(text).Replace("\n", "<br/>")).Append("</div>")
                .Append("<time datetime=\"").Append(postedAt).Append("\"></time></div></div>");
        }

        return sb.ToString();
    }

    private async Task<ApiFactory> CreateFactoryAsync(ILlmClient llm, FakeHttpHandler http)
    {
        var factory = new ApiFactory(postgres.ConnectionString, configureServices: services =>
        {
            services.AddSingleton(llm);
            services.AddHttpClient(TelegramChannelClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => http);
        });
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("podilskyi", 30.45, 50.44, 30.56, 50.48);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Locations.Add(new Location
        {
            Name = "Atlas",
            CategoryCode = "nightclub",
            DistrictCode = "podilskyi",
            Point = KyivGeo.CreatePoint(50.4521, 30.5010),
            VisitMinutes = 180,
            Source = LocationSource.Manual,
            IsVenue = true,
        });
        await db.SaveChangesAsync();
        await db.Sources.Where(s => s.Id == SeedData.TelegramSourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Config, """{"channel":"afficherkyiv","maxPages":1,"lookbackDays":10}"""));
        await db.Sources.Where(s => s.Id == SeedData.ConcertUaSourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Config, """{"catalogUrl":"https://concert.ua/uk/catalog/kyiv/all-categories","maxPages":2}"""));
        return factory;
    }

    private static async Task<SourceRun> RunAsync(ApiFactory factory, Guid sourceId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var run = new SourceRun { SourceId = sourceId, Status = SourceRunStatus.Queued, TriggeredBy = RunTrigger.Admin };
        db.SourceRuns.Add(run);
        await db.SaveChangesAsync();
        return await scope.ServiceProvider.GetRequiredService<EventCollector>().RunAsync(run.Id, CancellationToken.None);
    }
}
