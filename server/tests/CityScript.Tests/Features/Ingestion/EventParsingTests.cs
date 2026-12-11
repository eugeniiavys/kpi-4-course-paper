using System.Text.Json;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;

namespace CityScript.Tests.Features.Ingestion;

/// <summary>
/// Юніт-тести збору подій без мережі й БД: префільтр, розбір сторінки t.me/s, JSON-LD Concert.ua,
/// відповідь Haiku, правила модерації й нормалізація назв майданчиків.
/// </summary>
public sealed class EventParsingTests
{
    private const string Footer = "🍁 Аффішер Києва підкаже, куди сьогодні піти. Підписуйся!";

    [Fact]
    public void Prefilter_StripsChannelFooter_AndDoesNotTreatSubscribeAsAd()
    {
        var text = $"🔥 Концерт «Сусіди Стерплять» у ATLAS 12 грудня о 18:30. Підписуйся на гурт!\n\n{Footer}";

        var result = PostPrefilter.Apply(text, hasImage: true, EventCollector.DefaultFooterMarker);

        Assert.Null(result.SkipReason);
        Assert.DoesNotContain("Аффішер Києва підкаже", result.Text);
        Assert.EndsWith("Підписуйся на гурт!", result.Text);
    }

    [Fact]
    public void Prefilter_StripsFooterWhereChannelNameIsALink()
    {
        var text = "Сніжний Київ ❄️\n\n📷 seencleyr_photo\n\n🍁 Аффішер Києва [https://t.me/+54ZXpvSjcgs4MTM6] підкаже, куди сьогодні піти. Підписуйся!";

        Assert.Equal("Сніжний Київ ❄️\n\n📷 seencleyr_photo", PostPrefilter.StripFooter(text, EventCollector.DefaultFooterMarker));
    }

    [Theory]
    [InlineData("Сніжний Київ ❄️", false, PostPrefilter.TooShort)]
    [InlineData("Сніжний Київ ❄️", true, null)] // коротко, але з фото — вирішує Haiku
    [InlineData(Footer, true, PostPrefilter.Empty)] // лише футер
    [InlineData("Знижка 20% на доставку суші цього тижня! Замовляйте на сайті #реклама", true, PostPrefilter.AdMarker)]
    [InlineData("Новий сезон курсів англійської — пишіть у директ, подарунок кожному! #промо", true, PostPrefilter.AdMarker)]
    [InlineData("Великий концерт у Палаці «Україна» 20 грудня, квитки від 500 грн", false, null)]
    public void Prefilter_SkipsOnlyShortPostsAndExplicitAdMarkers(string text, bool hasImage, string? expected)
    {
        Assert.Equal(expected, PostPrefilter.Apply(text, hasImage, EventCollector.DefaultFooterMarker).SkipReason);
    }

    [Fact]
    public void Telegram_ParsePage_ReadsIdDateTextLinksAndPhotos()
    {
        const string html = """
            <div class="tgme_widget_message_wrap js-widget_message_wrap"><div class="tgme_widget_message text_not_supported_wrap js-widget_message" data-post="afficherkyiv/18350">
            <a class="tgme_widget_message_photo_wrap blured js-message_photo" style="width:800px;background-image:url('https://cdn4.telesco.pe/file/a.jpg')" href="https://t.me/afficherkyiv/18350"></a>
            <div class="tgme_widget_message_text js-message_text" dir="auto"><b>Сусіди Стерплять</b><br/>📅 12 грудня<br/>🎟 <a href="https://concert.ua/uk/event/x" target="_blank">Квитки тут</a><br/><br/>🍁 Аффішер Києва &amp; Ко</div>
            <time datetime="2026-12-09T13:10:03+00:00" class="time">13:10</time></div></div>
            <div class="tgme_widget_message_wrap js-widget_message_wrap"><div class="tgme_widget_message" data-post="otherchannel/5"><div class="tgme_widget_message_text js-message_text">чужий</div></div></div>
            """;

        var post = Assert.Single(TelegramChannelClient.ParsePage(html, "afficherkyiv"));

        Assert.Equal("18350", post.ExternalId);
        Assert.Equal(new DateTime(2026, 12, 9, 13, 10, 3, DateTimeKind.Utc), post.PostedAt);
        Assert.Equal("Сусіди Стерплять\n📅 12 грудня\n🎟 Квитки тут [https://concert.ua/uk/event/x]\n\n🍁 Аффішер Києва & Ко", post.Text);
        Assert.Equal(["https://cdn4.telesco.pe/file/a.jpg"], post.MediaUrls);
        Assert.Equal("https://t.me/afficherkyiv/18350", post.Url);
    }

