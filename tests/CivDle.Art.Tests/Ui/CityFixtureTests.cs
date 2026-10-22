using CivDle.Core.Content;
using CivDle.Logic.Capture;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Kulisa pro fotky do obchodu (F7, převod MonoGame <c>CityFixture</c>):
/// město vyroste samo, stejný seed dá vždy stejné město (snímky se dají
/// přefotit beze změny) a hodiny se dotikají na objednanou denní dobu.
/// </summary>
public sealed class CityFixtureTests
{
    private static readonly GameContent Content =
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    [Fact]
    public void ACityGrowsAndTheSameSeedGrowsTheSameCity()
    {
        var first = CityFixture.Grow(Content, 20260728, minutes: 1.5);
        var second = CityFixture.Grow(Content, 20260728, minutes: 1.5);

        Assert.True(first.Buildings.Length > 20, $"jen {first.Buildings.Length} budov");
        Assert.True(first.Population > 0);
        Assert.Equal(first.Buildings.Length, second.Buildings.Length);
        Assert.Equal(first.Population, second.Population);
        Assert.Equal(first.CityCenterX, second.CityCenterX);
    }

    [Fact]
    public void TheClockIsTickedToTheOrderedHour()
    {
        var sim = CityFixture.Grow(Content, 4711, minutes: 0.5);

        CityFixture.TickUntilTimeOfDay(sim, from: 0.90, to: 0.98);

        Assert.InRange(sim.TimeOfDay01, 0.90, 0.98);
    }
}
