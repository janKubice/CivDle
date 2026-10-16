#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CivDle.App;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Kontrolní bod vzhledu B (docs/unity/04-roadmapa.md, F4 bod 9): sada
    /// záběrů se vším z F4 — světlo, nebe, voda, počasí, život, mechaniky
    /// světů — do <c>dist/unity/logs/look-b/</c>. Cíl není shoda pixelů
    /// s MonoGame, ale „stejná hra, hezčí světlo"; sadu schvaluje autor.
    ///
    /// <list type="bullet">
    /// <item><description>Domovina (největší archivované město hráče, jen čtení;
    /// bez něj malé město): zblízka poledne, zlatá hodina, noc, zima;
    /// z výšky poledne a noc; fotorežim.</description></item>
    /// <item><description>Šest světů: kolonie po čtvrthodině guvernéra, zblízka
    /// v poledne a v noci.</description></item>
    /// </list>
    ///
    /// <para>Test je pomalý (staví kolonie) a nic netvrdí kromě toho, že
    /// záběry vznikly — schválení je lidská práce.</para>
    /// </summary>
    public sealed class LookCheckpointBTests
    {
        private const int Width = 1600;
        private const int Height = 900;

        private static readonly string[] Worlds = { "dune", "frost", "archipelago", "forge", "gas_giant", "xeno" };

        [UnityTest]
        [Explicit("kontrolní bod vzhledu — pomalý, spouští se ručně filtrem")]
        [Timeout(900_000)]
        public IEnumerator ShotsForLookCheckpointB()
        {
            var services = GameBootstrap.CreateServices(ContentPaths.Resolve(), CommandLine.Parse(Array.Empty<string>()));
            return TestRig.Run(Body(services), () => Cleanup(services));
        }

        private static IEnumerator Cleanup(GameServices services)
        {
            yield return TestRig.UnloadGameScenes();
            services.Dispose();
        }

        private static IEnumerator Body(GameServices services)
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs", "look-b"));
            Directory.CreateDirectory(folder);
            int shots = 0;

            // Domovina.
            var home = HomeLaunch(services);
            GameScene? scene = null;
            yield return Enter(services, home, entered => scene = entered);
            var simulation = home.Simulation;
            var center = Center(simulation);

            // Den, zlatá hodina, noc a pohled z výšky v létě; zima má vlastní záběr.
            // Archivní město může stát v kterémkoli období.
            TrySeason(simulation, "summer");
            foreach (var (name, time) in new[] { ("noon", 0.50), ("golden", 0.79), ("night", 0.95) })
            {
                yield return Shoot(scene!, simulation, center, 2f, time, Path.Combine(folder, $"home-near-{name}.png"));
                shots++;
            }

            yield return Shoot(scene!, simulation, center, 0.6f, 0.5, Path.Combine(folder, "home-far-noon.png"));
            yield return Shoot(scene!, simulation, center, 0.6f, 0.95, Path.Combine(folder, "home-far-night.png"));
            shots += 2;

            scene!.SetPhotoMode(true);
            yield return Shoot(scene, simulation, center, 2f, 0.79, Path.Combine(folder, "home-photo-golden.png"));
            scene.SetPhotoMode(false);
            shots++;

            if (TrySeason(simulation, "winter"))
            {
                yield return Shoot(scene, simulation, center, 2f, 0.5, Path.Combine(folder, "home-near-winter.png"));
                shots++;
            }

            yield return TestRig.UnloadGameScenes();

            // Kolonie šesti světů.
            foreach (string world in Worlds)
            {
                var colony = ColonyLaunch(services, world);
                yield return Enter(services, colony, entered => scene = entered);
                var colonyCenter = Center(colony.Simulation);
                yield return Shoot(scene!, colony.Simulation, colonyCenter, 2f, 0.5, Path.Combine(folder, $"{world}-noon.png"));
                yield return Shoot(scene!, colony.Simulation, colonyCenter, 2f, 0.95, Path.Combine(folder, $"{world}-night.png"));
                shots += 2;
                yield return TestRig.UnloadGameScenes();
            }

            Debug.Log($"CivDle: kontrolní bod B — {shots} záběrů v {folder}");
            Assert.That(shots, Is.GreaterThanOrEqualTo(19));
        }

        private static IEnumerator Enter(GameServices services, GameLaunch launch, Action<GameScene> entered)
        {
            yield return SceneManager.LoadSceneAsync("Game");
            var scene = SceneManager.GetActiveScene().GetRootGameObjects()
                .Select(root => root.GetComponent<GameScene>())
                .First(found => found != null);
            scene.Enter(services, launch);
            while (!scene.Speed.IsPaused)
            {
                scene.Speed.Next(); // pauza: denní doba se nastavuje ručně
            }

            entered(scene);
        }

        /// <summary>
        /// Jeden záběr. Svět běží herním časem, ale hra stojí — proto se pár
        /// snímků presentuje s hodinami rozběhnutými ručně: mraky, lidé a zvěř
        /// se rozmístí a terén kolem výřezu se dopeče.
        /// </summary>
        private static IEnumerator Shoot(GameScene scene, Simulation simulation, System.Numerics.Vector2 center, float zoom, double time, string file)
        {
            // Čas se nastaví jen jednou: DebugSetTimeOfDay přetáčí vždy dopředu,
            // takže volání za každý snímek běžící hry by pokaždé přeskočilo skoro
            // celý den — za devadesát snímků by uteklo celé období. Za ty snímky
            // se denní doba posune o zlomek procenta.
            simulation.DebugSetTimeOfDay(time);
            scene.ViewCamera.CenterOn(center, zoom);
            scene.Speed.Next(); // 1× — život se rozběhne
            for (int i = 0; i < 90; i++)
            {
                yield return null;
            }

            while (!scene.Speed.IsPaused)
            {
                scene.Speed.Next();
            }

            yield return null;

            var target = new RenderTexture(Width, Height, 24);
            try
            {
                scene.RenderTo(target);
                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                File.WriteAllBytes(file, image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
            }
            finally
            {
                RenderTexture.active = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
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

        private static GameLaunch HomeLaunch(GameServices services)
        {
            string archive = Path.Combine(services.Paths.PlayerProfileDirectory, "saves", "archiv");
            string? save = Directory.Exists(archive)
                ? Directory.GetFiles(archive, "*.civdle").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
                : null;
            if (save != null && new SaveStore(save).TryLoad(services.Galaxy, out _) is { } loaded)
            {
                return GameLaunch.FromSave(loaded, save);
            }

            var launch = GameLaunch.NewGame(services.Content);
            var simulation = launch.Simulation;
            simulation.SkipTutorial();
            simulation.DebugFillStorages();
            int house = simulation.Content.Buildings.IndexOf("house");
            for (int i = 0; i < 60; i++)
            {
                simulation.DebugBuildNearCity(house);
            }

            simulation.DebugCompleteConstruction();
            return launch;
        }

        /// <summary>Kolonie po čtvrthodině guvernéra (s výzkumem) — ať je na co se dívat.</summary>
        private static GameLaunch ColonyLaunch(GameServices services, string world)
        {
            var content = services.Galaxy.For(world);
            var preset = content.WorldGen.Presets[content.World.PresetIndex];
            const long seed = 11;
            var terrain = WorldTerrain.Create(content, preset, seed);
            var site = LandingSiteFinder.Find(content, terrain)[0];
            var simulation = new Simulation(content, terrain, seed);
            Assert.AreEqual(PlacementResult.Ok, simulation.Land(site.X, site.Y), $"přistání na {world}");
            simulation.Plan.SetChoosesResearch(true);
            long ticks = (long)(15 * 60 * Simulation.TicksPerSecond);
            for (long i = 0; i < ticks; i++)
            {
                simulation.Tick();
            }

            // Mlha války: mladá kolonie zná jen okolí přistání (~24 dlaždic) a za
            // tím je tma — na záběru přes celý výřez by okraj vypadal jako chyba.
            // Kontrolní bod posuzuje vzhled světa, proto se okolí odkryje.
            simulation.Fog.Reveal(simulation.CityCenterX, simulation.CityCenterY, 40);

            string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
            return new GameLaunch(simulation, new SaveMetadata(seed, sizeId, preset.Id, DateTime.UtcNow), $"kolonie {world}");
        }

        private static System.Numerics.Vector2 Center(Simulation simulation) =>
            new System.Numerics.Vector2((simulation.CityCenterX + 0.5f) * 16f, (simulation.CityCenterY + 0.5f) * 16f);
    }
}
