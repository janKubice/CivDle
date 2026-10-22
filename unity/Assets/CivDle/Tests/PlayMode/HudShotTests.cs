#nullable enable
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Snímek hry i s HUD do <c>dist/unity/logs/playmode-hud-*.png</c> — vizuální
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
            var uiTarget = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            var rig = UiRig.Create("civdle-hudshot", uiTarget);
            return TestRig.Run(Body(rig, uiTarget, fileName), () => Cleanup(rig, uiTarget));
        }

        private static IEnumerator Body(UiRig rig, RenderTexture uiTarget, string fileName)
        {
            var services = rig.Services;
            var ui = services.UiContext!;

            // Načítací obrazovku tiká scéna, ze které se odchází — hra se zakládá z menu.
            services.Flow.ShowMenu(status: null);
            yield return GameFlowTests.WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(12345, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
            yield return GameFlowTests.WaitFor(() => Object.FindAnyObjectByType<GameScene>()?.Hud != null, "hra s HUD");
            var scene = Object.FindAnyObjectByType<GameScene>()!;

            // Kus hraní: průvodce doběhne, otevře se katalog budov, chvíli se tiká.
            var simulation = services.Flow.Current!.Simulation;
            simulation.SkipTutorial();
            simulation.DebugFillStorages();
            int house = simulation.Content.Buildings.IndexOf("house");
            for (int i = 0; i < 6; i++)
            {
                simulation.DebugBuildNearCity(house);
            }

            scene.Hud!.SetBuildMenuOpen(true);
            scene.Hud.Toasts.Add("Zpráva pro kontrolu rozvržení", Logic.Ui.UiPalette.Good);
            yield return GameFlowTests.Frames(90);
            Compose(scene, uiTarget, fileName);
        }

        private static IEnumerator Cleanup(UiRig rig, RenderTexture uiTarget)
        {
            yield return rig.Cleanup();
            uiTarget.Release();
            Object.Destroy(uiTarget);
        }

        /// <summary>Svět kamerou + UI z textury panelu (předvynásobená alfa) → PNG.</summary>
        internal static void Compose(GameScene scene, RenderTexture ui, string fileName)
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
                Object.Destroy(world);
                Object.Destroy(overlay);
                Assert.IsTrue(anyUi, "panel UI se do textury vykreslil");
            }
            finally
            {
                worldTarget.Release();
                Object.Destroy(worldTarget);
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
