using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Rendering;
using CivDle.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CivDle.Capture;

/// <summary>
/// Záběry kontrolního bodu vzhledu (docs/unity/04-roadmapa.md, F4 bod 9):
/// MonoGame strana srovnání „MonoGame vedle Unity".
///
/// <para><b>Tytéž scény jako Unity</b> (<c>LookCheckpointBTests</c>): největší
/// archivované město hráče (jen ke čtení) zblízka v poledne, za zlaté hodiny,
/// v noci a v zimě, z výšky ve dne a v noci, fotorežim s tilt-shiftem; šest
/// kolonií se stejným seedem po čtvrthodině guvernéra, v poledne a v noci.
/// Jádro je společné, takže kolonie vyrostou stejně a záběry jdou položit
/// vedle sebe.</para>
///
/// <para>Kreslí <see cref="WorldScene"/> — svět bez rozhraní, jak ho MonoGame
/// fotí. Oproti Unity záběru v něm nejsou lidé, provoz, zvěř ani počasí
/// (scéna fotek je nikdy neměla); jde o světlo, terén, budovy a atmosféru.</para>
///
/// <para>Spouští se přes <c>--look &lt;složka&gt;</c>. Profil hry je v tom
/// režimu přesměrovaný do dočasné složky (Program.cs) — srovnání nesmí nic
/// zapsat do profilu hráče.</para>
/// </summary>
public sealed class LookCheckpointDirector
{
    private const int Width = 1600;
    private const int Height = 900;

    /// <summary>Kolik taktů scény proběhne před snímkem (zpevněná zem, mlha, mraky).</summary>
    private const int SettleUpdates = 30;

    private static readonly string[] Worlds = { "dune", "frost", "archipelago", "forge", "gas_giant", "xeno" };
    private static readonly Color Background = new(16, 22, 28);

    private readonly string _directory;

    public LookCheckpointDirector(string directory) => _directory = directory;

    /// <summary>Nafotí celou sadu do složky.</summary>
    public void RenderAll(ScreenManager screens, GameContent home, GalaxyContent galaxy)
    {
        Directory.CreateDirectory(_directory);

        // Domovina.
        screens.UseWorldContent(null);
        var simulation = HomeSimulation(home, galaxy);
        var center = Center(simulation);
        TrySeason(simulation, "summer");
        Shoot(screens, simulation, center, 2f, 0.50, "home-near-noon");
        Shoot(screens, simulation, center, 2f, 0.79, "home-near-golden");
        Shoot(screens, simulation, center, 2f, 0.95, "home-near-night");
        Shoot(screens, simulation, center, 0.6f, 0.50, "home-far-noon");
        Shoot(screens, simulation, center, 0.6f, 0.95, "home-far-night");
        Shoot(screens, simulation, center, 2f, 0.79, "home-photo-golden", tiltShift: true);
        if (TrySeason(simulation, "winter"))
        {
            Shoot(screens, simulation, center, 2f, 0.50, "home-near-winter");
        }

        // Kolonie šesti světů.
        foreach (string world in Worlds)
        {
            var content = galaxy.For(world);
            screens.UseWorldContent(content);
            var colony = Colony(content);
            var colonyCenter = Center(colony);
            Shoot(screens, colony, colonyCenter, 2f, 0.50, $"{world}-noon");
            Shoot(screens, colony, colonyCenter, 2f, 0.95, $"{world}-night");
        }

        screens.UseWorldContent(null);
        Console.WriteLine($"kontrolní bod vzhledu (MonoGame): {_directory}");
    }

