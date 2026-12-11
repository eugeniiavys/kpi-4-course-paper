using CityScript.Api.Features.Ingestion.ImportOsm;

namespace CityScript.Tests.Features.Ingestion;

/// <summary>Тести мапінгу тегів OSM → категорія й поля локації (spec §3, §4.4).</summary>
public sealed class OsmMapperTests
{
    [Theory]
    [InlineData("amenity", "cafe", "cafe")]
    [InlineData("amenity", "bar", "bar")]
    [InlineData("amenity", "karaoke_box", "karaoke")]
    [InlineData("amenity", "cinema", "cinema")]
    [InlineData("leisure", "escape_game", "escape_game")]
    [InlineData("leisure", "park", "park")]
    [InlineData("tourism", "museum", "museum")]
    [InlineData("tourism", "viewpoint", "viewpoint")]
    [InlineData("historic", "monument", "monument")]
    [InlineData("historic", "castle", "architecture")]
    [InlineData("historic", "church", "landmark")]
    [InlineData("natural", "beach", "nature")]
    public void MapsCategory(string key, string value, string expected)
    {
        Assert.Equal(expected, OsmMapper.MapCategory(new Dictionary<string, string> { [key] = value }));
    }

    [Theory]
    [InlineData("contact:instagram", "@kyiv.bar", "https://instagram.com/kyiv.bar")]
    [InlineData("contact:instagram", "https://www.instagram.com/kyiv.bar/", "https://instagram.com/kyiv.bar")]
    [InlineData("instagram", "kyiv.bar", "https://instagram.com/kyiv.bar")]
    public void Map_TakesInstagram_WhenNoWebsite(string key, string value, string expected)
    {
        var tags = new Dictionary<string, string> { ["amenity"] = "bar", ["name"] = "Бар", [key] = value };
        Assert.Equal(expected, OsmMapper.Map(tags)!.Website);

        tags["website"] = "https://bar.example.com";
        Assert.Equal("https://bar.example.com", OsmMapper.Map(tags)!.Website);
    }

    [Fact]
    public void AttractionWithHeritage_IsLandmark_OtherwiseAttraction()
    {
        Assert.Equal("landmark", OsmMapper.MapCategory(new Dictionary<string, string> { ["tourism"] = "attraction", ["heritage"] = "2" }));
        Assert.Equal("attraction", OsmMapper.MapCategory(new Dictionary<string, string> { ["tourism"] = "attraction" }));
    }

    [Fact]
    public void Map_PrefersUkrainianName_BuildsAddressAndHint()
    {
        var place = OsmMapper.Map(new Dictionary<string, string>
        {
            ["amenity"] = "cafe",
            ["name"] = "Coffee Place",
            ["name:uk"] = "Кавове місце",
            ["addr:street"] = "вулиця Хрещатик",
            ["addr:housenumber"] = "15",
            ["opening_hours"] = "Mo-Su 08:00-22:00",
            ["cuisine"] = "coffee_shop",
        })!;

        Assert.Equal("cafe", place.CategoryCode);
        Assert.Equal("Кавове місце", place.Name);
        Assert.Equal("вулиця Хрещатик, 15", place.Address);
        Assert.Equal("Mo-Su 08:00-22:00", place.OpeningHours);
        Assert.Contains("cuisine=coffee_shop", place.Hint);
    }

    [Fact]
    public void Map_WithoutNameOrCategory_ReturnsNull()
    {
        Assert.Null(OsmMapper.Map(new Dictionary<string, string> { ["amenity"] = "cafe" }));
        Assert.Null(OsmMapper.Map(new Dictionary<string, string> { ["name"] = "Щось", ["shop"] = "bakery" }));
    }

    [Theory]
    [InlineData("File:Golden Gate Kyiv.jpg", null, "Golden Gate Kyiv.jpg")]
    [InlineData("Category:Golden Gate", null, null)]
    [InlineData(null, "https://commons.wikimedia.org/wiki/File:Golden_Gate_Kyiv.jpg", "Golden Gate Kyiv.jpg")]
    [InlineData(null, "https://upload.wikimedia.org/wikipedia/commons/a/ab/Golden_Gate_Kyiv.jpg", "Golden Gate Kyiv.jpg")]
    [InlineData(null, "https://example.com/photo.jpg", null)]
    public void ParsesCommonsImage(string? wikimediaCommons, string? image, string? expected)
    {
        Assert.Equal(expected, OsmMapper.ParseCommonsImage(wikimediaCommons, image));
    }
}
