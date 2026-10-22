#nullable enable
using System.Collections;
using System.IO;
using CivDle.Logic.Capture;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Stránka kroniky jako obrázek (F7): půdorys z časosběru a věty kroniky
    /// v PNG 1200×1500 ve složce sdílení dočasného profilu. Kopie jde do
    /// <c>dist/unity/logs/chronicle-page.png</c> na kontrolu okem.
    /// </summary>
    public sealed class ChroniclePageImageTests
    {
        [UnityTest]
        public IEnumerator TheChronicleBecomesAPicture()
        {
            var rig = UiRig.Create("civdle-chronicle");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            var ui = rig.Services.UiContext!;
            // Časosběr pokrývá okolí počátku mapy (tam hra začíná); kulisa
            // pro fotky stojí jinde, proto vlastní městečko u počátku.
            var content = rig.Services.Content;
            var city = new Core.Sim.Simulation(content, new Core.World.UniformTerrain(content.Biomes.IndexOf("grassland")));
            city.SkipTutorial();
            int house = content.Buildings.IndexOf("house");
            for (int y = 0; y < 24; y += 3)
            {
                for (int x = 0; x < 30; x += 3)
                {
                    city.TryPlaceBuildingFree(house, x, y);
                }
            }

            for (int i = 0; i < Core.Sim.Simulation.TicksPerSecond * 120; i++)
            {
                city.Tick();
            }

            Assert.Greater(city.History.Count, 0, "časosběr má snímky");
            Assert.IsTrue(ChroniclePageLayout.TryBounds(city.History.CellsAt(city.History.Count - 1), out _, out _, out _, out _), "zástavba v časosběru");
            var screen = new ChroniclePageScreen(ui, city);
            ui.Screens.Push(screen);
            yield return null;

            screen.SavePage();
            yield return GameFlowTests.WaitFor(() => screen.LastSaved != null, "stránka se uložila");

            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            File.Copy(screen.LastSaved!, Path.Combine(logs, "chronicle-page.png"), overwrite: true);
            var image = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(image.LoadImage(File.ReadAllBytes(screen.LastSaved!)));
                Assert.AreEqual(ChroniclePageLayout.Width, image.width);
                Assert.AreEqual(ChroniclePageLayout.Height, image.height);

                // V ploše plánu je město: aspoň pár pixelů se liší od pozadí plánu.
                var background = new Color32(ChroniclePageLayout.PlanBackground.R, ChroniclePageLayout.PlanBackground.G, ChroniclePageLayout.PlanBackground.B, 255);
                int planCenter = ChroniclePageLayout.Height - (ChroniclePageLayout.PlanTop + ChroniclePageLayout.PlanHeight / 2);
                int different = 0;
                for (int x = ChroniclePageLayout.Padding; x < ChroniclePageLayout.Width - ChroniclePageLayout.Padding; x += 3)
                {
                    var pixel = (Color32)image.GetPixel(x, planCenter);
                    different += System.Math.Abs(pixel.r - background.r) + System.Math.Abs(pixel.g - background.g) > 30 ? 1 : 0;
                }

                Assert.Greater(different, 10, "půdorys města");
            }
            finally
            {
                Object.Destroy(image);
            }
        }
    }
}
