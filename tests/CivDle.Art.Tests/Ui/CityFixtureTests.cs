using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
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
    public void EveryShotHasItsOwnFileAndANightShotIsAtNight()
    {
        foreach (var set in new[] { StoreShots.Default, StoreShots.Second, StoreShots.Promo })
        {
            Assert.Equal(set.Count, set.Select(shot => shot.FileName).Distinct().Count());
            Assert.All(set, shot => Assert.True(shot.Zoom > 0f && (shot.Minutes > 0 || shot.Metropolis))); // velkoměsto se staví, nepěstuje
        }

        var (sim, focusX, focusY) = StoreShots.Prepare(Content, new StoreShot("night", ShotSubject.Night, Minutes: 0.5, Zoom: 3f, Seed: 4711));
        Assert.InRange(sim.TimeOfDay01, 0.90, 0.98);
        Assert.Equal((sim.CityCenterX, sim.CityCenterY), (focusX, focusY));
    }

    private static readonly Lazy<GalaxyContent> Galaxy = new(() =>
        new GalaxyContent(Path.Combine(AppContext.BaseDirectory, "data"), Array.Empty<ModPackage>(), Content));

    [Fact]
    public void ThePromoSetShowsEveryWorldOfTheGalaxy()
    {
        // Propagace má ukázat celou galaxii — každý svět aspoň jedním záběrem
        // a žádný, který v datech není.
        var colonies = Galaxy.Value.Catalog.Colonies.Select(world => world.Id).ToHashSet();
        var shown = StoreShots.Promo.Where(shot => shot.World != null).Select(shot => shot.World!).ToHashSet();
        Assert.True(colonies.SetEquals(shown), $"světy {string.Join(", ", colonies)} × záběry {string.Join(", ", shown)}");
        Assert.Contains(StoreShots.Promo, shot => shot.World == null && !shot.Hud);
    }

    [Fact]
    public void AColonyShotLandsTheColonyAndWaitsForDeepNight()
    {
        var (sim, focusX, focusY) = StoreShots.Prepare(Galaxy.Value, new StoreShot("xeno", ShotSubject.DeepNight, Minutes: 2, Zoom: 3f, Seed: 11, World: "xeno"));

        Assert.Equal("xeno", sim.Content.World.Id);
        Assert.True(sim.Buildings.Length > 0, "kolonie přistála s modulem");
        Assert.True(sim.TimeOfDay01 >= 0.97 || sim.TimeOfDay01 < 0.05, $"{sim.TimeOfDay01:0.000} není noc");
        Assert.Equal((sim.CityCenterX, sim.CityCenterY), (focusX, focusY));
    }

    [Fact]
    public void TheEruptionShotCatchesFlowingLava()
    {
        var (sim, _, _) = StoreShots.Prepare(Galaxy.Value, new StoreShot("forge", ShotSubject.Eruption, Minutes: 1, Zoom: 3f, Seed: 11, World: "forge"));

        var (path, front) = sim.ActiveLava;
        Assert.True(front >= Math.Min(12, path.Count - 1) && front >= 0, $"láva neteče (čelo {front} z {path.Count})");
    }

    [Fact]
    public void TheClockIsTickedToTheOrderedHour()
    {
        var sim = CityFixture.Grow(Content, 4711, minutes: 0.5);

        CityFixture.TickUntilTimeOfDay(sim, from: 0.90, to: 0.98);

        Assert.InRange(sim.TimeOfDay01, 0.90, 0.98);
    }
}
