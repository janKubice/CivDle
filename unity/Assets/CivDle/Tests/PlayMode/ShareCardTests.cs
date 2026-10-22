#nullable enable
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.Logic.Capture;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Sdílecí karta (F7, F12): svět v rozlišení z nastavení a pod ním proužek
    /// se zlatou linkou a texty — složený do PNG v dočasném profilu (savy
    /// hráče test nevidí). Kopie jde do <c>dist/unity/logs/share-card.png</c>
    /// na kontrolu okem.
    /// </summary>
    public sealed class ShareCardTests
    {
        [UnityTest]
        public IEnumerator TheCardShowsTheCityAndItsStrip()
        {
            var rig = UiRig.Create("civdle-share");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            var services = rig.Services;
            services.Flow.ShowMenu(status: null);
            yield return GameFlowTests.WaitFor(() => services.UiContext!.Screens.Top is CivDle.UI.Screens.MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(4242, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
            yield return GameFlowTests.WaitFor(() => Object.FindAnyObjectByType<GameScene>()?.Hud != null, "hra s HUD");
            var scene = Object.FindAnyObjectByType<GameScene>()!;
            yield return GameFlowTests.Frames(10);

            yield return scene.SaveShareCard(fullDetail: true);
            string? path = scene.LastShareCard;
            Assert.IsNotNull(path, "karta se uložila");
            StringAssert.StartsWith(Path.GetFullPath(services.Saves.ShareDirectory), Path.GetFullPath(path!));

            var settings = services.Settings.Current;
            var options = ShareCardOptions.For(settings.CaptureResolution, settings.CaptureStrip, fullDetail: true);
            var image = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(image.LoadImage(File.ReadAllBytes(path!)));
                Assert.AreEqual(options.Width, image.width);
                Assert.AreEqual(options.Height, image.height);

                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
                Directory.CreateDirectory(folder);
                File.Copy(path!, Path.Combine(folder, "share-card.png"), overwrite: true);

                // Zlatá linka na horní hraně proužku a světlý text v něm.
                int strip = options.StripHeight;
                Assert.Greater(strip, 0);
                int gold = 0;
                for (int y = strip - 8; y <= strip + 2; y++)
                {
                    for (int x = 0; x < image.width; x += 7)
                    {
                        var pixel = (Color32)image.GetPixel(x, y);
                        gold += pixel.r > 200 && pixel.g > 170 && pixel.b < 190 ? 1 : 0;
                    }
                }

                Assert.Greater(gold, image.width / 7 / 2, "zlatá linka přes celou šířku");

                int bright = 0;
                for (int y = 4; y < strip - 10; y++)
                {
                    for (int x = 0; x < image.width / 2; x += 2)
                    {
                        var pixel = (Color32)image.GetPixel(x, y);
                        bright += pixel.r > 150 && pixel.g > 150 ? 1 : 0;
                    }
                }

                Assert.Greater(bright, 50, "jméno a čísla v proužku");

                // Nad proužkem je svět, ne prázdné pozadí.
                var a = (Color32)image.GetPixel(image.width / 3, image.height * 2 / 3);
                var b = (Color32)image.GetPixel(image.width * 2 / 3, image.height / 2);
                Assert.IsFalse(a.Equals(FrameImage.Background) && b.Equals(FrameImage.Background), "scéna se vykreslila");
            }
            finally
            {
                Object.Destroy(image);
            }
        }
    }
}
