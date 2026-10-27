#nullable enable
using System.Collections;
using System.IO;
using System.Linq;
using CivDle.App;
using CivDle.Art.Capture;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Trailer (F7, <c>--trailer</c>) na malé předvolbě: přehlídka spritů
    /// s napočítanými čísly a přelet nad městečkem s titulkem jako sekvence
    /// PNG. Prostřední snímky jdou do <c>dist/unity/logs/trailer-*.png</c>.
    /// </summary>
    public sealed class TrailerRunTests
    {
        [UnityTest]
        public IEnumerator TheParadeAndAFlyoverAreShot()
        {
            var rig = UiRig.Create("civdle-trailer");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            string folder = Path.Combine(rig.Paths.ProfileDirectory, "trailer");
            var preset = new TrailerPreset(640, 360, Cities: 1, FrameStep: 6);
            int code = -1;
            yield return TrailerRun.Run(rig.Services, folder, preset, result => code = result);

            Assert.AreEqual(0, code);
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            foreach (string shot in new[] { "01-prehlidka", "02-mesto" })
            {
                var frames = Directory.GetFiles(Path.Combine(folder, shot), "frame-*.png").OrderBy(name => name).ToArray();
                Assert.Greater(frames.Length, 50, shot);
                string middle = frames[frames.Length * 2 / 3];
                var image = new Texture2D(2, 2);
                try
                {
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(middle)));
                    Assert.AreEqual(preset.Width, image.width);
                    Assert.AreEqual(preset.Height, image.height);
                }
                finally
                {
                    Object.Destroy(image);
                }

                File.Copy(middle, Path.Combine(logs, $"trailer-{shot}.png"), overwrite: true);
            }
        }
    }
}
