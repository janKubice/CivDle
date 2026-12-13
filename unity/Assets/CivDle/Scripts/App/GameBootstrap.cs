#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Save;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Kompoziční kořen hry (scéna <c>Boot</c>) — obdoba <c>Program.cs</c>
    /// a <c>CivDleGame</c> z MonoGame verze.
    ///
    /// <para>Složí služby (<see cref="GameServices"/>), panel UI a tok hry
    /// (<see cref="GameFlow"/>) a otevře hlavní menu. Herní logika tu není:
    /// kořen jen skládá závislosti (DI bez singletonů, CLAUDE.md). Přežívá
    /// výměny scén (<c>DontDestroyOnLoad</c>), protože služby žijí celou hru.</para>
    ///
    /// <para>Přepínače vývoje a testů (<c>--load</c>, <c>--new-game</c>,
    /// <c>--shot</c>) jdou rovnou do hry bez menu; bez nich hlavní save,
    /// nebo nová hra.</para>
    /// </summary>
    [DefaultExecutionOrder(-1000)] // vstup a UI se obnoví dřív, než se na ně zeptá scéna
    public sealed class GameBootstrap : MonoBehaviour
    {
        /// <summary>Panel UI Toolkit (asset z <c>Assets/CivDle/UI</c>, přiřadí ho nastavení projektu).</summary>
        [SerializeField]
        private PanelSettings? _panelSettings;

        /// <summary>Katalog UXML šablon (přiřadí ho nastavení projektu).</summary>
        [SerializeField]
        private CivDle.UI.UiCatalog? _uiCatalog;

        private GameServices? _services;

        /// <summary>Steam, když běží (obálka nad lokální platformou); pumpuje se každý snímek.</summary>
        private Platform.SteamPlatformServices? _steam;

        private void Start()
        {
            var commandLine = CommandLine.Parse(Environment.GetCommandLineArgs());
            var paths = ContentPaths.Resolve();

            if (commandLine.SmokeBoot)
            {
                int exitCode = SmokeBoot.Run(paths, commandLine.SmokeReport);
                Quit(exitCode);
                return;
            }

            if (commandLine.CapturePath is { } capture)
            {
                RunTool(paths.ForTool("capture"), commandLine, (services, done) =>
                    StoreCapture.Run(services, Path.GetFullPath(capture), StoreCapture.SetFor(commandLine), done));
                return;
            }

            if (commandLine.TrailerPath is { } trailer)
            {
                var preset = commandLine.TrailerPreview ? Art.Capture.TrailerPreset.Preview : Art.Capture.TrailerPreset.Full;
                RunTool(paths.ForTool("trailer"), commandLine, (services, done) =>
                    TrailerRun.Run(services, Path.GetFullPath(trailer), preset, done));
                return;
            }

            if (commandLine.ShortsPath is { } shorts)
            {
                RunTool(paths.ForTool("shorts"), commandLine, (services, done) =>
                    ShortsRun.Run(services, Path.GetFullPath(shorts), commandLine.CinematicShots, done));
                return;
            }

            if (commandLine.CinematicPath is { } cinematic)
            {
                RunTool(paths.ForTool("cinematic"), commandLine, (services, done) =>
                    CinematicRun.Run(services, Path.GetFullPath(cinematic), commandLine.TrailerPreview, commandLine.CinematicShots, done));
                return;
            }

            if (commandLine.Smoke)
            {
                RunTool(paths.ForTool("smoke"), commandLine, (services, done) =>
                    SmokeRun.Run(services, commandLine.SmokeRunReport, done));
                return;
            }

            if (commandLine.Perf)
            {
                RunTool(paths.ForTool("perf"), commandLine, (services, done) =>
                    PerfRun.Run(services, commandLine.PerfReport, done));
                return;
            }

            if (commandLine.CapsulesPath is { } capsules)
            {
                RunTool(paths.ForTool("capsules"), commandLine, (services, done) =>
                    CapsuleCapture.Run(services, Path.GetFullPath(capsules), commandLine.CaptureSecond, done));
                return;
            }

            // Steam napřed: obsah potřebuje vědět, které mody má hráč odebrané
            // z Workshopu. V dávkovém režimu (testy, CI) a automatických bězích
            // se nezapíná — hráčův Steam by ukazoval „hraje CivDle" a overlay by
            // mohl vyskočit do snímků.
            // Demo aplikace na Steamworks nemá achievementy, statistiky ani
            // žebříčky (v demu jsou zamčené) — do Steamu se z dema neposílají.
            _steam = commandLine.IsAutomated || Application.isBatchMode
                ? null
                : Platform.SteamPlatformServices.TryCreate(GameServices.CreateLocalPlatform(paths), stats: !Edition.IsDemo);

            try
            {
                _services = CreateServices(paths, commandLine, _steam);
            }
            catch (Exception error)
            {
                // Obsah se nenačetl: bez něj nejde ani lokalizace, ani UI obrazovek —
                // crash.log a Player.log jako MonoGame verze (StartupDiagnosis přijde s F8).
                Debug.LogException(error);
                WriteCrashLog(paths, error);
                return;
            }

            if (_steam != null)
            {
                // Co hráč odemkl mimo Steam, uvidí i ve Steamu.
                _steam.CatchUp(_services.Profile.Current.UnlockedAchievements.Select(Core.Platform.PlatformCatalog.AchievementApiName));

                // Žebříčky zakládá hra sama (řazení a zobrazení z definic).
                _steam.OverlayChanged += _services.NotifyOverlay;
                if (!Edition.IsDemo)
                {
                    _steam.DefineLeaderboards(Core.Platform.PlatformCatalog.Leaderboards
                        .Concat(Core.Platform.PlatformCatalog.ChallengeBoards(_services.Content.Scenarios)));
                }
            }

            DontDestroyOnLoad(gameObject);
            _services.Settings.ApplyToGame(window: !commandLine.IsAutomated);
            if (_panelSettings != null && _uiCatalog != null)
            {
                _services.AttachUi(new UiHost(_panelSettings, transform, _services.Settings), _uiCatalog);
            }
            else
            {
                Debug.LogWarning("CivDle: Boot nemá panel nebo katalog UI — spusť CivDle ▸ Nastavit projekt.");
            }

            Application.wantsToQuit += SaveBeforeQuit;

            // Přepínače vývoje a testů jdou rovnou do hry; jinak hlavní menu.
            if (commandLine.LoadPath != null || commandLine.NewGame || commandLine.IsAutomated || _services.UiContext == null)
            {
                _services.Flow.EnterGame(ChooseLaunch(_services, commandLine));
            }
            else
            {
                _services.ShowSplash = !Application.isBatchMode;
                _services.Flow.ShowMenu(status: null);
            }
        }

        /// <summary>
        /// Nástroj (<c>--capture</c>, <c>--capsules</c>, <c>--trailer</c>, <c>--smoke</c>, <c>--perf</c>): služby
        /// v dočasném profilu, UI bez menu, práce nástroje a konec s návratovým
        /// kódem. Hráčův save ani profil se neotevřou k zápisu; dočasný profil
        /// se po skončení smaže.
        /// </summary>
        private void RunTool(ContentPaths tool, CommandLine commandLine, Func<GameServices, Action<int>, IEnumerator> work)
        {
            try
            {
                _services = CreateServices(tool, commandLine);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Quit(2);
                return;
            }

            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true; // okno bez fokusu nesmí focení zastavit
            _services.Loc.SetLanguage("en"); // obchod je anglicky (jako MonoGame storeMode)
            _services.Settings.ApplyToGame(window: false);
            if (_panelSettings != null && _uiCatalog != null)
            {
                _services.AttachUi(new UiHost(_panelSettings, transform, _services.Settings), _uiCatalog);
            }

            StartCoroutine(work(_services, code =>
            {
                try
                {
                    Directory.Delete(tool.ProfileDirectory, recursive: true);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // Dočasná složka; když ji něco ještě drží, smaže ji systém.
                }

                Quit(code);
            }));
        }

        /// <summary>Zavření okna uloží rozehranou hru (MonoGame <c>OnGameExiting</c>).</summary>
        private bool SaveBeforeQuit()
        {
            _services?.Flow.SaveNow();
            return true;
        }

        /// <summary>
        /// Složí služby hry: obsah (fail-fast), mody, galaxii, sprity. Veřejné
        /// kvůli PlayMode testům, které skládají hru stejně jako Boot.
        /// </summary>
        /// <param name="steam">
        /// Běžící Steam, nebo <c>null</c> (lokální platforma). Se Steamem se načtou
        /// i mody odebrané z Workshopu a kamarádi pro karavany.
        /// </param>
        public static GameServices CreateServices(ContentPaths paths, CommandLine commandLine, Platform.SteamPlatformServices? steam = null)
        {
            // Hra mody nenačítá (modování z vydané hry vypadlo, 12/2026). Slévač
            // modů v jádru zůstává — skládají se jím obsahy světů galaxie.
            IReadOnlyList<ModPackage> mods = Array.Empty<ModPackage>();
            var content = new ContentLoader().LoadFrom(paths.DataDirectory, mods);
            if (Edition.IsDemo)
            {
                content.EnableDemoEdition();
            }

            var galaxy = new GalaxyContent(paths.DataDirectory, mods, content);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            sprites.EnsurePlanets(galaxy.Catalog);

            // Obrázky kamarádů jsou sprity knihovny — musí tam být dřív, než se složí atlas.
            var friends = steam != null ? Platform.SteamFriendsSource.Load(sprites) : null;
            Debug.Log($"CivDle: obsah {content.Buildings.Count} budov, {content.Resources.Count} surovin, {sprites.Ids.Count} spritů, {mods.Count} modů{(steam != null ? $", {friends!.Count} kamarádů ze Steamu" : string.Empty)}.");
            return new GameServices(paths, commandLine, content, galaxy, sprites, steam, friends);
        }

        /// <summary><c>--load</c> → hlavní save → nová hra. Save, který nejde načíst, se ohlásí a hraje se nová hra.</summary>
        private static GameLaunch ChooseLaunch(GameServices services, CommandLine commandLine)
        {
            if (commandLine.LoadPath != null)
            {
                var loaded = new SaveStore(commandLine.LoadPath).TryLoad(services.Galaxy, out string? error);
                if (loaded != null)
                {
                    return GameLaunch.FromSave(loaded, commandLine.LoadPath, services.Galaxy);
                }

                Debug.LogWarning($"CivDle: save '{commandLine.LoadPath}' nejde načíst ({error}) — začíná nová hra.");
            }
            else if (!commandLine.NewGame && services.Saves.HasSave)
            {
                var loaded = services.Saves.TryLoad(services.Galaxy, out string? error);
                if (loaded != null)
                {
                    return GameLaunch.FromSave(loaded, services.Paths.MainSavePath, services.Galaxy);
                }

                // Nová hra by ho při autosave přepsala — napřed se odloží vedle.
                string? kept = services.Saves.PreserveUnreadable(DateTime.UtcNow);
                Debug.LogWarning($"CivDle: hlavní save nejde načíst ({error}) — odložen jako {kept ?? "(nešlo odložit)"}, začíná nová hra.");
            }

            return GameLaunch.NewGame(services.Content, commandLine.Seed, services.Galaxy);
        }

        private void Update()
        {
            // Steam dostane slovo každý snímek, jinak nedoručí žádnou odpověď.
            _steam?.Pump();
            if (_services == null)
            {
                return;
            }

            _services.Input.Update(Screen.height, Time.unscaledDeltaTime);

            // A na ovladači nad prvkem UI ho stiskne (do světa jde jako levé tlačítko).
            if (_services.Input.WasPadPressed(Logic.Input.PadButtons.A))
            {
                _services.Ui?.SubmitAt(_services.Input.MousePosition);
            }

            _services.Ui?.Update();
            _services.Music.Update(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            _services?.Dispose();
            _steam?.Dispose(); // Steamu se sluší říct, že končíme
            _steam = null;
        }

        private static void Quit(int exitCode)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(exitCode);
#endif
        }

        private static void WriteCrashLog(ContentPaths paths, Exception error)
        {
            try
            {
                Directory.CreateDirectory(paths.ProfileDirectory);
                File.WriteAllText(Path.Combine(paths.ProfileDirectory, "crash.log"), error.ToString());
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                // Nemožnost zapsat log nesmí přebít hlášení chyby — ta je už v Player.log.
            }
        }
    }
}
