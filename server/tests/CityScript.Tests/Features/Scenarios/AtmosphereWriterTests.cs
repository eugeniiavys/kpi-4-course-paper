using CityScript.Api.Domain;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace CityScript.Tests.Features.Scenarios;

/// <summary>Опис атмосфери (G-08): Haiku з таймаутом і шаблонний фолбек.</summary>
public sealed class AtmosphereWriterTests
{
    private static readonly ScenarioParams Params =
        new(Company.Couple, [Interest.Culture], Atmosphere.Romantic, 1500, 4, WantEvent.Any, 50.45, 30.52, null, DateTime.UtcNow);

    private static readonly VariantSummary[] Variants =
    [
        new([("Музей Ханенків", "Музей", ["art"]), ("Пейзажна алея", "Оглядовий майданчик", ["romantic"])], 1840),
        new([("Золоті ворота", "Пам'ятка", []), ("Кав'ярня", "Кав'ярня", ["cozy"]), ("Театр", "Театр", [])], 2500),
    ];

    [Fact]
    public async Task UsesLlmTexts_InOneCall()
    {
        var llm = FakeLlmClient.Returning(new
        {
            variants = new[]
            {
                new { title = "Мистецтво вдвох", atmosphere = "Тиха прогулянка галереями." },
                new { title = "Старе місто", atmosphere = "Історія й затишок." },
            },
        });

        var texts = await Writer(llm).DescribeAsync(Params, Variants, CancellationToken.None);

        Assert.Equal(1, llm.Calls);
        Assert.Equal(["Мистецтво вдвох", "Старе місто"], texts.Select(t => t.Title));
        Assert.Contains("Музей Ханенків", llm.LastRequest!.User);
    }

    [Fact]
    public async Task FallsBackToTemplate_WhenLlmFails()
    {
        var texts = await Writer(FakeLlmClient.Failing()).DescribeAsync(Params, Variants, CancellationToken.None);

        Assert.Equal("Від «Музей Ханенків» до «Пейзажна алея»", texts[0].Title);
        Assert.Equal("Культура + романтика: 2 місця, 1,8 км пішки.", texts[0].Atmosphere);
        Assert.Equal("Культура + романтика: 3 місця, 2,5 км пішки.", texts[1].Atmosphere);
    }

    [Fact]
    public void Template_ListsAllChosenInterests()
    {
        var text = AtmosphereWriter.Template(Params with { Interests = [Interest.Culture, Interest.Nature] }, Variants[0]);

        Assert.StartsWith("Культура, природа + романтика:", text.Atmosphere);
    }

    [Fact]
    public async Task FallsBackToTemplate_OnTimeout()
    {
        var started = DateTime.UtcNow;

        var texts = await Writer(FakeLlmClient.Hanging(), TimeSpan.FromMilliseconds(200))
            .DescribeAsync(Params, Variants, CancellationToken.None);

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.StartsWith("Від «Музей Ханенків»", texts[0].Title);
    }

    [Fact]
    public async Task KeepsTemplate_ForMissingOrTooLongItems()
    {
        var llm = FakeLlmClient.Returning(new { variants = new[] { new { title = new string('x', 120), atmosphere = "ok" } } });

        var texts = await Writer(llm).DescribeAsync(Params, Variants, CancellationToken.None);

        Assert.All(texts, t => Assert.StartsWith("Від «", t.Title));
    }

    private static AtmosphereWriter Writer(FakeLlmClient llm, TimeSpan? timeout = null) =>
        new(llm, NullLogger<AtmosphereWriter>.Instance, timeout);
}
