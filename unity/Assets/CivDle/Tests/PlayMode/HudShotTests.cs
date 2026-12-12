#nullable enable
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Snímek hry i s HUD do <c>dist/unity/logs/playmode-hud-*.png</c> — vizuální
    /// kontrola rozvržení HUD (testy textů neřeknou, jestli panel neleží přes
    /// jiný). Svět se vyrenderuje kamerou, UI do vlastní textury panelu
    /// a obojí se složí na CPU. Kromě snímku test ověří, že se hlavní panely
    /// HUD nepřekrývají.
    /// </summary>
    public sealed class HudShotTests
    {
        /// <summary>Běžný monitor: 1080p, měřítko UI 1.</summary>
        [UnityTest]
        public IEnumerator TheHudLaysOutAtFullHd() => Shot(1920, 1080, "playmode-hud-1080.png");

        /// <summary>Nízké okno: pod 1000 px se UI zmenší (GameSettings.ScreenFit) a pravý sloupec se musí přeskládat.</summary>
        [UnityTest]
        public IEnumerator TheHudLaysOutInALowWindow() => Shot(1600, 900, "playmode-hud-900.png");

        /// <summary>
        /// Notebook 1366×768 a okno 1280×720: tady odbočky dřív ležely přes
        /// spodní lištu nástrojů a kliky na Silnice chytal jejich panel.
        /// </summary>
        [UnityTest]
        public IEnumerator TheHudLaysOutOnALaptop() => Shot(1366, 768, "playmode-hud-768.png");

        [UnityTest]
        public IEnumerator TheHudLaysOutAt720p() => Shot(1280, 720, "playmode-hud-720.png");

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

            // Víc budov odemkne silnice a další nástroje — lišta má plnou šířku.
            for (int i = 0; i < 8; i++)
            {
                simulation.DebugBuildNearCity(house);
            }

            simulation.DebugCompleteConstruction();
            yield return GameFlowTests.Frames(30);
            scene.Hud!.SetBuildMenuOpen(true);
            scene.Hud.Toasts.Add("Zpráva pro kontrolu rozvržení", Logic.Ui.UiPalette.Good);
            yield return GameFlowTests.Frames(90);
            Compose(scene, uiTarget, fileName);

            // Odbočky (pravý sloupec) nesmí ležet přes lištu nástrojů, minimapu,
            // stav světa, katalog budov ani zprávy — v nízkém okně to dřív dělaly.
            var root = services.Ui!.Root;
            foreach (var other in new[] { "tool-bar", "minimap", "right-top", "build-menu", "toasts", "objectives", "clock", "home-button" })
            {
                AssertApart(root, "screen-buttons", other);
            }

            AssertApart(root, "build-menu", "objectives");
            AssertApart(root, "tool-bar", "minimap");
            AssertApart(root, "toasts", "minimap");
            AssertApart(root, "toasts", "clock");
            AssertApart(root, "clock", "minimap");
            AssertApart(root, "home-button", "minimap");
            AssertApart(root, "home-button", "tool-bar");
            AssertApart(root, "resources", "right-top");

            // Nastavení otevřené ve hře: panel musí krýt, co je pod ním, a popisky
            // řádků se nesmí lézt pod ovládání.
            scene.Hud.SetBuildMenuOpen(false);
            services.UiContext!.Screens.Push(new SettingsScreen(services.UiContext));
            yield return GameFlowTests.Frames(30);
            Compose(scene, uiTarget, fileName.Replace("hud", "settings"));
        }

        /// <summary>Dva viditelné panely HUD se nesmí překrývat.</summary>
        private static void AssertApart(VisualElement root, string first, string second)
        {
            var a = root.Q<VisualElement>(first);
            var b = root.Q<VisualElement>(second);
            if (a == null || b == null || !Shown(a) || !Shown(b))
            {
                return;
            }

            Assert.IsFalse(a.worldBound.Overlaps(b.worldBound),
                $"{first} {a.worldBound} leží přes {second} {b.worldBound} (okno {Screen.width}×{Screen.height})");
        }

        private static bool Shown(VisualElement element)
        {
            for (var e = element; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden)
                {
                    return false;
                }
            }

            var bound = element.worldBound;
            return bound.width > 1f && bound.height > 1f && !float.IsNaN(bound.width);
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
