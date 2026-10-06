#nullable enable
using System;
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Snímek hry i s HUD do <c>dist/unity/logs/playmode-hud.png</c> — vizuální
    /// kontrola rozvržení HUD (testy textů neřeknou, jestli panel neleží přes
    /// jiný). Svět se vyrenderuje kamerou, UI do vlastní textury panelu
    /// a obojí se složí na CPU.
    /// </summary>
    public sealed class HudShotTests
    {
        /// <summary>Běžný monitor: 1080p, měřítko UI 1.</summary>
        [UnityTest]
        public IEnumerator TheHudLaysOutAtFullHd() => Shot(1920, 1080, "playmode-hud-1080.png");

        /// <summary>Nízké okno: do 900 px se UI zvětší (HandheldBoost) a pravý sloupec se musí přeskládat.</summary>
        [UnityTest]
        public IEnumerator TheHudLaysOutInALowWindow() => Shot(1600, 900, "playmode-hud-900.png");

        private static IEnumerator Shot(int width, int height, string fileName)
        {
            string profile = Path.Combine(Path.GetTempPath(), $"civdle-hudshot-{Guid.NewGuid():N}");
            var defaults = ContentPaths.Resolve();
            var paths = new ContentPaths(defaults.DataDirectory, defaults.ModsDirectory, profile, profile);
            var services = GameBootstrap.CreateServices(paths, CommandLine.Parse(Array.Empty<string>()));
            var host = new GameObject("Test UI");
            UnityEngine.Object.DontDestroyOnLoad(host);
            var uiTarget = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            PanelSettings? panel = null;
            try
            {
#if UNITY_EDITOR
                var template = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/CivDle/UI/CivDlePanel.asset");
                var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<UiCatalog>("Assets/CivDle/UI/CivDleUiCatalog.asset");
#else
                PanelSettings? template = null;
                UiCatalog? catalog = null;
#endif
                Assert.IsNotNull(template);
                Assert.IsNotNull(catalog);
                panel = UnityEngine.Object.Instantiate(template!);
                panel.targetTexture = uiTarget;
                panel.clearColor = true;
                panel.colorClearValue = new Color(0f, 0f, 0f, 0f);
                services.AttachUi(new UiHost(panel, host.transform, services.Settings), catalog!);
                var ui = services.UiContext!;

                // Načítací obrazovku tiká scéna, ze které se odchází — hra se zakládá z menu.
                services.Flow.ShowMenu(status: null);
                for (int i = 0; i < 600 && !(ui.Screens.Top is CivDle.UI.Screens.MainMenuScreen); i++)
                {
                    yield return null;
                }

                services.Flow.StartCustom(12345, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
                for (int i = 0; i < 1200 && UnityEngine.Object.FindAnyObjectByType<GameScene>()?.Hud == null; i++)
                {
                    yield return null;
                }

                var scene = UnityEngine.Object.FindAnyObjectByType<GameScene>();
                Assert.IsNotNull(scene?.Hud, "hra s HUD");

                // Kus hraní: průvodce doběhne, otevře se katalog budov, chvíli se tiká.
                var simulation = services.Flow.Current!.Simulation;
                simulation.SkipTutorial();
                simulation.DebugFillStorages();
                int house = simulation.Content.Buildings.IndexOf("house");
                for (int i = 0; i < 6; i++)
                {
                    simulation.DebugBuildNearCity(house);
                }

                scene!.Hud!.SetBuildMenuOpen(true);
                scene.Hud.Toasts.Add("Zpráva pro kontrolu rozvržení", Logic.Ui.UiPalette.Good);
                for (int i = 0; i < 90; i++)
                {
                    yield return null;
                }

                Compose(scene, uiTarget, fileName);
            }
            finally
            {
                var empty = SceneManager.CreateScene("Empty after hud shot");
                SceneManager.SetActiveScene(empty);
                var game = SceneManager.GetSceneByName("Game");
                if (game.isLoaded)
                {
                    foreach (var root in game.GetRootGameObjects())
                    {
                        root.SetActive(false);
                    }

                    SceneManager.UnloadSceneAsync("Game");
                }

                services.Dispose();
                UnityEngine.Object.Destroy(host);
                if (panel != null)
                {
                    UnityEngine.Object.Destroy(panel);
                }

                uiTarget.Release();
                UnityEngine.Object.Destroy(uiTarget);
                try
                {
                    Directory.Delete(profile, recursive: true);
                }
                catch (IOException)
                {
                }
            }

            yield return null;
        }

        /// <summary>Svět kamerou + UI z textury panelu (předvynásobená alfa) → PNG.</summary>
        private static void Compose(GameScene scene, RenderTexture ui, string fileName)
        {
            var worldTarget = new RenderTexture(ui.width, ui.height, 24);
            try
            {
                scene.RenderTo(worldTarget);
                var world = Read(worldTarget);
                var overlay = Read(ui);
                var worldPixels = world.GetPixels32();
                var uiPixels = overlay.GetPixels32();
                bool anyUi = false;
                for (int i = 0; i < worldPixels.Length; i++)
                {
                    var top = uiPixels[i];
                    if (top.a == 0)
                    {
                        continue;
                    }

                    anyUi = true;
                    float keep = 1f - top.a / 255f;
                    var bottom = worldPixels[i];
                    worldPixels[i] = new Color32(
                        (byte)Mathf.Min(255f, top.r + bottom.r * keep),
                        (byte)Mathf.Min(255f, top.g + bottom.g * keep),
                        (byte)Mathf.Min(255f, top.b + bottom.b * keep),
                        255);
                }

                world.SetPixels32(worldPixels);
                world.Apply();
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, fileName), world.EncodeToPNG());
                UnityEngine.Object.Destroy(world);
                UnityEngine.Object.Destroy(overlay);
                Assert.IsTrue(anyUi, "panel UI se do textury vykreslil");
            }
            finally
            {
                worldTarget.Release();
                UnityEngine.Object.Destroy(worldTarget);
            }
        }

        private static Texture2D Read(RenderTexture source)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = source;
            var image = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            return image;
        }
    }
}
