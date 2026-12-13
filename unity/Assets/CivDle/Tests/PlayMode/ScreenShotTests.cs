#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using CivDle.App;
using CivDle.Core.Sim;
using CivDle.UI;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Snímky obrazovek F5 nad rozehranou hrou do
    /// <c>dist/unity/logs/screens-*.png</c> — vizuální kontrola převodu
    /// (test textů neřekne, jestli se karta neusekla nebo graf nekreslí).
    /// Pomalý a jen pro oko, proto se spouští ručně filtrem.
    /// </summary>
    public sealed class ScreenShotTests
    {
        [UnityTest]
        [Explicit("kontrola vzhledu obrazovek F5 — spouští se ručně filtrem")]
        public IEnumerator EveryPortedScreenLooksRight()
        {
            var uiTarget = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            var rig = UiRig.Create("civdle-screenshots", uiTarget);
            return TestRig.Run(Body(rig, uiTarget), () => Cleanup(rig, uiTarget));
        }

        private static IEnumerator Body(UiRig rig, RenderTexture uiTarget)
        {
            var services = rig.Services;
            var ui = services.UiContext!;
            services.Flow.ShowMenu(status: null);
            yield return GameFlowTests.WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(12345, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: true);
            yield return GameFlowTests.WaitFor(() => UnityEngine.Object.FindAnyObjectByType<GameScene>()?.Hud != null, "hra s HUD");
            var scene = UnityEngine.Object.FindAnyObjectByType<GameScene>()!;

            // Město s historií: pár desítek staveb a čtvrthodina simulace,
            // ať mají grafy, sídla a kronika z čeho kreslit.
            var sim = services.Flow.Current!.Simulation;
            sim.SkipTutorial();
            int house = sim.Content.Buildings.IndexOf("house");
            for (int minute = 0; minute < 15; minute++)
            {
                sim.DebugFillStorages();
                for (int i = 0; i < 3; i++)
                {
                    sim.DebugBuildNearCity(house);
                }

                for (int t = 0; t < 60 * Simulation.TicksPerSecond; t++)
                {
                    sim.Tick();
                }
            }

            sim.DebugFillStorages();
            var camera = scene.ViewCamera;
            var shots = new List<(string Name, Func<IUiScreen> Open)>
            {
                ("achievements", () => new AchievementsScreen(ui, sim)),
                ("leaderboards", () => new LeaderboardScreen(ui, sim)),
                ("chronicle", () => new ChronicleScreen(ui)),
                ("chronicle-page", () => new ChroniclePageScreen(ui, sim)),
                ("grandwork", () => new GrandWorkScreen(ui, sim)),
                ("figures", () => new FiguresScreen(ui, sim)),
                ("doctrines", () => new DoctrinesScreen(ui, sim)),
                ("election", () => new ElectionScreen(ui, sim)),
                ("prayer", () => new PrayerScreen(ui, sim, (_, _) => { })),
                ("legacy", () => new LegacyScreen(ui, sim)),
                ("stats", () => new StatsScreen(ui, sim.History)),
                ("settlements", () => new SettlementsScreen(ui, sim, camera)),
                ("settlement-plan", () => new SettlementPlanScreen(ui, sim, sim.Settlements.Count > 0 ? sim.Settlements[0].NameIndex : 0)),
                ("chains", () => new ChainsScreen(ui, sim)),
                ("chains-detail", () =>
                {
                    var chains = new ChainsScreen(ui, sim);
                    chains.ShowResource(sim.Content.Resources.IndexOf("planks") is var planks && planks >= 0 ? planks : 1);
                    return chains;
                }),
                ("frontier", () => new FrontierScreen(ui, sim)),
                ("policies", () => new PoliciesScreen(ui, sim)),
                ("orbit", () => new OrbitScreen(ui, sim)),
                ("timelapse", () =>
                {
                    var timelapse = new TimelapseScreen(ui, sim.Content, sim.History, sim.Terrain, sim.Seed, () => { });
                    timelapse.Seek(sim.History.Count - 1);
                    return timelapse;
                }),
                ("scenarios", () => new ScenariosScreen(ui)),
                ("ngplus", () => new NewGamePlusScreen(ui, sim)),
                ("ending", () => new EndingScreen(ui, sim, replay: false, newGamePlus: () => { })),
                ("ending-stats", () =>
                {
                    var ending = new EndingScreen(ui, sim, replay: false, newGamePlus: () => { });
                    ending.ShowStats();
                    return ending;
                }),
                ("templates", () => new TemplatesScreen(ui, () => { }, _ => { })),
                ("quests", () => new QuestsScreen(ui, sim)),
                ("main-menu", () => new MainMenuScreen(ui)),
                ("slots", () => new SaveSlotsScreen(ui, SaveSlotsScreen.Purpose.NewGame)),
                ("stats-hub", () => new StatsHubScreen(ui)),
                ("settings", () => new SettingsScreen(ui)),
                ("pause", () => new PauseScreen(ui)),
            };

            if (sim.Content.PointsOfInterest.Count > 0)
            {
                shots.Add(("expedition", () => new ExpeditionScreen(ui, sim, new PointOfInterest(sim.CityCenterX + 20, sim.CityCenterY, 0))));
            }

            if (sim.Content.NpcCities.Archetypes.Count > 0)
            {
                shots.Add(("city", () => new CityScreen(ui, sim, camera, new NpcCity(1, sim.CityCenterX + 60, sim.CityCenterY, 0, 0))));
            }

            // Galaxie: brána stejnou cestou jako ladicí menu, pak mapa, loď,
            // přistání, muzeum a přelet.
            var session = services.Flow.Current!.Session;
            if (session != null && sim.DebugBuildNearCity(sim.Content.Buildings.IndexOf("star_gate")) >= 0)
            {
                session.State.Refresh(sim);
                var target = session.DebugReadyShip();
                shots.Add(("galaxy", () => new GalaxyScreen(ui, session)));
                if (target != null)
                {
                    shots.Add(("galaxy-ship", () =>
                    {
                        var galaxy = new GalaxyScreen(ui, session);
                        galaxy.Select(target.Id);
                        return galaxy;
                    }));
                    shots.Add(("landing", () => new LandingScreen(ui, session)));
                    shots.Add(("warp", () =>
                    {
                        var warp = new WarpScreen(ui, target, () => { });
                        warp.Update(1.1f);
                        return warp;
                    }));
                }

                shots.Add(("museum", () => new MuseumScreen(ui)));
            }

            foreach (var (name, open) in shots)
            {
                ui.Screens.Push(open());
                yield return GameFlowTests.Frames(12);
                HudShotTests.Compose(scene, uiTarget, $"screens-{name}.png");
                ui.Screens.Pop();
                yield return GameFlowTests.Frames(2);
            }

            // Animace Vzestupu ve třech chvílích: stoupání, záblesk, nápis.
            // Vzestup se tu neprovede (performAscend jen vrátí true) — jde o obraz.
            var cinematic = new AscensionCinematic(ui, sim, camera, () => true, () => { });
            ui.Screens.Push(cinematic);
            float elapsed = 0f;
            foreach (var (moment, file) in new[] { (1.8f, "ascend-rise"), (2.75f, "ascend-burst"), (4.2f, "ascend-title") })
            {
                while (elapsed < moment)
                {
                    cinematic.Update(0.05f);
                    elapsed += 0.05f;
                }

                yield return GameFlowTests.Frames(2);
                HudShotTests.Compose(scene, uiTarget, $"screens-{file}.png");
            }

            cinematic.Skip();
            yield return GameFlowTests.Frames(2);
        }

        private static IEnumerator Cleanup(UiRig rig, RenderTexture uiTarget)
        {
            yield return rig.Cleanup();
            uiTarget.Release();
            UnityEngine.Object.Destroy(uiTarget);
        }
    }
}
