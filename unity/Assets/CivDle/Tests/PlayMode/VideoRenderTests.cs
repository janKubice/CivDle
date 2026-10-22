#nullable enable
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.Logic.Capture;
using CivDle.UI.Capture;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Video (F7, F9): natočená jízda kamery se vyrenderuje po snímcích nad
    /// kopií světa — sekvence PNG v rozlišení z nastavení, hráčova hra se
    /// mezitím neposune ani o tik.
    /// </summary>
    public sealed class VideoRenderTests
    {
        [UnityTest]
        public IEnumerator ATakeIsRenderedFrameByFrameOverACopyOfTheWorld()
        {
            var rig = UiRig.Create("civdle-video");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            var services = rig.Services;
            var ui = services.UiContext!;
            services.Flow.ShowMenu(status: null);
            yield return GameFlowTests.WaitFor(() => ui.Screens.Top is CivDle.UI.Screens.MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(777, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
            yield return GameFlowTests.WaitFor(() => Object.FindAnyObjectByType<GameScene>()?.Hud != null, "hra s HUD");
            var scene = Object.FindAnyObjectByType<GameScene>()!;
            ui.Screens.Clear(); // úvodní okna by hru zastavila

            scene.ToggleTakeRecording();
            Assert.IsTrue(scene.IsRecordingTake);
            Assert.IsTrue(scene.PhotoMode, "do videa HUD nepatří");

            // Kamera jede doprava zhruba tři čtvrtě sekundy herního času.
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < 0.75f)
            {
                var camera = scene.ViewCamera;
                camera.Position += new System.Numerics.Vector2(4f, 0f);
                yield return null;
            }

            var live = scene.Simulation!;
            scene.ToggleTakeRecording();
            Assert.IsFalse(scene.IsRecordingTake);
            Assert.IsTrue(ui.Screens.Top is VideoRenderScreen, "render běží s průběhem");
            long ticksBefore = live.TickCount;

            yield return GameFlowTests.WaitFor(() => scene.LastVideo != null, "render doběhl");
            Assert.AreEqual(ticksBefore, live.TickCount, "hráčova hra se renderem neposunula");

            var frames = Directory.GetFiles(scene.LastVideo!, "frame-*.png");
            Assert.Greater(frames.Length, 10, "sekvence snímků");
            Assert.IsTrue(File.Exists(Path.Combine(scene.LastVideo!, "frame-000000.png")));

            var settings = services.Settings.Current;
            var options = ShareCardOptions.For(settings.CaptureResolution, withStrip: false, fullDetail: true);
            var image = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(image.LoadImage(File.ReadAllBytes(frames[frames.Length / 2])));
                Assert.AreEqual(options.Width, image.width);
                Assert.AreEqual(options.Height, image.height);
            }
            finally
            {
                Object.Destroy(image);
            }

            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            File.Copy(frames[frames.Length / 2], Path.Combine(logs, "video-frame.png"), overwrite: true);
        }
    }
}
