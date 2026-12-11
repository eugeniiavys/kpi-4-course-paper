using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CityScript.Tests.Features.Ingestion;

/// <summary>Нормалізація назв майданчиків з афіш і їх зіставлення з довідником (pg_trgm, аліаси).</summary>
public sealed class VenueNameNormalizerTests
{
    [Theory]
    [InlineData("Національна філармонія України (Велика зала)", "Національна філармонія України")]
    [InlineData("Театр на Подолі (Камерна сцена)", "Театр на Подолі")]
    [InlineData("Будинок кіно (Малий зал)", "Будинок кіно")]
    [InlineData("МЦКМ. КАМЕРНА СЦЕНА", "МЦКМ")]
    [InlineData("Філармонія, Колонна зала", "Філармонія")]
    [InlineData("Палац «Україна», м. Київ", "Палац Україна")]
    [InlineData("Будинок архітектора, Київ", "Будинок архітектора")]
    [InlineData("Docker Pub м. Київ", "Docker Pub")]
    [InlineData("Театр \"Особистості\" (Київ)", "Театр Особистості")]
    [InlineData("Music Pub “Pepper's Club”", "Music Pub Peppers Club")]
    [InlineData("  Stereo   Plaza  ", "Stereo Plaza")]
    [InlineData("Арена Київ", "Арена Київ")]
    [InlineData("Docker-G Pub", "Docker-G Pub")]
    public void Clean_RemovesHallsCityTailsQuotesAndSpaces(string name, string expected)
    {
        Assert.Equal(expected, VenueNameNormalizer.Clean(name));
    }

    [Fact]
    public void Variants_SplitRemainingParentheses_OnlyForQueries()
    {
        Assert.Equal(["МЦКМ (Жовтневий палац)", "МЦКМ", "Жовтневий палац"], VenueNameNormalizer.Variants("«МЦКМ (Жовтневий палац)»"));
        Assert.Equal(["Кінотеатр Оскар (ТРЦ Gulliver)", "Кінотеатр Оскар"],
            VenueNameNormalizer.Variants("Кінотеатр «Оскар» (ТРЦ Gulliver)", includeInner: false));
    }

    [Fact]
    public void Keys_OfHallVariantAndCatalogueName_Intersect()
    {
        var query = VenueMatcher.Keys("МЦКМ (Велика зала), м. Київ");
        var catalogue = VenueMatcher.Keys("МЦКМ", includeInner: false);

        Assert.Contains("мцкм", query);
        Assert.Contains("мцкм", catalogue);
    }
}

/// <summary>Зіставлення з довідником на справжньому PostgreSQL: точний збіг через аліас і триграмна схожість.</summary>
[Collection(PostgresCollection.Name)]
public sealed class VenueMatcherTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData("МЦКМ. КАМЕРНА СЦЕНА", "Міжнародний центр культури і мистецтв")]
    [InlineData("Жовтневий палац (МЦКМ)", "Міжнародний центр культури і мистецтв")]
    [InlineData("МЦКМ (Жовтневий палац)", "Міжнародний центр культури і мистецтв")]
    [InlineData("«Палац культури КПІ» (Велика зала), м. Київ", "Центр культури і мистецтв КПІ")]
    [InlineData("ЦКМ КПІ (Велика зала)", "Центр культури і мистецтв КПІ")]
    [InlineData("Докер Паб, Київ", "Docker Pub")]
    [InlineData("Docker-G pub", "Docker-G Pub")]
    [InlineData("Київський національний академічний театр оперети (Велика сцена)", "Театр оперети")]
    public async Task FindAsync_MatchesNormalizedNamesAndAliases(string venueName, string expected)
    {
        await using var factory = await CreateFactoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();

        var match = await scope.ServiceProvider.GetRequiredService<VenueMatcher>().FindAsync(venueName, CancellationToken.None);

        Assert.NotNull(match);
        Assert.True(match.IsMatch, $"схожість {match.Similarity:F2} нижче порогу");
        Assert.Equal(expected, match.Name);
    }

    [Fact]
    public async Task FindAsync_DoesNotMatchUnknownVenue()
    {
        await using var factory = await CreateFactoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();

        var match = await scope.ServiceProvider.GetRequiredService<VenueMatcher>().FindAsync("Продюсерський центр Ізмайлової Марини", CancellationToken.None);

        Assert.False(match is { IsMatch: true });
    }

    private async Task<ApiFactory> CreateFactoryAsync()
    {
        var factory = new ApiFactory(postgres.ConnectionString);
        await factory.ResetDataAsync();
        await factory.AddDistrictAsync("pecherskyi", 30.40, 50.40, 30.60, 50.50);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Locations.AddRange(
            Venue("Міжнародний центр культури і мистецтв", "arts_centre", 50.4499, 30.5278, "МЦКМ", "Жовтневий палац"),
            Venue("Центр культури і мистецтв КПІ", "arts_centre", 50.4489, 30.4584, "ЦКМ КПІ", "Палац культури КПІ"),
            Venue("Docker Pub", "pub", 50.4950, 30.4818, "Докер Паб"),
            Venue("Docker-G Pub", "pub", 50.4615, 30.5256, "Докер-Джі Паб"),
            Venue("Театр оперети", "theatre", 50.4336, 30.5167, "Київський національний академічний театр оперети"));
        await db.SaveChangesAsync();
        return factory;
    }

    private static Location Venue(string name, string category, double lat, double lng, params string[] aliases) => new()
    {
        Name = name,
        CategoryCode = category,
        DistrictCode = "pecherskyi",
        Point = KyivGeo.CreatePoint(lat, lng),
        VisitMinutes = 90,
        Source = LocationSource.Manual,
        IsVenue = true,
        Status = LocationStatus.Published,
        Aliases = aliases.Select(a => new VenueAlias { Alias = a }).ToList(),
    };
}
