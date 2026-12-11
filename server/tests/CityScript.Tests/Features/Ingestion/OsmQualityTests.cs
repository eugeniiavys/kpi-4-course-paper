using CityScript.Api.Domain;
using CityScript.Api.Features.Ingestion.ImportOsm;

namespace CityScript.Tests.Features.Ingestion;

/// <summary>Фільтр якості OSM (spec §4.4c): закриті, російські назви, «мертві» заклади.</summary>
public sealed class OsmQualityTests
{
    private static readonly DateTime Fresh = new(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Old = new(2019, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("disused:amenity", "cafe")]
    [InlineData("abandoned:amenity", "bar")]
    [InlineData("was:name", "Старе кафе")]
    [InlineData("access", "private")]
    public void LifecycleTagsAndPrivateAccess_AreRejected(string key, string value) =>
        Assert.Equal(OsmRejection.Inactive, OsmQuality.Check(Tags(("leisure", "park"), ("name", "Парк"), (key, value)), Fresh));

    [Fact]
    public void PublicAccess_IsFine() =>
        Assert.Null(OsmQuality.Check(Tags(("leisure", "park"), ("name", "Парк"), ("access", "yes")), Fresh));

    [Theory]
    [InlineData("Парк Наталка", null, "Парк Наталка")]
    [InlineData("Сквер Пушкина", "Сквер Пушкіна", "Сквер Пушкіна")] // name:uk має пріоритет
    [InlineData("Клуб Ленивых Курьеров", null, null)]
    [InlineData("Сквер на Подоле", null, "Сквер на Подоле")] // ні ы, ні э, ні ё, ні ъ
    [InlineData("Объект", null, null)]
    [InlineData("Fiji Lounge Bar", null, "Fiji Lounge Bar")]
    public void Name_PrefersUkrainian_AndRejectsRussianLetters(string name, string? nameUk, string? expected)
    {
        var tags = nameUk is null ? Tags(("name", name)) : Tags(("name", name), ("name:uk", nameUk));

        Assert.Equal(expected, OsmQuality.PickName(tags));
    }

    [Fact]
    public void RussianName_IsRejected_EvenForPark() =>
        Assert.Equal(OsmRejection.InvalidName, OsmQuality.Check(Tags(("leisure", "park"), ("name", "Сквер Пёстрый")), Fresh));

    [Theory]
    [InlineData("leisure", "park")]
    [InlineData("historic", "memorial")]
    [InlineData("tourism", "museum")]
    public void ParksLandmarksMuseums_NeedOnlyAName(string key, string value) =>
        Assert.Null(OsmQuality.Check(Tags((key, value), ("name", "Назва")), timestamp: null));

    [Fact]
    public void Venue_WithWikidataOrWikipedia_IsAlive_EvenIfOld()
    {
        Assert.Null(OsmQuality.Check(Tags(("amenity", "cafe"), ("name", "Кава"), ("wikidata", "Q1")), Old));
        Assert.Null(OsmQuality.Check(Tags(("amenity", "cafe"), ("name", "Кава"), ("wikipedia", "uk:Кава")), Old));
    }

    [Fact]
    public void Venue_NeedsFreshEditAndTwoContactGroups()
    {
        var complete = Tags(("amenity", "bar"), ("name", "Бар"), ("contact:instagram", "bar"), ("opening_hours", "Mo-Su 12:00-23:00"));
        var oneGroup = Tags(("amenity", "bar"), ("name", "Бар"), ("website", "https://bar.ua"), ("contact:website", "https://bar.ua"));

        Assert.Null(OsmQuality.Check(complete, Fresh));
        Assert.Equal(OsmRejection.NotAlive, OsmQuality.Check(complete, Old));
        Assert.Equal(OsmRejection.NotAlive, OsmQuality.Check(complete, timestamp: null));
        Assert.Equal(OsmRejection.NotAlive, OsmQuality.Check(oneGroup, Fresh));
        Assert.Null(OsmQuality.Check(complete, OsmQuality.FreshSince));
    }

    [Fact]
    public void Completeness_CountsGroupsNotKeys()
    {
        var tags = Tags(("website", "a"), ("contact:website", "b"), ("phone", "1"), ("contact:phone", "2"), ("addr:street", "вул. Тест"));

        Assert.Equal(3, OsmQuality.Completeness(tags));
        Assert.Equal(0, OsmQuality.Completeness(Tags(("name", "X"), ("opening_hours", " "))));
    }

    [Fact]
    public void OnlyWikidata_PublishesImmediately()
    {
        Assert.Equal(LocationStatus.Published, OsmQuality.InitialStatus(Tags(("wikidata", "Q42"))));
        Assert.Equal(LocationStatus.Pending, OsmQuality.InitialStatus(Tags(("wikipedia", "uk:X"))));
        Assert.Equal(LocationStatus.Pending, OsmQuality.InitialStatus(Tags(("leisure", "park"))));
    }

    private static Dictionary<string, string> Tags(params (string Key, string Value)[] tags) =>
        tags.ToDictionary(t => t.Key, t => t.Value);
}
