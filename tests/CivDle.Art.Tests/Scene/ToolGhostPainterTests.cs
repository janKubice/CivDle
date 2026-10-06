using CivDle.Art.Scene;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Duchové nástrojů a průvodce ve světě: budova pod kurzorem se rámuje barvou
/// verdiktu, hromadná stavba ukazuje celý plán, průvodce kreslí táborák
/// a šipku — a s omezeným pohybem šipka stojí.
/// </summary>
public sealed class ToolGhostPainterTests
{
    [Fact]
    public void ABuildingGhostCoversItsFootprintWithAGreenFrame()
    {
        var (content, sim, camera, pointer) = World();
        var tools = new MapTools(sim, camera, pointer, content);
        int house = content.Buildings.IndexOf("house");
        tools.ToggleBuilding(house);
        tools.Update(mouseOverUi: false);
        Assert.True(tools.GhostVisible);
        Assert.Equal(PlacementResult.Ok, tools.GhostResult);

        var sink = new RecordingSink();
        new ToolGhostPainter(content, Sprites(content)).Paint(sim, tools, View(camera), sink);

        var def = content.Buildings[house];
        var sprite = Assert.Single(sink.Sprites);
        Assert.Equal($"building.{def.Id}", sprite.Id);
        Assert.Equal(tools.GhostX * BuildingGeometry.TileSize, sprite.X);
        Assert.Equal(def.FootprintWidth * BuildingGeometry.TileSize, sprite.Width);
        Assert.Equal(4, sink.Fills.Count(fill => fill.Color == ToolGhostPainter.FrameOk));
    }

    [Fact]
    public void AGhostThatCannotStandIsFramedRed()
    {
        var (content, sim, camera, pointer) = World();
        var tools = new MapTools(sim, camera, pointer, content);
        int house = content.Buildings.IndexOf("house");
        tools.ToggleBuilding(house);
        tools.Update(mouseOverUi: false);
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuildingFree(house, tools.GhostX, tools.GhostY));

        tools.Update(mouseOverUi: false);
        Assert.NotEqual(PlacementResult.Ok, tools.GhostResult);
        var sink = new RecordingSink();
        new ToolGhostPainter(content, Sprites(content)).Paint(sim, tools, View(camera), sink);

        Assert.Equal(4, sink.Fills.Count(fill => fill.Color == ToolGhostPainter.FrameBad));
        Assert.DoesNotContain(sink.Fills, fill => fill.Color == ToolGhostPainter.FrameOk);
    }

    [Fact]
    public void WithoutAToolNothingIsPainted()
    {
        var (content, sim, camera, pointer) = World();
        var tools = new MapTools(sim, camera, pointer, content);
        tools.Update(mouseOverUi: false);

        Assert.False(ToolGhostPainter.HasAny(tools));
        var sink = new RecordingSink();
        new ToolGhostPainter(content, Sprites(content)).Paint(sim, tools, View(camera), sink);
        Assert.Empty(sink.Fills);
        Assert.Empty(sink.Sprites);
    }

    [Fact]
    public void TheGuideLightsACampfireAndPointsTheWay()
    {
        var content = LoadContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        var guide = new OnboardingGuide(content, sim, new PlayerProfile());
        guide.Update(0.1f, 0.0);
        Assert.True(GuidePainter.HasAny(guide, showPointer: true));

        var painter = new GuidePainter(content, Sprites(content));
        var sink = new RecordingSink();
        painter.Paint(guide, showPointer: true, calm: false, time: 0.3f, sink);
        Assert.Contains(sink.Sprites, sprite => sprite.Id == "fx.campfire");

        if (guide.Target.Kind == GuidePointer.None)
        {
            return;
        }

        // S omezeným pohybem šipka stojí — v každém čase na stejném místě.
        var early = new RecordingSink();
        var late = new RecordingSink();
        painter.Paint(guide, showPointer: true, calm: true, time: 0.1f, early);
        painter.Paint(guide, showPointer: true, calm: true, time: 0.9f, late);
        var arrowEarly = early.Sprites.Single(sprite => sprite.Id == "fx.arrow");
        var arrowLate = late.Sprites.Single(sprite => sprite.Id == "fx.arrow");
        Assert.Equal(arrowEarly.Y, arrowLate.Y);
    }

    private static (GameContent Content, Simulation Sim, Camera2D Camera, ScreenPointer Pointer) World()
    {
        var content = LoadContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        var camera = new Camera2D();
        camera.SetViewport(1280, 720);
        camera.CenterOn(new System.Numerics.Vector2((sim.CityCenterX + 0.5f) * 16f, (sim.CityCenterY + 0.5f) * 16f), 2f);
        return (content, sim, camera, new ScreenPointer(new System.Numerics.Vector2(640, 360)));
    }

    private static RectI View(Camera2D camera)
    {
        var (min, max) = camera.VisibleWorldBounds();
        return new RectI((int)min.X, (int)min.Y, (int)(max.X - min.X), (int)(max.Y - min.Y));
    }

    private static SpriteCatalog Sprites(GameContent content) => new(content.Fauna, content.Buildings.All);

    private static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    /// <summary>Kurzor stojící na jednom místě obrazovky.</summary>
    private sealed class ScreenPointer : IPointerInput
    {
        public ScreenPointer(System.Numerics.Vector2 position) => MousePosition = position;

        public System.Numerics.Vector2 MousePosition { get; }

        public System.Numerics.Vector2 MouseDelta => System.Numerics.Vector2.Zero;

        public bool IsLeftDown => false;

        public bool IsRightDown => false;

        public bool IsMiddleDown => false;

        public int ScrollDelta => 0;

        public bool WasLeftPressed => false;

        public bool WasLeftReleased => false;

        public bool WasRightPressed => false;

        public bool WasRightReleased => false;
    }
}
