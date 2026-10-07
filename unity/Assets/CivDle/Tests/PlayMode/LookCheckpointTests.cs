#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CivDle.App;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Kontrolní bod vzhledu A (docs/unity/04-roadmapa.md, F2 bod 9): pár
    /// záběrů s prvním nastavením Global Light 2D a Bloom — poledne, zlatá
    /// hodina a noc, zblízka i z dálky — do <c>dist/unity/logs/look-a-*.png</c>.
    /// Hráč (autor) podle nich schválí směr dřív, než se ladí všechno ostatní.
    ///
    /// <para>Bere největší archivované město hráče (jen čtení); bez něj
    /// postaví malé město na nové hře. Od F4 jsou v záběrech i okna a lampy
    /// v noci, mraky a jejich stíny, mlha a paprsky za rozbřesku.</para>
    /// </summary>
    public sealed class LookCheckpointTests
    {
        private const int Width = 1600;
        private const int Height = 900;

        private static readonly (string Name, double Time)[] Times =
        {
            ("dawn", 0.22),
            ("noon", 0.50),
            ("golden", 0.79),
            ("night", 0.95),
        };

        [UnityTest]
        public IEnumerator ShotsAtNoonGoldenHourAndNight()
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
            var launch = CityLaunch(services);
            yield return SceneManager.LoadSceneAsync("Game");
            var scene = SceneManager.GetActiveScene().GetRootGameObjects()
                .Select(root => root.GetComponent<GameScene>())
                .First(found => found != null);
            scene.Enter(services, launch);
            scene.Speed.Next(); // 1× → 2×… rychlost nehraje roli, čas se nastavuje ručně
            while (!scene.Speed.IsPaused)
            {
                scene.Speed.Next(); // pauza: světlo se nemá mezi snímky posunout
            }

            var simulation = launch.Simulation;
            var center = CityCenter(simulation);
            foreach (var (zoomName, zoom) in new[] { ("near", 2.0f), ("far", 0.9f) })
            {
                foreach (var (name, time) in Times)
                {
                    simulation.DebugSetTimeOfDay(time);
                    scene.ViewCamera.CenterOn(center, zoom);

                    // Pár snímků: terén a budovy kolem nového výřezu se dopečou.
                    for (int i = 0; i < 40; i++)
                    {
                        yield return null;
                    }

                    Shoot(scene, $"look-a-{zoomName}-{name}.png");
                }
            }

            Assert.IsNotNull(scene.Lighting, "herní scéna má světlo");
            simulation.DebugSetTimeOfDay(0.95);
            scene.Lighting!.Present(simulation, simulation.Content, simulation.TimeOfDay01);
            Assert.Less(scene.Lighting.LightColor.r, 200, "v noci je světlo tlumené");
        }

        private static GameLaunch CityLaunch(GameServices services)
        {
            string archive = Path.Combine(services.Paths.PlayerProfileDirectory, "saves", "archiv");
            string? save = Directory.Exists(archive)
                ? Directory.GetFiles(archive, "*.civdle").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
                : null;
            if (save != null && new SaveStore(save).TryLoad(services.Galaxy, out _) is { } loaded)
            {
                return GameLaunch.FromSave(loaded, save);
            }

            // Bez archivu: malé město na nové hře.
            var launch = GameLaunch.NewGame(services.Content);
            var simulation = launch.Simulation;
            simulation.SkipTutorial();
            simulation.DebugFillStorages();
            int house = simulation.Content.Buildings.IndexOf("house");
            for (int i = 0; i < 40; i++)
            {
                simulation.DebugBuildNearCity(house);
            }

            simulation.DebugCompleteConstruction();
            return launch;
        }

        private static System.Numerics.Vector2 CityCenter(Simulation simulation) =>
            new System.Numerics.Vector2((simulation.CityCenterX + 0.5f) * 16f, (simulation.CityCenterY + 0.5f) * 16f);

        private static void Shoot(GameScene scene, string fileName)
        {
            var target = new RenderTexture(Width, Height, 24);
            try
            {
                scene.RenderTo(target);
                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, fileName), image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
            }
            finally
            {
                RenderTexture.active = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }
    }
}
