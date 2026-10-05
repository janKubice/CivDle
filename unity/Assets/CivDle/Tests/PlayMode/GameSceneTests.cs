using System;
using System.Collections;
using System.IO;
using System.Linq;
using CivDle.App;
using CivDle.Core.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Herní scéna se složí jako v Boot, převezme simulaci a vykreslí svět.
    ///
    /// <para>Test zároveň vyrenderuje kameru do PNG
    /// (<c>dist/unity/logs/playmode-*.png</c>) — vizuální kontrola převodu bez
    /// spouštění hotového exe (docs/unity/04-roadmapa.md, kontrolní body
    /// vzhledu).</para>
    /// </summary>
    public sealed class GameSceneTests
    {
        private const int ShotWidth = 1280;
        private const int ShotHeight = 720;

        [UnityTest]
        public IEnumerator ANewGameRendersTerrainAroundTheStart()
        {
            var services = GameBootstrap.CreateServices(ContentPaths.Resolve(), CommandLine.Parse(Array.Empty<string>()));
            yield return PlayAndShoot(services, GameLaunch.NewGame(services.Content), "playmode-new-game.png", expectBuildings: false);
        }

        [UnityTest]
        public IEnumerator AnArchivedCityLoadsAndRenders()
        {
            var services = GameBootstrap.CreateServices(ContentPaths.Resolve(), CommandLine.Parse(Array.Empty<string>()));
            string archive = Path.Combine(services.Paths.PlayerProfileDirectory, "saves", "archiv");
            string save = Directory.Exists(archive)
                ? Directory.GetFiles(archive, "*.civdle").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
                : null;
            if (save == null)
            {
                Assert.Ignore("Na stroji není archivované město — test vykreslení savu se přeskakuje.");
            }

            var loaded = new SaveStore(save).TryLoad(services.Galaxy, out string error);
            Assert.IsNotNull(loaded, $"archivované město nejde načíst: {error}");
            yield return PlayAndShoot(services, GameLaunch.FromSave(loaded, save), "playmode-archive.png", expectBuildings: true);
        }

        private static IEnumerator PlayAndShoot(GameServices services, GameLaunch launch, string fileName, bool expectBuildings)
        {
            yield return PlayAndShootScene(services, launch, fileName, expectBuildings);

            // Atlas se uvolní až po scéně — jinak by ji ještě jeden LateUpdate
            // kreslil z uvolněných textur.
            var empty = SceneManager.CreateScene("Empty after test");
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync("Game");
            services.Dispose();
        }

        private static IEnumerator PlayAndShootScene(GameServices services, GameLaunch launch, string fileName, bool expectBuildings)
        {
            yield return SceneManager.LoadSceneAsync("Game");
            var entry = SceneManager.GetActiveScene().GetRootGameObjects()
                .Select(root => root.GetComponent<IGameSceneEntry>())
                .FirstOrDefault(found => found != null);
            Assert.IsNotNull(entry, "scéna Game musí mít kořen s IGameSceneEntry");
            entry.Enter(services, launch);

            // Pár snímků: simulace odtiká, terén se upeče.
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }

            int ticks = launch.Simulation.TickCount > 0 ? (int)launch.Simulation.TickCount : 0;
            Assert.That(ticks, Is.GreaterThan(0), "simulace musí tikat");
            Assert.That(GameObject.Find("Terrain")?.transform.childCount ?? 0, Is.GreaterThan(0), "terén musí mít chunky");
            if (expectBuildings)
            {
                Assert.That(GameObject.Find("Buildings")?.transform.childCount ?? 0, Is.GreaterThan(0), "město musí mít budovy u kamery");
            }

            // Bez WaitForEndOfFrame: v batchmode se konec snímku nikdy neohlásí.
            // Scéna vykreslí kameru hned, ve výřezu podle rozlišení fotky.
            Shoot((GameScene)entry, fileName);
        }

        /// <summary>Vyrenderuje scénu do 1280×720 a uloží PNG do dist/unity/logs.</summary>
        private static void Shoot(GameScene scene, string fileName)
        {
            var target = new RenderTexture(ShotWidth, ShotHeight, 24);
            try
            {
                scene.RenderTo(target);
                RenderTexture.active = target;
                var image = new Texture2D(ShotWidth, ShotHeight, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, ShotWidth, ShotHeight), 0, 0);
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
