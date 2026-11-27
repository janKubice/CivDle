using CivDle.Core.Content;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Barva světla dne podle dat Domoviny: hluboká noc je měsíční modř (dost
/// tmavá, aby svítila okna, ale ne černá), zlatá hodina zůstane zlatá — tma
/// nastupuje až po ní.
/// </summary>
public sealed class DayNightLightTests
{
    private static readonly GameContent Content =
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    [Fact]
    public void DeepNightIsMoonlitBlueAndNeverBlack()
    {
        var night = Light(0.0);
        var noon = Light(0.5);

        Assert.True(night.B > night.R + 40, $"noc má být modrá, je {night}");
        Assert.True(Brightness(night) < Brightness(noon) * 0.6f, $"noc {night} proti poledni {noon}");
        Assert.True(Brightness(night) > 60f, $"noc nesmí spadnout do černé, je {night}");
    }

    [Fact]
    public void TheGoldenHourStaysWarmAndBright()
    {
        var golden = Light(0.79);
        var noon = Light(0.5);
        var night = Light(0.0);

        Assert.True(golden.R > golden.B, $"zlatá hodina má být teplá, je {golden}");
        Assert.True(Brightness(golden) > Brightness(noon) * 0.6f, $"zlatá hodina {golden} je skoro noc (poledne {noon})");
        Assert.True(Brightness(golden) > Brightness(night) * 1.5f, $"zlatá hodina {golden} proti noci {night}");
    }

    private static Logic.Primitives.Rgba Light(double time) =>
        DayNightCycle.LightColor(time, Content.Gameplay.DayNight, null, Content.Atmosphere);

    private static float Brightness(Logic.Primitives.Rgba color) => (color.R + color.G + color.B) / 3f;
}
