#nullable enable
using System;
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.Core.Sim;
using CivDle.Logic.Ui.Hud;
using CivDle.UI;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// „Hotovo" fáze F3 (docs/unity/04-roadmapa.md) jako jeden běh bez MonoGame:
    /// z menu se založí hra s HUD, vyzkoumá se technologie, dojde se
    /// k prvnímu Vzestupu, hra se uloží, z menu se pokračuje a nastavení
    /// přežije „restart" (nové načtení ze souboru).
    ///
    /// <para>Profil je dočasná složka — test nesahá na savy hráče ani na
    /// vývojový profil.</para>
    /// </summary>
    public sealed class GameFlowTests
    {
        private const int FrameBudget = 1200;

        [UnityTest]
        public IEnumerator FromTheMenuToTheFirstAscensionAndBack()
        {
            string profile = Path.Combine(Path.GetTempPath(), $"civdle-flow-{Guid.NewGuid():N}");
            var defaults = ContentPaths.Resolve();
            var paths = new ContentPaths(defaults.DataDirectory, defaults.ModsDirectory, profile, profile);
            var services = GameBootstrap.CreateServices(paths, CommandLine.Parse(Array.Empty<string>()));
            var host = new GameObject("Test UI");
            UnityEngine.Object.DontDestroyOnLoad(host);
            try
            {
#if UNITY_EDITOR
                var panel = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/CivDle/UI/CivDlePanel.asset");
                var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<UiCatalog>("Assets/CivDle/UI/CivDleUiCatalog.asset");
#else
                PanelSettings? panel = null;
                UiCatalog? catalog = null;
#endif
                Assert.IsNotNull(panel, "panel UI — spusť CivDle ▸ Nastavit projekt");
                Assert.IsNotNull(catalog, "katalog UI — spusť CivDle ▸ Nastavit projekt");
                services.AttachUi(new UiHost(panel!, host.transform, services.Settings), catalog!);
                var ui = services.UiContext!;

                // Hlavní menu nad živým městem.
                services.Flow.ShowMenu(status: null);
                yield return WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
                Assert.IsFalse(services.Flow.HasSave, "dočasný profil začíná bez savu");

                // Vlastní svět s pevným seedem → načítání → hra s HUD.
                services.Flow.StartCustom(12345, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
                yield return WaitFor(() => Scene()?.Hud != null, "herní scéna s HUD");
                var scene = Scene()!;
                var simulation = services.Flow.Current!.Simulation;
                Assert.IsNotNull(ui.HudLayer.Q<VisualElement>("hud-root"), "HUD je ve vrstvě HUD");
                long ticks = simulation.TickCount;
                yield return Frames(20);
                Assert.Greater(simulation.TickCount, ticks, "bez obrazovky nad hrou simulace tiká");

                // Výzkum z obrazovky stromu (simulace nad ní stojí).
                simulation.SkipTutorial();
                simulation.DebugFillStorages();
                scene.Hud!.PressScreenButton(HudScreenButton.Tech);
                var tech = ui.Screens.Top as TechScreen;
                Assert.IsNotNull(tech, "výzkum se otevřel");
                long frozen = simulation.TickCount;
                yield return Frames(10);
                Assert.AreEqual(frozen, simulation.TickCount, "panel nad hrou hru zastaví");
                int next = Logic.Ui.Screens.TechText.NextTech(simulation.Content, simulation);
                Assert.GreaterOrEqual(next, 0, "na startu jde něco vyzkoumat");
                Assert.IsTrue(tech!.Graph.TryResearch(next), "výzkum se povedl");
                Assert.IsTrue(simulation.IsTechResearched(next));
                ui.Screens.Pop();

                // První Vzestup: populace na práh, panel, dvě kliknutí, bilance běhu.
                simulation.SetPopulationForTest(simulation.AscensionRequirement());
                scene.Hud.PressScreenButton(HudScreenButton.Ascend);
                var ascension = ui.Screens.Top as AscensionScreen;
                Assert.IsNotNull(ascension, "Vzestup se otevřel");
                ascension!.PressAscend();
                ascension.PressAscend();
                Assert.AreEqual(1, simulation.AscensionLevel, "proběhl první Vzestup");
                Assert.IsInstanceOf<RunSummaryScreen>(ui.Screens.Top, "po Vzestupu bilance běhu");
                ui.Screens.Clear();
                yield return Frames(5);

                // Uložit, do menu, Pokračovat.
                Assert.IsTrue(services.Flow.SaveNow(), "hra se uloží");
                Assert.IsTrue(File.Exists(paths.MainSavePath));
                services.Flow.QuitToMenu();
                yield return WaitFor(() => ui.Screens.Top is MainMenuScreen, "návrat do menu");
                Assert.IsTrue(services.Flow.HasSave);
                Assert.IsNull(services.Flow.Continue(), "save jde načíst");
                yield return WaitFor(() => Scene()?.Hud != null && services.Flow.Current != null, "pokračování ve hře");
                Assert.AreEqual(1, services.Flow.Current!.Simulation.AscensionLevel, "Vzestup přežil uložení");

                // Nastavení přežije restart: uložit, načíst znovu ze souboru.
                var changed = services.Settings.Current with { ColorCues = !services.Settings.Current.ColorCues };
                services.Settings.Update(changed);
                var reread = new SettingsService(paths, services.Content);
                Assert.AreEqual(changed.ColorCues, reread.Current.ColorCues, "nastavení se uložilo");
            }
            finally
            {
                // Scény se vypnou hned (v finally nejde čekat na uvolnění): jinak by
                // ještě jeden LateUpdate kreslil z atlasu, který se právě uvolňuje.
                var empty = SceneManager.CreateScene("Empty after flow test");
                SceneManager.SetActiveScene(empty);
                foreach (string name in new[] { "Game", "Menu" })
                {
                    var loaded = SceneManager.GetSceneByName(name);
                    if (loaded.isLoaded)
                    {
                        foreach (var root in loaded.GetRootGameObjects())
                        {
                            root.SetActive(false);
                        }

                        SceneManager.UnloadSceneAsync(name);
                    }
                }

                services.Dispose();
                UnityEngine.Object.Destroy(host);
                try
                {
                    Directory.Delete(profile, recursive: true);
                }
                catch (IOException)
                {
                    // Dočasná složka; když ji něco ještě drží, smaže ji systém.
                }
            }

            yield return null;
        }

        private static GameScene? Scene() => UnityEngine.Object.FindAnyObjectByType<GameScene>();

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        private static IEnumerator WaitFor(Func<bool> condition, string what)
        {
            for (int i = 0; i < FrameBudget; i++)
            {
                if (condition())
                {
                    yield break;
                }

                yield return null;
            }

            Assert.Fail($"nedočkal jsem se: {what}");
        }
    }
}