    /// <summary>Největší archivované město hráče (jen čtení); bez archivu malé město.</summary>
    private static Simulation HomeSimulation(GameContent content, GalaxyContent galaxy)
    {
        string archive = Path.Combine(CivDleGame.PlayerProfileDirectory(), "saves", "archiv");
        string? save = Directory.Exists(archive)
            ? Directory.GetFiles(archive, "*.civdle").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
            : null;
        if (save != null && new SaveStore(save).TryLoad(galaxy, out _) is { } loaded)
        {
            return loaded.Simulation;
        }

        var seeds = content.Gameplay.Onboarding.QuickStartSeeds;
        long seed = seeds.Count > 0 ? seeds[0] : 1;
        var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
        var simulation = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, seed), seed);
        simulation.SkipTutorial();
        simulation.DebugFillStorages();
        int house = content.Buildings.IndexOf("house");
        for (int i = 0; i < 60; i++)
        {
            simulation.DebugBuildNearCity(house);
        }

        simulation.DebugCompleteConstruction();
        return simulation;
    }

    /// <summary>Kolonie po čtvrthodině guvernéra (s výzkumem) — stejně jako Unity test.</summary>
    private static Simulation Colony(GameContent content)
    {
        var preset = content.WorldGen.Presets[content.World.PresetIndex];
        const long seed = 11;
        var terrain = WorldTerrain.Create(content, preset, seed);
        var site = LandingSiteFinder.Find(content, terrain)[0];
        var simulation = new Simulation(content, terrain, seed);
        simulation.Land(site.X, site.Y);
        simulation.Plan.SetChoosesResearch(true);
        long ticks = (long)(15 * 60 * Simulation.TicksPerSecond);
        for (long i = 0; i < ticks; i++)
        {
            simulation.Tick();
        }

        // Mladá kolonie zná jen okolí přistání; za ním je mlha války.
        simulation.Fog.Reveal(simulation.CityCenterX, simulation.CityCenterY, 40);
        return simulation;
    }

    /// <summary>Posune období na dané (nejvýš o rok); <c>false</c>, když ho svět nemá.</summary>
    private static bool TrySeason(Simulation simulation, string seasonId)
    {
        for (int i = 0; i < 8; i++)
        {
            if (simulation.CurrentSeason is { } season && season.Id.Contains(seasonId))
            {
                return true;
            }

            simulation.DebugAdvanceSeason();
        }

        return false;
    }

    private static Vector2 Center(Simulation simulation) =>
        new((simulation.CityCenterX + 0.5f) * 16f, (simulation.CityCenterY + 0.5f) * 16f);

    /// <summary>Jeden záběr do PNG: scéna bez rozhraní, kamera i denní doba jako v Unity.</summary>
    private void Shoot(
        ScreenManager screens, Simulation simulation, Vector2 center, float zoom, double timeOfDay, string name,
        bool tiltShift = false)
    {
        simulation.DebugSetTimeOfDay(timeOfDay);
        var device = screens.GraphicsDevice;
        var camera = new Camera2D();
        camera.SetViewport(Width, Height);
        camera.CenterOn(center, zoom);
        var viewport = new Viewport(0, 0, Width, Height);

        using var scene = new WorldScene(screens, screens.Content, simulation.Seed);
        for (int i = 0; i < SettleUpdates; i++)
        {
            scene.Update(1f / 60f, simulation, camera);
        }

        using var target = new RenderTarget2D(device, Width, Height);
        if (tiltShift)
        {
            using var sceneTarget = new RenderTarget2D(device, Width, Height);
            device.SetRenderTarget(sceneTarget);
            device.Clear(Background);
            scene.Draw(camera, simulation, viewport);
            using var tilt = new TiltShift(device, screens.SpriteBatch);
            tilt.Render(sceneTarget, target, new Rectangle(0, 0, Width, Height), Background, TiltShiftOptions.Gentle);
        }
        else
        {
            device.SetRenderTarget(target);
            device.Clear(Background);
            scene.Draw(camera, simulation, viewport);
        }

        device.SetRenderTarget(null);
        using var stream = File.Create(Path.Combine(_directory, name + ".png"));
        target.SaveAsPng(stream, Width, Height);
    }
}
