#nullable enable
using System.Collections;
using CivDle.App;
using CivDle.Core.Sim;
using CivDle.Logic.Ui.Hud;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Nástroj silnic ve skutečné hře, tak jak ho používá hráč: tlačítko
    /// v liště, stisk myši nad zemí na obrazovce, tažení, puštění — a silnice
    /// musí stát. Logiku tažení testuje jádro (<c>RoadPathTests</c>); tohle
    /// hlídá cestu od myši přes UI a herní scénu až do simulace (hráči
    /// „nic nedělalo").
    /// </summary>
    public sealed class RoadToolTests
    {
        private const int Length = 6;

        [UnityTest]
        public IEnumerator DraggingTheRoadToolBuildsARoad()
        {
            // Hra v testu nemá fokus a myš je zařízení „jen v popředí": bez
            // tohohle Input System její události zahodí (ovladač ne).
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var editorBehavior = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

            var rig = UiRig.Create("civdle-roads");
            var mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            return TestRig.Run(Body(rig, mouse), () => Cleanup(rig, mouse, background, editorBehavior));
        }

        private static IEnumerator Cleanup(
            UiRig rig, Mouse mouse, InputSettings.BackgroundBehavior background, InputSettings.EditorInputBehaviorInPlayMode editorBehavior)
        {
            InputSystem.RemoveDevice(mouse);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
            return rig.Cleanup();
        }

        private static IEnumerator Body(UiRig rig, Mouse mouse)
        {
            var services = rig.Services;
            var ui = services.UiContext!;
            services.Flow.ShowMenu(status: null);
            yield return GameFlowTests.WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(12345, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
            yield return GameFlowTests.WaitFor(() => Object.FindAnyObjectByType<GameScene>()?.Tools != null, "hra s nástroji");
            var scene = Object.FindAnyObjectByType<GameScene>()!;
            var sim = services.Flow.Current!.Simulation;
            sim.SkipTutorial();

            // Silnice se odemknou s osmi budovami.
            int house = sim.Content.Buildings.IndexOf("house");
            for (int i = 0; i < 12; i++)
            {
                sim.DebugFillStorages();
                sim.DebugBuildNearCity(house);
            }

            sim.DebugCompleteConstruction();
            Assert.IsTrue(sim.IsFeatureUnlocked("roads"), "silnice jsou odemčené");

            // Klik do mapy ukončí úvodní nálet kamery; pak pár snímků na překreslení lišty.
            var center = new System.Numerics.Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            yield return Step(services, mouse, center, pressed: true);
            yield return Step(services, mouse, center, pressed: false);
            for (int i = 0; i < 20; i++)
            {
                yield return null;
            }

            // Tlačítko Silnice v liště — tak jak na něj klikne hráč.
            var bar = services.Ui!.Root.Q<VisualElement>("tool-bar");
            int index = HudButtons.ToolButtons(sim.Content, sim).IndexOf(HudToolButton.Road);
            Assert.GreaterOrEqual(index, 0, "lišta nabízí silnice");
            Assert.Greater(bar.childCount, index, "tlačítko silnic je v liště");
            var roadButton = bar[index];
            var buttonOnScreen = PanelToScreen(services.Ui.Root.panel, roadButton.worldBound.center);
            // V nízkém okně ležely přes lištu odbočky (pravý sloupec) a klik chytaly ony.
            var picked = services.Ui.Root.panel.Pick(roadButton.worldBound.center);
            Assert.IsTrue(picked == roadButton || roadButton.Contains(picked),
                $"nad tlačítkem silnic neleží jiný panel (leží tam {picked?.name} [{string.Join(",", picked?.GetClasses() ?? new string[0])}])");

            // Klik na prvek pod kurzorem (cesta tlačítka A ovladače) — virtuální myš
            // UI Toolkit v dávkovém testu nedoručí, výběr prvku je ale tentýž.
            Assert.IsTrue(services.Ui.SubmitAt(buttonOnScreen), "pod kurzorem je tlačítko, které jde stisknout");
            yield return null;
            Assert.IsTrue(scene.Tools!.RoadToolActive, $"tlačítko v liště ({buttonOnScreen}) zapne silnice");
            for (int i = 0; i < 5; i++)
            {
                yield return null;
            }

            // Ulice na zemi, kterou je vidět a nad kterou neleží žádný panel.
            var camera = scene.ViewCamera;
            Assert.IsTrue(FindVisibleRun(services, camera, sim, out int startX, out int startY), "na obrazovce je volná zem na ulici");
            int before = sim.RoadTiles.Count;

            var from = TileCenter(camera, startX, startY);
            yield return Step(services, mouse, from, pressed: false);
            Assert.IsTrue(scene.Tools.RoadGhostActive, "nad zemí je vidět náhled silnice");
            yield return Step(services, mouse, from, pressed: true);
            for (int i = 1; i < Length; i++)
            {
                yield return Step(services, mouse, TileCenter(camera, startX + i, startY), pressed: true);
            }

            Assert.GreaterOrEqual(scene.Tools.RoadGhostPath.Count, Length, "tažením vzniká celá ulice");
            Assert.GreaterOrEqual(scene.Tools.RoadGhostBuildable, Length, "celá ulice jde postavit (zelená)");
            yield return Step(services, mouse, TileCenter(camera, startX + Length - 1, startY), pressed: false);
            yield return null;

            Assert.GreaterOrEqual(sim.RoadTiles.Count - before, Length, "po puštění myši stojí celá ulice");
            for (int i = 0; i < Length; i++)
            {
                Assert.IsTrue(sim.IsRoad(startX + i, startY), $"silnice na ({startX + i}, {startY})");
            }
        }

        /// <summary>Pohne myší (a stiskne/pustí levé), nechá Input System zpracovat událost a pak jeden snímek hry.</summary>
        private static IEnumerator Step(GameServices services, Mouse mouse, System.Numerics.Vector2 topLeft, bool pressed)
        {
            var state = new MouseState { position = new Vector2(topLeft.X, Screen.height - topLeft.Y) };
            if (pressed)
            {
                state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
            }

            InputSystem.QueueStateEvent(mouse, state);
            yield return null;
            services.Input.Update(Screen.height, 0.016f);
            yield return null;
        }

        private static System.Numerics.Vector2 TileCenter(Logic.Scene.Camera2D camera, int x, int y) =>
            camera.WorldToScreen(new System.Numerics.Vector2(x * 16f + 8f, y * 16f + 8f));

        /// <summary>Bod panelu UI → bod obrazovky (Y dolů), inverze <c>RuntimePanelUtils.ScreenToPanel</c>.</summary>
        private static System.Numerics.Vector2 PanelToScreen(IPanel panel, Vector2 point)
        {
            var origin = RuntimePanelUtils.ScreenToPanel(panel, Vector2.zero);
            var unit = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(100f, 100f)) - origin;
            return new System.Numerics.Vector2((point.x - origin.x) * 100f / unit.x, (point.y - origin.y) * 100f / unit.y);
        }

        /// <summary>Řada volných dlaždic souše na obrazovce, nad kterou neleží panel UI.</summary>
        private static bool FindVisibleRun(GameServices services, Logic.Scene.Camera2D camera, Simulation sim, out int startX, out int startY)
        {
            for (float sy = 0.12f; sy <= 0.88f; sy += 0.02f)
            {
                for (float sx = 0.05f; sx <= 0.85f; sx += 0.02f)
                {
                    var world = camera.ScreenToWorld(new System.Numerics.Vector2(Screen.width * sx, Screen.height * sy));
                    int x = (int)System.MathF.Floor(world.X / 16f);
                    int y = (int)System.MathF.Floor(world.Y / 16f);
                    bool free = true;
                    for (int i = 0; i < Length && free; i++)
                    {
                        var point = TileCenter(camera, x + i, y);
                        free = sim.CanBuildRoad(x + i, y) == PlacementResult.Ok
                            && point.X > 0 && point.X < Screen.width && point.Y > 0 && point.Y < Screen.height
                            && !services.Ui!.IsPointerOverUi(point);
                    }

                    if (free)
                    {
                        startX = x;
                        startY = y;
                        return true;
                    }
                }
            }

            startX = startY = 0;
            return false;
        }
    }
}
