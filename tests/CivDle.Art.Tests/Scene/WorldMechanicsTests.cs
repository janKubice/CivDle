using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Zvláštnosti mapy a mechaniky světů (docs/unity/04-roadmapa.md, F4 bod 7):
/// kresba toho, co drží simulace — UFO, klády na řece, … — bez enginu.
/// </summary>
public sealed class WorldMechanicsTests
{
    [Fact]
    public void LogsFloatOnTheRiverAndAreReadWithoutAllocation()
    {
        var content = LoadContent();
        var sim = new Simulation(content, new RiverTerrain(content.Biomes.IndexOf("grassland")));
        Assert.True(sim.Rafts.TryDrop(5, 5, 0, 10));
        Assert.True(sim.Rafts.TryDrop(30, 5, 0, 10));

        var sink = new RecordingSink();
        int painted = RaftPainter.Paint(sim, new RectI(0, 0, 200, 200), 2f, hasSprite: true, sink);
        Assert.Equal(1, painted); // druhá kláda je mimo výřez
        Assert.Equal("fx.log", sink.Sprites[0].Id);
        Assert.Equal(80f, sink.Sprites[0].X);

        Assert.Equal(0, RaftPainter.Paint(sim, new RectI(0, 0, 200, 200), 0.3f, hasSprite: true, new RecordingSink()));
    }

    [Fact]
    public void NoUfoNoSaucer()
    {
        var content = LoadContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        var sink = new RecordingSink();
        var glow = new RecordingSink();
        bool visible = UfoPainter.Paint(sim, 1f, sink, glow);
        Assert.Equal(sim.IsUfoVisible, visible);
        if (!visible)
        {
            Assert.Empty(sink.Fills);
            Assert.Empty(glow.Fills);
        }
        else
        {
            Assert.Equal(5, sink.Fills.Count); // trup, kopule, tři světla
            Assert.Equal(6, glow.Fills.Count); // kužel paprsku
        }
    }

    [Fact]
    public void TheDesertGreensWhereWaterFlowsAndHomeHasNoTrace()
    {
        var home = LoadContent();
        Assert.False(new NetworkGroundPainter(home).HasAny, "elektřina Domoviny stopu na zemi nemá");

        var dune = new GalaxyContent(Path.Combine(AppContext.BaseDirectory, "data"), Array.Empty<Core.Content.Mods.ModPackage>(), home).For("dune");
        var preset = dune.WorldGen.Presets[dune.World.PresetIndex];
        var terrain = WorldTerrain.Create(dune, preset, 11);
        var site = Core.Galaxy.LandingSiteFinder.Find(dune, terrain)[0];
        var sim = new Simulation(dune, terrain, 11);
        Assert.Equal(PlacementResult.Ok, sim.Land(site.X, site.Y));
        for (int i = 0; i < Simulation.TicksPerSecond * 30; i++)
        {
            sim.Tick();
        }

        var painter = new NetworkGroundPainter(dune);
        Assert.True(painter.HasAny);
        var view = new RectI((site.X - 30) * 16, (site.Y - 20) * 16, 60 * 16, 40 * 16);

        var near = new RecordingSink();
        Assert.True(painter.Paint(sim, view, 2f, near), "kolem modulu teče voda");
        Assert.NotEmpty(near.Fills);

        // Z dálky jen nádech po buňkách 8×8.
        var far = new RecordingSink();
        painter.Paint(sim, view, 0.5f, far);
        Assert.All(far.Fills, fill => Assert.Equal(NetworkSystem.CellSize * 16, fill.Rect.Width));
    }

    [Fact]
    public void ABuriedHouseGetsAMoundInTheColourOfTheHazard()
    {
        var home = LoadContent();
        var dune = new GalaxyContent(Path.Combine(AppContext.BaseDirectory, "data"), Array.Empty<Core.Content.Mods.ModPackage>(), home).For("dune");
        var painter = new HazardPainter(dune);
        Assert.True(painter.HasAny, "Duna má písečné bouře");
        Assert.False(new HazardPainter(home).HasAny, "Domovina žádný jev nemá");

        var preset = dune.WorldGen.Presets[dune.World.PresetIndex];
        var terrain = WorldTerrain.Create(dune, preset, 11);
        var site = Core.Galaxy.LandingSiteFinder.Find(dune, terrain)[0];
        var sim = new Simulation(dune, terrain, 11);
        Assert.Equal(PlacementResult.Ok, sim.Land(site.X, site.Y));
        var view = new RectI((site.X - 20) * 16, (site.Y - 20) * 16, 40 * 16, 40 * 16);

        var calm = new RecordingSink();
        painter.Paint(sim, view, 0f, calm);
        Assert.Empty(calm.Fills);

        sim.DebugDisable(0, DisableCause.Burial, 600);
        var buried = new RecordingSink();
        painter.Paint(sim, view, 0f, buried);
        Assert.Equal(6, buried.Fills.Count); // tři vrstvy kopečku, každá se světlou hranou

        sim.DebugDisable(0, DisableCause.Flood, 600);
        var flooded = new RecordingSink();
        painter.Paint(sim, view, 1f, flooded);
        Assert.True(flooded.Fills.Count > 1, "voda po okna a vlnky");
    }