    [Fact]
    public void ConcertUa_ParseJsonLd_ReadsOnlyEvents()
    {
        const string html = """
            <script type="application/ld+json">{"@context":"http://schema.org","@type":"Organization","name":"Concert.ua"}</script>
            <script type="application/ld+json">{"@context":"http://schema.org","@type":"MusicEvent","name":"YUKO. ВСЕ!",
              "image":"https://storage.concert.ua/y.jpg","url":"https://concert.ua/uk/event/yuko",
              "startDate":"2026-12-11T19:00:00+02:00","endDate":"2026-12-11T21:00:00+02:00",
              "eventAttendanceMode":"https://schema.org/OfflineEventAttendanceMode","eventStatus":"EventScheduled",
              "location":{"@type":"Place","name":"Atlas","address":{"@type":"PostalAddress","streetAddress":"","addressLocality":"Київ"}},
              "offers":{"@type":"Offer","price":650,"priceCurrency":"UAH"}}</script>
            <script type="application/ld+json">{ broken json </script>
            """;

        var e = Assert.Single(ConcertUaClient.ParseJsonLd(html));

        Assert.Equal("YUKO. ВСЕ!", e.Title);
        Assert.Equal(new DateTime(2026, 12, 11, 17, 0, 0, DateTimeKind.Utc), e.StartsAt.UtcDateTime);
        Assert.Equal(new DateTime(2026, 12, 11, 19, 0, 0, DateTimeKind.Utc), e.EndsAt!.Value.UtcDateTime);
        Assert.Equal("Atlas", e.VenueName);
        Assert.Null(e.Address);
        Assert.Equal(650, e.PriceMin);
        Assert.False(e.IsOnline);
        Assert.Equal("https://concert.ua/uk/event/yuko|2026-12-11T17:00", ConcertUaClient.Key(e));
    }

    [Fact]
    public void ConcertUa_SkipsOnlinePastFarAndOtherCityEvents()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        TicketEvent At(DateTimeOffset start, bool online = false, string? city = "Київ") =>
            new("https://concert.ua/uk/event/x", "X", start, null, "Atlas", null, city, 100, null, online, null);

        Assert.Null(EventCollector.TicketSkipReason(At(now.AddDays(2)), now));
        Assert.Equal("online_only", EventCollector.TicketSkipReason(At(now.AddDays(2), online: true), now));
        Assert.Equal("other_city", EventCollector.TicketSkipReason(At(now.AddDays(2), city: "Львів"), now));
        Assert.Equal("past", EventCollector.TicketSkipReason(At(now.AddDays(-1)), now));
        Assert.Equal("far_future", EventCollector.TicketSkipReason(At(now.AddDays(260)), now));
    }

    [Fact]
    public void ParsePostAnalysis_ConvertsKyivTimeToUtc_AndDropsEventsWithoutDate()
    {
        var json = JsonSerializer.SerializeToElement(new
        {
            isRelevant = true,
            skipReason = (string?)null,
            events = new object[]
            {
                new
                {
                    title = "Сусіди Стерплять", startsAt = "2026-12-12T18:30", endsAt = (string?)null, venueName = "ATLAS",
                    address = "вул. Січових Стрільців, 37–41", priceMinUah = 650, interestCode = "culture",
                    atmosphereTags = new[] { "loud", "unknown_tag" }, confidence = 0.92, ticketUrl = "https://concert.ua/x",
                    description = (string?)null,
                },
                new
                {
                    title = "Без дати", startsAt = (string?)null, endsAt = (string?)null, venueName = (string?)null,
                    address = (string?)null, priceMinUah = (int?)null, interestCode = "culture", atmosphereTags = Array.Empty<string>(),
                    confidence = 0.5, ticketUrl = "не url", description = (string?)null,
                },
            },
        });

        var result = EventExtractor.ParsePostAnalysis(json, ["loud", "romantic"]);

        Assert.True(result.IsRelevant);
        Assert.Equal(2, result.RawEventCount);
        var e = Assert.Single(result.Events);
        Assert.Equal(new DateTime(2026, 12, 12, 16, 30, 0, DateTimeKind.Utc), e.StartsAtUtc); // Київ взимку — UTC+2
        Assert.Equal(["loud"], e.AtmosphereTags);
        Assert.Equal(650, e.PriceMinUah);
        Assert.Equal(0.92, e.Confidence);
        Assert.Equal("https://concert.ua/x", e.TicketUrl);
    }

    [Fact]
    public void ParsePostAnalysis_KeepsOnlyKnownSkipReasons()
    {
        var json = JsonSerializer.SerializeToElement(new { isRelevant = false, skipReason = "ad", events = Array.Empty<object>() });
        var bad = JsonSerializer.SerializeToElement(new { isRelevant = false, skipReason = "whatever", events = Array.Empty<object>() });

        Assert.Equal("ad", EventExtractor.ParsePostAnalysis(json, []).SkipReason);
        Assert.Null(EventExtractor.ParsePostAnalysis(bad, []).SkipReason);
    }

    [Theory]
    [InlineData(0.9, true, false, null)]
    [InlineData(0.6, true, false, ModerationReason.LowConfidence)]
    [InlineData(0.9, false, false, ModerationReason.NoVenueMatch)]
    [InlineData(0.9, true, true, ModerationReason.PossibleDuplicate)]
    public void Decide_FollowsModerationRules(double confidence, bool venue, bool duplicate, ModerationReason? expected)
    {
        Assert.Equal(expected, EventIntake.Decide(confidence, venue, duplicate, threshold: 0.75));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("у центрі Києва", true)]
    [InlineData("Секретна локація", true)]
    [InlineData("Локацію повідомимо після реєстрації", true)]
    [InlineData("ATLAS", false)]
    [InlineData("Будинок архітектора", false)]
    [InlineData("Київський центр сучасного мистецтва", false)]
    public void VenueMatcher_DetectsVagueLocations(string? name, bool vague)
    {
        Assert.Equal(vague, VenueMatcher.IsVague(name));
    }

    [Theory]
    [InlineData("Клуб «Atlas»", "atlas")]
    [InlineData("Театр на Подолі", "на подолі")]
    [InlineData("K41 / Кирилівська, 41", "k41 кирилівська 41")]
    public void VenueMatcher_NormalizesNames(string name, string expected)
    {
        Assert.Equal(expected, VenueMatcher.Normalize(name));
    }
}
