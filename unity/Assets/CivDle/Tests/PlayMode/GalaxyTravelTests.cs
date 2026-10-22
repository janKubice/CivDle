#nullable enable
using System.Collections;
using System.Diagnostics;
using CivDle.App;
using CivDle.Core.Content;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Galaxie ve skutečné hře (F5, docs/unity/04-roadmapa.md): brána, hotová
    /// loď, přistání na kolonii a návrat domů — přes tok hry a znovu načtenou
    /// herní scénu. Kritérium „přepnutí světa do 2 s" se měří bez přeletu
    /// (ten jde přeskočit a měří se jen načtení světa a scény).
    ///
    /// <para>Profil je dočasná složka — test nesahá na savy hráče.</para>
    /// </summary>
    public sealed class GalaxyTravelTests
    {
        /// <summary>Strop na přepnutí světa (načtení snímku, dotikání, nová scéna).</summary>
        private const double SwitchBudgetSeconds = 2.0;

        [UnityTest]
        public IEnumerator AColonyIsFoundedAndTheHomeworldComesBackWithinTwoSeconds()
        {
            var rig = UiRig.Create("civdle-galaxy");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            var services = rig.Services;
            var ui = services.UiContext!;
            services.Flow.ShowMenu(status: null);
            yield return GameFlowTests.WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(12345, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
            yield return GameFlowTests.WaitFor(() => Object.FindAnyObjectByType<GameScene>()?.Hud != null, "hra s HUD");

            var launch = services.Flow.Current!;
            var home = launch.Simulation;
            var session = launch.Session!;
            home.SkipTutorial();

            // Brána stejnou cestou jako ladicí menu; konec kapitoly se zavře.
            Assert.GreaterOrEqual(home.DebugBuildNearCity(home.Content.Buildings.IndexOf("star_gate")), 0);
            session.State.Refresh(home);
            Assert.IsTrue(session.IsOpen, "brána otevřela galaxii");
            yield return GameFlowTests.WaitFor(() => ui.Screens.Top is EndingScreen, "průlet a konec kapitoly");
            ui.Screens.Clear();

            var target = session.DebugReadyShip();
            Assert.IsNotNull(target, "loď k prvnímu světu");
            var sites = session.LandingSites(target!.Id);
            Assert.IsNotEmpty(sites);

            // Přistání: přelet se přeskočí, měří se načtení kolonie a scény.
            services.Flow.Land(session, sites[0].X, sites[0].Y);
            Assert.IsTrue(ui.Screens.Top is WarpScreen, "přistání ukáže přelet");
            var clock = Stopwatch.StartNew();
            ui.Screens.Top!.HandleEscape();
            yield return GameFlowTests.WaitFor(() => SceneOn(services, target.Id), "scéna kolonie");
            UnityEngine.Debug.Log($"CivDle: přistání na {target.Id} za {clock.Elapsed.TotalSeconds:0.00} s");
            Assert.AreEqual(target.Id, session.State.ActiveWorldId);
            Assert.AreNotSame(home, services.Flow.Current!.Simulation, "hraje se kolonie");
            yield return GameFlowTests.Frames(30);

            // Návrat domů krátce po odletu: souhrn + dotikání, žádné dohánění.
            services.Flow.Travel(session, WorldScope.HomeId);
            Assert.IsTrue(ui.Screens.Top is WarpScreen, "krátký odlet jde přes přelet, ne načítání");
            clock.Restart();
            ui.Screens.Top!.HandleEscape();
            yield return GameFlowTests.WaitFor(() => SceneOn(services, WorldScope.HomeId), "scéna Domoviny");
            double seconds = clock.Elapsed.TotalSeconds;
            UnityEngine.Debug.Log($"CivDle: návrat na Domovinu za {seconds:0.00} s");
            Assert.LessOrEqual(seconds, SwitchBudgetSeconds, "přepnutí světa do 2 s");
            Assert.IsTrue(services.Flow.Current!.Simulation.IsGateOpened, "Domovina se vrátila i s bránou");
        }

        /// <summary>
        /// Nová herní scéna s HUD, která hraje simulaci daného světa. Nestačí,
        /// že tok hry už svět přepnul — stará scéna žije, dokud se nová nenačte.
        /// </summary>
        private static bool SceneOn(GameServices services, string worldId)
        {
            if (services.Flow.Current is not { } current || current.Simulation.Content.World.Id != worldId)
            {
                return false;
            }

            foreach (var scene in Object.FindObjectsByType<GameScene>(FindObjectsSortMode.None))
            {
                if (scene.Hud != null && ReferenceEquals(scene.Simulation, current.Simulation))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
