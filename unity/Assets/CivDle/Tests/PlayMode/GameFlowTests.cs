#nullable enable
using System;
using System.Collections;
using System.IO;
using CivDle.App;
using CivDle.Logic.Ui.Hud;
using CivDle.UI;
using CivDle.UI.Screens;
using NUnit.Framework;
using UnityEngine;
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

        /// <summary>Kolik skutečných sekund se nejméně čeká (načítání, dohánění).</summary>
        private const float SecondsBudget = 30f;

        [UnityTest]
        public IEnumerator FromTheMenuToTheFirstAscensionAndBack()
        {
            var rig = UiRig.Create("civdle-flow");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
            var services = rig.Services;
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
            var cinematic = ui.Screens.Top as AscensionCinematic;
            Assert.IsNotNull(cinematic, "Vzestup začne animací");
            yield return Frames(10);
            Assert.AreEqual(0, simulation.AscensionLevel, "město zmizí až pod zábleskem, ne hned po kliknutí");
            cinematic!.Skip(); // kliknutí zkrátí animaci: Vzestup hned
            Assert.AreEqual(1, simulation.AscensionLevel, "proběhl první Vzestup");
            cinematic.Skip();  // a doznění
            Assert.IsInstanceOf<RunSummaryScreen>(ui.Screens.Top, "po Vzestupu bilance běhu");
            ui.Screens.Clear();
            yield return Frames(5);

            // Uložit, do menu, Pokračovat.
            Assert.IsTrue(services.Flow.SaveNow(), "hra se uloží");
            Assert.IsTrue(File.Exists(rig.Paths.MainSavePath));
            services.Flow.QuitToMenu();
            yield return WaitFor(() => ui.Screens.Top is MainMenuScreen, "návrat do menu");
            Assert.IsTrue(services.Flow.HasSave);
            Assert.IsNull(services.Flow.Continue(), "save jde načíst");
            yield return WaitFor(() => Scene()?.Hud != null && services.Flow.Current != null, "pokračování ve hře");
            Assert.AreEqual(1, services.Flow.Current!.Simulation.AscensionLevel, "Vzestup přežil uložení");

            // Nastavení přežije restart: uložit, načíst znovu ze souboru.
            var changed = services.Settings.Current with { ColorCues = !services.Settings.Current.ColorCues };
            services.Settings.Update(changed);
            var reread = new SettingsService(rig.Paths, services.Content);
            Assert.AreEqual(changed.ColorCues, reread.Current.ColorCues, "nastavení se uložilo");
        }

        /// <summary>
        /// Save, který nejde načíst, se odloží vedle dřív, než ho přepíše nová
        /// hra — hráč o rozehrané město nepřijde kvůli chybě, kterou může
        /// opravit příští verze.
        /// </summary>
        [UnityTest]
        public IEnumerator AnUnreadableSaveIsSetAsideNotLost()
        {
            var rig = UiRig.Create("civdle-unreadable");
            return TestRig.Run(UnreadableBody(rig), rig.Cleanup);
        }

        private static IEnumerator UnreadableBody(UiRig rig)
        {
            var services = rig.Services;
            Directory.CreateDirectory(Path.GetDirectoryName(rig.Paths.MainSavePath)!);
            File.WriteAllText(rig.Paths.MainSavePath, "save z verze s chybou v zápisu");

            string? error = services.Flow.Continue();
            Assert.IsNotNull(error, "nečitelný save se nenačte");
            var kept = Directory.GetFiles(Path.GetDirectoryName(rig.Paths.MainSavePath)!, "save.necitelny-*.civdle");
            Assert.AreEqual(1, kept.Length, "save je odložený vedle");
            StringAssert.Contains(Path.GetFileName(kept[0]), error);
            Assert.AreEqual("save z verze s chybou v zápisu", File.ReadAllText(kept[0]));
            yield return null;
        }

        /// <summary>
        /// UI kreslí Noto Sans (docs/unity/02-architektura.md §8) a znaky, které
        /// Noto Sans nemá (★ ✓ ▸ 🔒 → ≥), najde v záložních písmech.
        /// </summary>
        [UnityTest]
        public IEnumerator TheUiSpeaksNotoSans()
        {
            var rig = UiRig.Create("civdle-font");
            return TestRig.Run(FontBody(rig), rig.Cleanup);
        }

        private static IEnumerator FontBody(UiRig rig)
        {
            var ui = rig.Services.UiContext!;
            rig.Services.Flow.ShowMenu(status: null);
            yield return WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
            yield return Frames(3);

            var label = ui.Screens.Top!.Root.Q<Label>();
            Assert.IsNotNull(label, "menu má popisek");
            var font = label!.resolvedStyle.unityFontDefinition.fontAsset;
            Assert.IsNotNull(font, "písmo je FontAsset, ne výchozí");
            Assert.AreEqual("NotoSans-Regular-SDF", font!.name);
            foreach (char symbol in "★✓▸→≥")
            {
                Assert.IsTrue(font.HasCharacter(symbol, searchFallbacks: true, tryAddCharacter: true), $"znak {symbol} se najde");
            }
        }

        /// <summary>
        /// Steam overlay (Shift+Tab) hru pozastaví — idle hra nemá běžet bez
        /// dozoru, zatímco hráč píše kamarádovi. Událost přijde od Steamu;
        /// tady ji pošle test.
        /// </summary>
        [UnityTest]
        public IEnumerator TheSteamOverlayPausesTheGame()
        {
            var rig = UiRig.Create("civdle-overlay");
            return TestRig.Run(OverlayBody(rig), rig.Cleanup);
        }

        private static IEnumerator OverlayBody(UiRig rig)
        {
            var services = rig.Services;
            var ui = services.UiContext!;
            services.Flow.ShowMenu(status: null); // jako hráč: z menu do hry (jinak menu přebije načítání)
            yield return WaitFor(() => ui.Screens.Top is MainMenuScreen, "hlavní menu");
            services.Flow.StartCustom(777, services.Content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
            yield return WaitFor(() => Scene()?.Hud != null, "herní scéna s HUD");
            yield return Frames(3);
            ui.Screens.Clear(); // uvítací okna pryč

            services.NotifyOverlay(true);
            Assert.IsInstanceOf<PauseScreen>(ui.Screens.Top, "overlay otevře pauzu");

            services.NotifyOverlay(true); // druhé otevření pauzu nezdvojí
            ui.Screens.Pop();
            Assert.IsNull(ui.Screens.Top);
        }

        private static GameScene? Scene() => UnityEngine.Object.FindAnyObjectByType<GameScene>();

        internal static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        /// <summary>
        /// Čeká, až podmínka platí — nejméně <see cref="FrameBudget"/> snímků
        /// a zároveň <see cref="SecondsBudget"/> skutečného času. Jen snímky
        /// nestačí: v dávkovém režimu jsou snímky tak krátké, že by načítací
        /// obrazovka (nejméně sekunda) nestihla skončit.
        /// </summary>
        internal static IEnumerator WaitFor(Func<bool> condition, string what)
        {
            float deadline = Time.realtimeSinceStartup + SecondsBudget;
            for (int i = 0; i < FrameBudget || Time.realtimeSinceStartup < deadline; i++)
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

    /// <summary>
    /// Služby hry s UI v dočasném profilu — jako by je složil Boot, ale bez
    /// zápisu kamkoli mimo dočasnou složku. Volitelně kreslí UI do textury
    /// (snímky HUD).
    /// </summary>
    internal sealed class UiRig
    {
        private readonly GameObject _host;
        private readonly string _profile;
        private readonly PanelSettings? _panelCopy;

        private UiRig(GameServices services, ContentPaths paths, GameObject host, string profile, PanelSettings? panelCopy)
        {
            Services = services;
            Paths = paths;
            _host = host;
            _profile = profile;
            _panelCopy = panelCopy;
        }

        public GameServices Services { get; }

        public ContentPaths Paths { get; }

        /// <param name="target">Textura, do které se UI kreslí; <c>null</c> = obrazovka.</param>
        public static UiRig Create(string name, RenderTexture? target = null)
        {
            string profile = Path.Combine(Path.GetTempPath(), $"{name}-{Guid.NewGuid():N}");
            var defaults = ContentPaths.Resolve();
            var paths = new ContentPaths(defaults.DataDirectory, defaults.ModsDirectory, profile, profile);
            var services = GameBootstrap.CreateServices(paths, CommandLine.Parse(Array.Empty<string>()));
            var host = new GameObject("Test UI");
            UnityEngine.Object.DontDestroyOnLoad(host);
#if UNITY_EDITOR
            var panel = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/CivDle/UI/CivDlePanel.asset");
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<UiCatalog>("Assets/CivDle/UI/CivDleUiCatalog.asset");
#else
            PanelSettings? panel = null;
            UiCatalog? catalog = null;
#endif
            Assert.IsNotNull(panel, "panel UI — spusť CivDle ▸ Nastavit projekt");
            Assert.IsNotNull(catalog, "katalog UI — spusť CivDle ▸ Nastavit projekt");
            PanelSettings? copy = null;
            if (target != null)
            {
                copy = UnityEngine.Object.Instantiate(panel!);
                copy.targetTexture = target;
                copy.clearColor = true;
                copy.colorClearValue = new Color(0f, 0f, 0f, 0f);
            }

            services.AttachUi(new UiHost(copy ?? panel!, host.transform, services.Settings), catalog!);
            return new UiRig(services, paths, host, profile, copy);
        }

        /// <summary>Uvolní scény (a počká), pak služby, hostitele UI a dočasný profil.</summary>
        public IEnumerator Cleanup()
        {
            yield return TestRig.UnloadGameScenes();
            Services.Dispose();
            UnityEngine.Object.Destroy(_host);
            if (_panelCopy != null)
            {
                UnityEngine.Object.Destroy(_panelCopy);
            }

            yield return null;
            try
            {
                Directory.Delete(_profile, recursive: true);
            }
            catch (IOException)
            {
                // Dočasná složka; když ji něco ještě drží, smaže ji systém.
            }
        }
    }
}
