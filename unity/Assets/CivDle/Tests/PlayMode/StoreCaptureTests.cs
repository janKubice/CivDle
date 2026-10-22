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
    /// HUD a panel výzkumu nad ním, PNG v rozlišení obchodu. Kopie jdou do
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

            Assert.IsFalse(rig.Services.CaptureMode && rig.Services.Ui == null, "UI zůstala připojená");
        }
    }
}
