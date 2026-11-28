using CivDle.Core.Content;
using CivDle.Logic.Capture;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Velkoměsto pro trailer a snímky: je opravdu velké, houstne ke středu
/// (věžáky uprostřed, ne na okraji), má asfaltovou síť ulic, nevisí na něm
/// lešení a ze stejného semínka vyjde stejné.
/// </summary>
public sealed class MetropolisFixtureTests
{
    private static readonly GameContent Content =
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    [Fact]
    public void TheMetropolisIsBigDenseInTheMiddleAndFinished()
    {
        var (sim, centerX, centerY) = MetropolisFixture.Build(Content, 4242);
        var buildings = sim.Buildings.ToArray();

        Assert.True(buildings.Length > 1500, $"velkoměsto má {buildings.Length} budov");
        Assert.True(sim.RoadTiles.Count > 3000, $"síť ulic má {sim.RoadTiles.Count} dlaždic");
        Assert.All(buildings, building => Assert.True(building.IsComplete, "na snímku nevisí lešení"));

        int highRise = Content.Buildings.IndexOf("high_rise");
        int span = MetropolisFixture.BlocksPerSide * MetropolisFixture.BlockPitch / 2;
        int towersInside = buildings.Count(b => b.DefIndex == highRise && Math.Max(Math.Abs(b.X - centerX), Math.Abs(b.Y - centerY)) < span / 2);
        int towersOutside = buildings.Count(b => b.DefIndex == highRise && Math.Max(Math.Abs(b.X - centerX), Math.Abs(b.Y - centerY)) >= span * 0.8);
        Assert.True(towersInside > 50, $"věžáků ve středu je {towersInside}");
        Assert.True(towersInside > towersOutside * 5, $"věžáky mají být uprostřed ({towersInside}), ne na okraji ({towersOutside})");
    }

    [Fact]
    public void TheSameSeedBuildsTheSameCity()
    {
        var (first, _, _) = MetropolisFixture.Build(Content, 777);
        var (second, _, _) = MetropolisFixture.Build(Content, 777);

        Assert.Equal(first.Buildings.Length, second.Buildings.Length);
        Assert.Equal(
            first.Buildings.ToArray().Select(b => (b.DefIndex, b.X, b.Y)).Take(400),
            second.Buildings.ToArray().Select(b => (b.DefIndex, b.X, b.Y)).Take(400));
    }
}
