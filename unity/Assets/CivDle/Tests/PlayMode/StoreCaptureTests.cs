#nullable enable
using System;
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
    /// Focení do obchodu (F7, <c>--capture</c>) na krátké sadě: město z kulisy,
    /// HUD a panel výzkumu nad ním, kolonie Xena bez HUD (<c>--promo</c>), PNG
    /// v rozlišení obchodu. Kopie jdou do
    /// <c>dist/unity/logs/capture-*.png</c> na kontrolu okem; plnou sadu
    /// natočí <c>--capture</c> v hotové hře.
    /// </summary>
    public sealed class StoreCaptureTests
    {
        [UnityTest]
        public IEnumerator AShortSetIsShotWithTheHudAndAPanel()
        {
            var rig = UiRig.Create("civdle-capture");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            string folder = Path.Combine(rig.Paths.ProfileDirectory, "capture");
            var shots = new[]
            {
                new StoreShot("city", ShotSubject.City, Minutes: 2, Zoom: 3.2f, Seed: 20260728),
                new StoreShot("tech", ShotSubject.Tech, Minutes: 1, Zoom: 3.0f, Seed: 991),
                new StoreShot("night", ShotSubject.Night, Minutes: 2, Zoom: 3.2f, Seed: 20260728),

                // Propagační záběr: kolonie jiného světa ve fotorežimu (bez HUD).
                new StoreShot("xeno", ShotSubject.City, Minutes: 2, Zoom: 3.2f, Seed: 11, World: "xeno", Hud: false),
            };

            int code = -1;
            yield return StoreCapture.Run(rig.Services, folder, shots, result => code = result);

            Assert.AreEqual(0, code, "všechny snímky");
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            Directory.CreateDirectory(logs);
            foreach (var shot in shots)
            {
                string path = Path.Combine(folder, shot.FileName + ".png");
                Assert.IsTrue(File.Exists(path), shot.FileName);
                var image = new Texture2D(2, 2);
                try
                {
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(path)));
                    Assert.AreEqual(StoreShots.Width, image.width);
                    Assert.AreEqual(StoreShots.Height, image.height);
                }
                finally
                {
                    UnityEngine.Object.Destroy(image);
                }

                File.Copy(path, Path.Combine(logs, $"capture-{shot.FileName}.png"), overwrite: true);
            }

            // Záběr po panelu výzkumu: UI se kreslí do vyčištěné textury, takže
            // uprostřed je město, ne tmavé pozadí panelu z minulého záběru.
            var night = new Texture2D(2, 2);
            try
            {
                night.LoadImage(File.ReadAllBytes(Path.Combine(folder, "night.png")));
                float brightness = 0f;
                int samples = 0;
                for (int y = night.height / 3; y < night.height * 2 / 3; y += 7)
                {
                    for (int x = night.width / 3; x < night.width * 2 / 3; x += 7)
                    {
                        var pixel = night.GetPixel(x, y);
                        brightness += pixel.r + pixel.g + pixel.b;
                        samples++;
                    }
                }

                Assert.Greater(brightness / samples, 0.35f, "uprostřed nočního záběru je město, ne panel z minula");
            }
            finally
            {
                UnityEngine.Object.Destroy(night);
            }

            Assert.IsFalse(rig.Services.CaptureMode && rig.Services.Ui == null, "UI zůstala připojená");
        }

        [UnityTest]
        public IEnumerator CapsulesHaveTheExactSizeAndDarkenedEdges()
        {
            var rig = UiRig.Create("civdle-capsules");
            return TestRig.Run(CapsuleBody(rig), rig.Cleanup);
        }

        private static IEnumerator CapsuleBody(UiRig rig)
        {
            string folder = Path.Combine(rig.Paths.ProfileDirectory, "capsules");
            var city = CityFixture.Grow(rig.Services.Content, 20260728, minutes: 1);
            var specs = new[] { new CapsuleSpec("small", 462, 174), new CapsuleSpec("tall", 600, 900) };
            int code = -1;
            yield return CapsuleCapture.Run(rig.Services, folder, city, specs, result => code = result);

            Assert.AreEqual(0, code);
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            foreach (var spec in specs)
            {
                string path = Path.Combine(folder, spec.FileName + ".png");
                var image = new Texture2D(2, 2);
                try
                {
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(path)), spec.FileName);
                    Assert.AreEqual(spec.Width, image.width);
                    Assert.AreEqual(spec.Height, image.height);

                    // Okraje jsou ztmavené: horní řádek tmavší než střed (v průměru).
                    Assert.Less(RowBrightness(image, image.height - 1), RowBrightness(image, image.height / 2));
                }
                finally
                {
                    UnityEngine.Object.Destroy(image);
                }

                File.Copy(path, Path.Combine(logs, $"capsule-{spec.FileName}.png"), overwrite: true);
            }
        }

        private static float RowBrightness(Texture2D image, int y)
        {
            float sum = 0f;
            for (int x = 0; x < image.width; x++)
            {
                var pixel = image.GetPixel(x, y);
                sum += pixel.r + pixel.g + pixel.b;
            }

            return sum / image.width;
        }
    }
}
