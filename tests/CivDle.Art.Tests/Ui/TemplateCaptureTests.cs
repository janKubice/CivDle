using System.Numerics;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Nasnímaná šablona: tah přes zástavbu ji uloží do profilu i se jménem,
/// prázdný výběr se neukládá a bez tahu se nestane nic.
/// </summary>
public sealed class TemplateCaptureTests
{
    [Fact]
    public void ADragOverBuildingsSavesANamedTemplate()
    {
        var (content, loc, sim, camera, pointer, tools) = World();
        int house = content.Buildings.IndexOf("house");
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuildingFree(house, 10, 10));
        var profile = new PlayerProfile();

        Assert.Equal(TemplateCapture.Outcome.None,
            TemplateCapture.TryCollect(tools, sim, content, loc, profile, out _, out _));

        Drag(tools, camera, pointer, (8, 8), (14, 14));
        var outcome = TemplateCapture.TryCollect(tools, sim, content, loc, profile, out string message, out var color);

        Assert.Equal(TemplateCapture.Outcome.Saved, outcome);
        Assert.Single(profile.Templates);
        Assert.Equal(loc.Format("templates.defaultName", 1), profile.Templates[0].Name);
        Assert.Equal(loc.Format("toast.templateSaved", 1), message);
        Assert.Equal(UiPalette.Good, color);

        // Vyzvednutí je jednorázové.
        Assert.Equal(TemplateCapture.Outcome.None,
            TemplateCapture.TryCollect(tools, sim, content, loc, profile, out _, out _));
    }

    [Fact]
    public void AnEmptySelectionIsNotSaved()
    {
        var (content, loc, sim, camera, pointer, tools) = World();
        var profile = new PlayerProfile();

        Drag(tools, camera, pointer, (40, 40), (44, 44));

        Assert.Equal(TemplateCapture.Outcome.Empty,
            TemplateCapture.TryCollect(tools, sim, content, loc, profile, out string message, out _));
        Assert.Empty(profile.Templates);
        Assert.Equal(loc["toast.templateEmpty"], message);
    }

    private static void Drag(MapTools tools, Camera2D camera, ScriptedPointer pointer, (int X, int Y) from, (int X, int Y) to)
    {
        tools.ToggleTemplateCapture();
        pointer.Press(ScreenOf(camera, from));
        tools.Update(mouseOverUi: false);
        pointer.Release(ScreenOf(camera, to));
        tools.Update(mouseOverUi: false);
    }

    private static Vector2 ScreenOf(Camera2D camera, (int X, int Y) tile) =>
        camera.WorldToScreen(new Vector2((tile.X + 0.5f) * BuildingGeometry.TileSize, (tile.Y + 0.5f) * BuildingGeometry.TileSize));

    private static (GameContent, Localization, Simulation, Camera2D, ScriptedPointer, MapTools) World()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var loc = new Localization(content.Languages, content.Languages[0].Id);
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        var camera = new Camera2D();
        camera.SetViewport(1280, 720);
        camera.CenterOn(new Vector2(12 * BuildingGeometry.TileSize, 12 * BuildingGeometry.TileSize), 1f);
        var pointer = new ScriptedPointer();
        return (content, loc, sim, camera, pointer, new MapTools(sim, camera, pointer, content));
    }

    /// <summary>Myš, která umí jeden stisk a jedno puštění.</summary>
    private sealed class ScriptedPointer : IPointerInput
    {
        public Vector2 MousePosition { get; private set; }

        public Vector2 MouseDelta => Vector2.Zero;

        public bool IsLeftDown { get; private set; }

        public bool IsRightDown => false;

        public bool IsMiddleDown => false;

        public int ScrollDelta => 0;

        public bool WasLeftPressed { get; private set; }

        public bool WasLeftReleased { get; private set; }

        public bool WasRightPressed => false;

        public bool WasRightReleased => false;

        public void Press(Vector2 at)
        {
            MousePosition = at;
            IsLeftDown = true;
            WasLeftPressed = true;
            WasLeftReleased = false;
        }

        public void Release(Vector2 at)
        {
            MousePosition = at;
            IsLeftDown = false;
            WasLeftPressed = false;
            WasLeftReleased = true;
        }
    }
}
