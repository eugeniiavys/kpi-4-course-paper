using CityScript.Api.Common.Places;
using CityScript.Api.Domain;
using CityScript.Api.Common.Geo;

namespace CityScript.Tests.Common;

/// <summary>Тести нормалізації сайту й Instagram з <c>source_url</c> і списку фото локації.</summary>
public sealed class LocationLinksTests
{
    [Theory]
    [InlineData("https://www.instagram.com/sens.kyiv/", "https://instagram.com/sens.kyiv")]
    [InlineData("instagram.com/ramenbar69", "https://instagram.com/ramenbar69")]
    [InlineData("http://m.instagram.com/closerkiev?igsh=abc", "https://instagram.com/closerkiev")]
    [InlineData("@milkbar", "https://instagram.com/milkbar")]
    [InlineData("  @atlas.coffee.kyiv ", "https://instagram.com/atlas.coffee.kyiv")]
    public void Instagram_IsNormalizedToProfileUrl(string raw, string expected)
    {
        Assert.Equal((null, expected), LocationLinks.From(raw));
    }

    [Theory]
    [InlineData("https://www.instagram.com/p/C1abc/")]
    [InlineData("https://instagram.com/")]
    public void InstagramPostOrRoot_IsNotAProfile(string raw)
    {
        Assert.Null(LocationLinks.NormalizeInstagram(raw));
    }

    [Theory]
    [InlineData("http://www.zoloti-vorota.kiev.ua", "http://www.zoloti-vorota.kiev.ua/")]
    [InlineData("www.kmrm.com.ua", "https://www.kmrm.com.ua/")]
    [InlineData("https://pinchuk.art/uk; https://x.com/a", "https://pinchuk.art/uk")]
    public void Website_IsAbsoluteHttpUrl(string raw, string expected)
    {
        Assert.Equal((expected, null), LocationLinks.From(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("не посилання")]
    public void Garbage_GivesNoLinks(string? raw)
    {
        Assert.Equal((null, null), LocationLinks.From(raw));
    }

    [Fact]
    public void PhotoUrls_KeepOrder_SkipEmptyAndDuplicates()
    {
        var location = new Location
        {
            Name = "Володимирська гірка",
            CategoryCode = "viewpoint",
            DistrictCode = "shevchenkivskyi",
            Point = KyivGeo.CreatePoint(50.4557, 30.5262),
            PhotoPaths = ["locations/a/1.jpg", " ", "locations/a/2.jpg", "locations/a/1.jpg", "/locations/a/3.jpg"],
        };

        Assert.Equal(["/uploads/locations/a/1.jpg", "/uploads/locations/a/2.jpg", "/uploads/locations/a/3.jpg"], LocationLinks.PhotoUrls(location));
    }
}