    [Fact]
    public void EachWorldShowsItsOwnMechanicNearTheLandingSite()
    {
        var home = LoadContent();
        Assert.False(new LavaPainter(home).HasAny);
        Assert.False(new TidePainter(home).HasAny);
        Assert.False(new FloraPainter(home).HasAny);
        Assert.False(new CloudSeaPainter(home).HasAny);

        // Výheň: průduch je kousek od modulu (láva musí k městu dotéct).
        var (forge, forgeSim, forgeView) = Land(home, "forge");
        var lava = new RecordingSink();
        new LavaPainter(forge).Paint(forgeSim, forgeView, 1f, lava);
        Assert.Contains(lava.Sprites, sprite => sprite.Id == FxImages.MistId); // průduch je kulatá žhnoucí tůňka

        // Xeno: hnízdo flóry 8–24 dlaždic od modulu.
        var (xeno, xenoSim, xenoView) = Land(home, "xeno");
        var flora = new RecordingSink();
        new FloraPainter(xeno).Paint(xenoSim, xenoView, 1f, flora);
        Assert.NotEmpty(flora.Sprites);
        Assert.All(flora.Fills, fill => Assert.True(fill.Rect.Width == 1 || fill.Rect.Height == 1, "porost a hnízda jsou měkké skvrny, obdélníky jen úponky"));

        // Nebesa: všude oblaka, kolem modulu paluba se zábradlím.
        var (sky, skySim, skyView) = Land(home, "gas_giant");
        var clouds = new RecordingSink();
        new CloudSeaPainter(sky).Paint(skySim, skyView, 2f, skyView.X + skyView.Width / 2f, skyView.Y + skyView.Height / 2f, 1f, clouds);
        Assert.True(clouds.Fills.Count > 100, "pásy mraků i paluba");

        // Souostroví: příliv aspoň kreslí, kde má (mělčiny kolem atolů).
        var (archipelago, tideSim, tideView) = Land(home, "archipelago");
        var tide = new TidePainter(archipelago);
        Assert.True(tide.HasAny);
        var tideSink = new RecordingSink();
        tide.Paint(tideSim, tideView, 1f, tideSink);
        Assert.All(tideSink.Fills, fill => Assert.True(fill.Rect.Height == 1, "voda a mokrý písek jsou měkké skvrny, obdélníky jen pěna"));

        // Obrana se kreslí jen v režimu obrany.
        Assert.False(new FrontierPainter(home).Paint(forgeSim, forgeView, 2f, new RecordingSink()));
    }

    private static (GameContent Content, Simulation Sim, RectI View) Land(GameContent home, string world)
    {
        var content = new GalaxyContent(Path.Combine(AppContext.BaseDirectory, "data"), Array.Empty<Core.Content.Mods.ModPackage>(), home).For(world);
        var preset = content.WorldGen.Presets[content.World.PresetIndex];
        var terrain = WorldTerrain.Create(content, preset, 11);
        var site = Core.Galaxy.LandingSiteFinder.Find(content, terrain)[0];
        var sim = new Simulation(content, terrain, 11);
        Assert.Equal(PlacementResult.Ok, sim.Land(site.X, site.Y));
        return (content, sim, new RectI((site.X - 30) * 16, (site.Y - 30) * 16, 60 * 16, 60 * 16));
    }

    private static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    /// <summary>Tráva, přes kterou všude teče řeka na východ.</summary>
    private sealed class RiverTerrain : ITerrain
    {
        private readonly byte _biome;

        public RiverTerrain(int biome) => _biome = (byte)biome;

        public byte BiomeAt(int x, int y) => _biome;

        public bool TryRiverFlow(int x, int y, out int dx, out int dy)
        {
            dx = 1;
            dy = 0;
            return true;
        }
    }
}
