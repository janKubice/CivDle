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

        // Dvě kulaté skvrny teplého světla na budovu (louže a jádro) se středem
        // nad půdorysem; louže sahá za budovu — světlo padá do ulice.
        var pools = sink.Sprites.Where(sprite => sprite.Id == FxImages.LightId && sprite.Tint.R > sprite.Tint.B).ToList();
        Assert.Equal(sim.Buildings.Length * 2, pools.Count);
        var centres = sim.Buildings.ToArray().Select(building =>
        {
            var footprint = BuildingGeometry.Footprint(building, content.Buildings[building.DefIndex]);
            return (X: footprint.X + footprint.Width * 0.5f, Y: footprint.Y + footprint.Height * 0.5f, Size: Math.Max(footprint.Width, footprint.Height));
        }).ToList();
        Assert.All(pools, pool => Assert.Contains(centres, centre =>
            MathF.Abs(pool.X + pool.Width * 0.5f - centre.X) < 0.01f && MathF.Abs(pool.Y + pool.Height * 0.5f - centre.Y) < 0.01f
            && pool.Width > centre.Size));

        // Světlo má plné krytí a jas ve složkách: v aditivní vrstvě by se krytí
        // pod jedna umocnilo a zář by zmizela.
        Assert.All(pools, pool => Assert.Equal(255, pool.Tint.A));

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

        Assert.Equal(sim.Buildings.Length * 2, glow.Sprites.Count);
        int expectedLamps = sim.RoadTiles.Count(tile => NightLightsPainter.HasLamp(tile.X, tile.Y));
        Assert.Equal(expectedLamps, lamps.Fills.Count);
        Assert.Equal(expectedLamps, lamps.Sprites.Count);

        // Upečená okna mají stálý jas — stejný obdélník jako mihotavá, jen bez vln.
        var whole = new RecordingSink();
        painter.Paint(sim, View(), 2f, nightFactor: 1f, time: 3f, whole);
        var flickering = whole.Fills.Where(fill => fill.Color.R > 0 && fill.Color.B < fill.Color.R && fill.Rect.Width < 8 && fill.Rect.Height < 8);
        Assert.Equal(flickering.Select(fill => fill.Rect).OrderBy(r => (r.X, r.Y)), windows.Fills.Select(fill => fill.Rect).OrderBy(r => (r.X, r.Y)));
        Assert.All(windows.Fills, fill => Assert.Equal((NightLightsPainter.WindowColor * NightLightsPainter.SteadyWindowAlpha).R, fill.Color.R));
    }

    [Fact]
    public void BakedWindowsCarryTheirFlickerPhaseForTheShader()
    {
        // Upečená okna mihotá shader: každé dostane fázi své vlny, a ta dá
        // přesně týž jas jako kreslení za snímek (WindowAlpha).
        var (content, sim) = Town();
        var painter = new NightLightsPainter(content, Sprites(content));
        var baked = new FlickerRecordingSink();
        painter.PaintWindows(sim, -16, -16, 64, 1f, null, baked);

        Assert.NotEmpty(baked.Phases);
        Assert.All(baked.Phases, phase => Assert.NotNull(phase));
        Assert.Null(baked.Current); // po oknech se fáze vrátí — další kresba je stálá
        Assert.True(baked.Phases.Distinct().Count() > baked.Phases.Count / 2, "okna nemihotají v jednom rytmu");

        for (float time = 0f; time < 60f; time += 1.7f)
        {
            Assert.Equal(NightLightsPainter.WindowAlpha(42, time), NightLightsPainter.Flicker(NightLightsPainter.WindowPhase(42), time));
        }

        // Kreslení za snímek fáze nepřibaluje — jas už je v barvě.
        var live = new FlickerRecordingSink();
        painter.PaintWindows(sim, -16, -16, 64, 1f, 3f, live);
        Assert.All(live.Phases, phase => Assert.Null(phase));
    }

    /// <summary>Příjemce s mihotáním: ke každému obdélníku si zapíše fázi, se kterou přišel.</summary>
    private sealed class FlickerRecordingSink : IQuadSink, IFlickerSink
    {
        public List<float?> Phases { get; } = new();

        public float? Current { get; private set; }

        public void SetFlicker(float? phase) => Current = phase;

        public void Fill(RectI rect, Rgba color) => Phases.Add(Current);

        public void Sprite(string id, float x, float y, float width, float height, Rgba tint, bool flipX = false) => Phases.Add(Current);

        public void SpriteRotated(
            string id, float positionX, float positionY, float width, float height,
            float originX, float originY, float rotation, Rgba tint, bool flipX = false) => Phases.Add(Current);
    }

    [Fact]
    public void WorkshopsGlowButFieldsAndMonumentsStayDark()
    {
        var content = LoadContent();
        var sprites = Sprites(content);
        var painter = new NightLightsPainter(content, sprites);

        Assert.True(Pools(content, painter, "sawmill") > 0, "dílna pracuje i v noci");
        Assert.True(Pools(content, painter, "house") > 0, "dům svítí okny");
        Assert.Equal(0, Pools(content, painter, "farm"));
        Assert.Equal(0, Pools(content, painter, "standing_stones"));
    }

    /// <summary>Kolik kruhů světla dostane jediná budova daného typu.</summary>
    private static int Pools(GameContent content, NightLightsPainter painter, string id)
    {
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        sim.DebugPlaceBuilding(content.Buildings.IndexOf(id), 2, 2);
        Assert.Equal(1, sim.Buildings.Length);
        var sink = new RecordingSink();
        painter.PaintGlow(sim, 0, 0, 16, 1f, sink);
        return sink.Sprites.Count;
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
