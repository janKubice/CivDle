using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Noční světla: ve dne nic, v noci zář nad každou budovou a okna jen uvnitř
/// těla budovy (i vysoké a zrcadlené), lampy po třech dlaždicích silnice.
/// </summary>
public sealed class NightLightsPainterTests
{
    [Fact]
    public void ByDayNothingIsLit()
    {
        var (content, sim) = Town();
        var sink = new RecordingSink();
        new NightLightsPainter(content, Sprites(content)).Paint(sim, View(), 2f, nightFactor: 0f, time: 1f, sink);
        Assert.Empty(sink.Fills);
        Assert.False(NightLightsPainter.IsLit(0f));
    }

    [Fact]
    public void AtNightEveryBuildingGlowsAndWindowsStayOnTheBody()
    {
        var (content, sim) = Town();
        var sprites = Sprites(content);
        var sink = new RecordingSink();
        new NightLightsPainter(content, sprites).Paint(sim, View(), 2f, nightFactor: 1f, time: 3f, sink);

        // Tři vrstvy záře na budovu.
        int glows = sink.Fills.Count(fill => fill.Color.R == (NightLightsPainter.GlowColor * 0.18f).R
            && fill.Color.G == (NightLightsPainter.GlowColor * 0.18f).G);
        Assert.Equal(sim.Buildings.Length, glows);

        // Každé okno leží v těle některé budovy (s falešnou výškou).
        var bodies = sim.Buildings.ToArray().Select(building =>
        {
            var def = content.Buildings[building.DefIndex];
            var look = BuildingVariation.For(building.X, building.Y, building.DefIndex);
            var footprint = BuildingGeometry.Footprint(building, def);
            return BuildingGeometry.VisualRect(
                new RectI(footprint.X + look.OffsetX, footprint.Y + look.OffsetY, footprint.Width, footprint.Height), def.VisualHeight);
        }).ToList();
        var windows = sink.Fills.Where(fill => fill.Color.R > 0 && fill.Color.B < fill.Color.R && fill.Rect.Width < 8 && fill.Rect.Height < 8).ToList();
        Assert.NotEmpty(windows);
        Assert.All(windows, window => Assert.Contains(bodies, body =>
            window.Rect.X >= body.X && window.Rect.Right <= body.Right + 1
            && window.Rect.Y >= body.Y && window.Rect.Bottom <= body.Bottom + 1));
    }

    [Fact]
    public void LampsStandEveryThirdTileOfRoad()
    {
        var content = LoadContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        for (int x = 0; x < 12; x++)
        {
            sim.TryBuildRoad(x, 0);
        }

        var sink = new RecordingSink();
        new NightLightsPainter(content, Sprites(content)).Paint(sim, View(), 2f, nightFactor: 1f, time: 0f, sink);
        int cores = sink.Fills.Count(fill => fill.Rect.Width == 2 && fill.Rect.Height == 2);
        int expected = sim.RoadTiles.Count(tile => (tile.X * 2 + tile.Y * 3) % NightLightsPainter.LampSpacing == 0);
        Assert.True(expected > 0);
        Assert.Equal(expected, cores);

        // Z velké dálky lampy nejsou (dva pixely by jen šuměly).
        var far = new RecordingSink();
        new NightLightsPainter(content, Sprites(content)).Paint(sim, View(), 0.3f, nightFactor: 1f, time: 0f, far);
        Assert.DoesNotContain(far.Fills, fill => fill.Rect.Width == 2 && fill.Rect.Height == 2);
    }

    [Fact]
    public void ChunksPaintEveryBuildingAndLampExactlyOnce()
    {
        // Město přes hranici čtverců: kotva rozhoduje, kdo budovu kreslí.
        var (content, sim) = Town(originX: 12, originY: 12);
        for (int x = 0; x < 40; x++)
        {
            sim.TryBuildRoad(x, 10);
        }

        var painter = new NightLightsPainter(content, Sprites(content));
        var glow = new RecordingSink();
        var lamps = new RecordingSink();
        var windows = new RecordingSink();
        for (int cy = -1; cy <= 2; cy++)
        {
            for (int cx = -1; cx <= 2; cx++)
            {
                painter.PaintGlow(sim, cx * 16, cy * 16, 16, 1f, glow);
                NightLightsPainter.PaintLamps(sim, cx * 16, cy * 16, 16, 1f, lamps);
                painter.PaintWindows(sim, cx * 16, cy * 16, 16, 1f, null, windows);
            }
        }

        Assert.Equal(sim.Buildings.Length * 3, glow.Fills.Count);
        int expectedLamps = sim.RoadTiles.Count(tile => NightLightsPainter.HasLamp(tile.X, tile.Y));
        Assert.Equal(expectedLamps * 2, lamps.Fills.Count);

        // Upečená okna mají stálý jas — stejný obdélník jako mihotavá, jen bez vln.
        var whole = new RecordingSink();
        painter.Paint(sim, View(), 2f, nightFactor: 1f, time: 3f, whole);
        var flickering = whole.Fills.Where(fill => fill.Color.R > 0 && fill.Color.B < fill.Color.R && fill.Rect.Width < 8 && fill.Rect.Height < 8);
        Assert.Equal(flickering.Select(fill => fill.Rect).OrderBy(r => (r.X, r.Y)), windows.Fills.Select(fill => fill.Rect).OrderBy(r => (r.X, r.Y)));
        Assert.All(windows.Fills, fill => Assert.Equal((NightLightsPainter.WindowColor * NightLightsPainter.SteadyWindowAlpha).R, fill.Color.R));
    }

    private static (GameContent Content, Simulation Sim) Town(int originX = 0, int originY = 0)
    {
        var content = LoadContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        int house = content.Buildings.IndexOf("house");
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                sim.TryPlaceBuildingFree(house, originX + x * 2, originY + y * 2);
            }
        }

        return (content, sim);
    }

    private static RectI View() => new(-200, -200, 600, 600);

    private static SpriteCatalog Sprites(GameContent content) => new(content.Fauna, content.Buildings.All);

    private static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
}
