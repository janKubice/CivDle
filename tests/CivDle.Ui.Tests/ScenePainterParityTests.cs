using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Rendering;
using Xunit;
using ArtScene = CivDle.Art.Scene;
using Rgba = CivDle.Logic.Primitives.Rgba;

namespace CivDle.Ui.Tests;

/// <summary>
/// Malíři scény bez enginu (<c>CivDle.Art.Scene</c>, převod pro Unity) počítají
/// stejně jako renderery MonoGame — tam, kde se to dá porovnat bez grafické
/// karty: pečení mapy hustoty bajt po bajtu, barvy překryvů a krytí čtvrtí.
/// </summary>
public sealed class ScenePainterParityTests
{
    [Fact]
    public void TheDensityBakeIsByteForByteTheSame()
    {
        var (sim, content) = City();
        int cells = DensityMap.ChunkCells * DensityMap.ChunkCells;

        var mono = new BakeExtras(content.Districts);
        foreach (var road in sim.RoadTiles)
        {
            long cell = TileKey.Pack(DensityMap.FloorDiv(road.X, DensityMap.CellTiles), DensityMap.FloorDiv(road.Y, DensityMap.CellTiles));
            mono.RoadCells[cell] = mono.RoadCells.GetValueOrDefault(cell) + 1;
        }

        var art = new ArtScene.DensityExtras(content.Districts);
        art.RefreshRoads(sim.RoadTiles);

        for (int chunkY = -1; chunkY <= 0; chunkY++)
        {
            for (int chunkX = -1; chunkX <= 0; chunkX++)
            {
                var monoDay = new Microsoft.Xna.Framework.Color[cells];
                var monoNight = new Microsoft.Xna.Framework.Color[cells];
                var artDay = new Rgba[cells];
                var artNight = new Rgba[cells];
                bool monoAny = DensityMap.BakeInto(sim, chunkX, chunkY, new int[cells], monoDay, monoNight, new List<int>(), mono);
                bool artAny = ArtScene.DensityBaker.BakeInto(sim, chunkX, chunkY, new int[cells], artDay, artNight, new List<int>(), art);

                Assert.Equal(monoAny, artAny);
                for (int i = 0; i < cells; i++)
                {
                    Assert.Equal(monoDay[i].PackedValue, artDay[i].PackedValue);
                    Assert.Equal(monoNight[i].PackedValue, artNight[i].PackedValue);
                    Assert.Equal(mono.Relief[i].PackedValue, art.Relief[i].PackedValue);
                }
            }
        }
    }

    [Fact]
    public void WindowsFlickerTheSameAsMonoGame()
    {
        for (int seed = -500; seed < 500; seed += 37)
        {
            for (float time = 0f; time < 60f; time += 1.7f)
            {
                Assert.Equal(LightsRenderer.WindowAlpha(seed, time), ArtScene.NightLightsPainter.WindowAlpha(seed, time), 5);
            }
        }
    }

    [Fact]
    public void TheBottleneckColoursMatch()
    {
        var (sim, content) = City();
        var buildings = sim.Buildings;
        Assert.True(buildings.Length > 10);
        for (int i = 0; i < buildings.Length; i++)
        {
            var def = content.Buildings[buildings[i].DefIndex];
            Assert.Equal(
                StallOverlayRenderer.ColorFor(sim, buildings[i], def).PackedValue,
                ArtScene.StallOverlayPainter.ColorFor(sim, buildings[i], def).PackedValue);
        }
    }

    [Fact]
    public void TheNetworkColoursAndDistrictFillMatch()
    {
        for (int i = 0; i <= 100; i++)
        {
            double coverage = i / 100.0;
            Assert.Equal(PowerOverlayRenderer.ColorFor(coverage).PackedValue, ArtScene.NetworkOverlayPainter.ColorFor(coverage).PackedValue);
            Assert.Equal(PowerOverlayRenderer.LegendSlot(coverage), ArtScene.NetworkOverlayPainter.LegendSlot(coverage));
        }

        for (float zoom = 0.1f; zoom < 3f; zoom += 0.05f)
        {
            Assert.Equal(DistrictRenderer.FillFor(zoom), ArtScene.DistrictPainter.FillFor(zoom));
        }
    }

    [Fact]
    public void TheLightOfTheDayMatchesInEverySeasonAndWorld()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var config = content.Gameplay.DayNight;
        var seasons = new List<SeasonDef?> { null };
        seasons.AddRange(content.Seasons.Seasons);
        var atmospheres = new[] { AtmosphereProfile.Home, content.Atmosphere };
        foreach (var atmosphere in atmospheres)
        {
            foreach (var season in seasons)
            {
                for (int step = 0; step <= 400; step++)
                {
                    double time = step / 400.0;
                    Assert.Equal(DayNightCycle.NightFactor(time), CivDle.Logic.Scene.DayNightCycle.NightFactor(time));
                    Assert.Equal(DayNightCycle.DuskFactor(time), CivDle.Logic.Scene.DayNightCycle.DuskFactor(time));
                    Assert.Equal(
                        DayNightCycle.LightColor(time, config, season, atmosphere).PackedValue,
                        CivDle.Logic.Scene.DayNightCycle.LightColor(time, config, season, atmosphere).PackedValue);
                }
            }
        }
    }

    /// <summary>Malé město s ulicí, čtvrtí a sídlem — po odtikání najde systém čtvrtí i sídel.</summary>
    private static (Simulation Sim, GameContent Content) City()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        int house = content.Buildings.IndexOf("house");
        for (int y = -8; y < 8; y += 2)
        {
            for (int x = -8; x < 8; x++)
            {
                sim.TryPlaceBuildingFree(house, x, y);
            }

            for (int x = -12; x < 30; x++)
            {
                sim.TryBuildRoad(x, y + 1);
            }
        }

        for (int i = 0; i < 200; i++)
        {
            sim.Tick();
        }

        return (sim, content);
    }
}
