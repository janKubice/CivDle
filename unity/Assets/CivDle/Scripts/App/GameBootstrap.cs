#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Save;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Kompoziční kořen hry (scéna <c>Boot</c>) — obdoba <c>Program.cs</c>
    /// a <c>CivDleGame</c> z MonoGame verze.
    ///
    /// <para>Složí služby (<see cref="GameServices"/>), vybere, co se bude hrát
    /// (<see cref="GameLaunch"/>), načte scénu a předá jí obojí přes
    /// <see cref="IGameSceneEntry"/>. Herní logika tu není: kořen jen skládá
    /// závislosti (DI bez singletonů, CLAUDE.md). Přežívá výměny scén
    /// (<c>DontDestroyOnLoad</c>), protože služby žijí celou hru.</para>
    ///
    /// <para><b>Stav F1:</b> bez menu — hraje se rovnou (<c>--load</c>, jinak
    /// hlavní save, jinak nová hra). Menu přijde ve F3.</para>
    /// </summary>
    [DefaultExecutionOrder(-1000)] // vstup a UI se obnoví dřív, než se na ně zeptá scéna
    public sealed class GameBootstrap : MonoBehaviour
    {
        private const string GameSceneName = "Game";

        /// <summary>Panel UI Toolkit (asset z <c>Assets/CivDle/UI</c>, přiřadí ho nastavení projektu).</summary>
        [SerializeField]
        private PanelSettings? _panelSettings;

        private GameServices? _services;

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

            try
            {
                _services = CreateServices(paths, commandLine);
            }
            catch (Exception error)
            {
                // Chybová obrazovka přijde ve F3; do té doby aspoň crash.log jako v MonoGame verzi.
                Debug.LogException(error);
                WriteCrashLog(paths, error);
                return;
            }

            DontDestroyOnLoad(gameObject);
            _services.Settings.ApplyToGame(window: !commandLine.IsAutomated);
            if (_panelSettings != null)
            {
                _services.AttachUi(new UiHost(_panelSettings, transform, _services.Settings));
            }
            else
            {
                Debug.LogWarning("CivDle: Boot nemá panel UI — spusť CivDle ▸ Nastavit projekt.");
            }

            var launch = ChooseLaunch(_services, commandLine);
            var loading = SceneManager.LoadSceneAsync(GameSceneName);
            if (loading == null)
            {
                Debug.LogError($"CivDle: scéna '{GameSceneName}' není v Build Settings — spusť CivDle ▸ Nastavit projekt.");
                return;
            }

            loading.completed += _ => EnterLoadedScene(launch);
        }

        /// <summary>
        /// Složí služby hry: obsah (fail-fast), mody, galaxii, sprity. Veřejné
        /// kvůli PlayMode testům, které skládají hru stejně jako Boot.
        /// </summary>
        public static GameServices CreateServices(ContentPaths paths, CommandLine commandLine)
        {
            // Demo mody nenačítá: ukázka má ukazovat hru tak, jak ji autor postavil.
            IReadOnlyList<ModPackage> mods = Edition.IsDemo
                ? Array.Empty<ModPackage>()
                : ModCatalog.Discover(paths.ModsDirectory);
            var content = new ContentLoader().LoadFrom(paths.DataDirectory, mods);
            if (Edition.IsDemo)
            {
                content.EnableDemoEdition();
            }

            var galaxy = new GalaxyContent(paths.DataDirectory, mods, content);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            sprites.EnsurePlanets(galaxy.Catalog);
            Debug.Log($"CivDle: obsah {content.Buildings.Count} budov, {content.Resources.Count} surovin, {sprites.Ids.Count} spritů, {mods.Count} modů.");
            return new GameServices(paths, commandLine, content, galaxy, sprites);
        }

        /// <summary><c>--load</c> → hlavní save → nová hra. Save, který nejde načíst, se ohlásí a hraje se nová hra.</summary>
        private static GameLaunch ChooseLaunch(GameServices services, CommandLine commandLine)
        {
            if (commandLine.LoadPath != null)
            {
                var loaded = new SaveStore(commandLine.LoadPath).TryLoad(services.Galaxy, out string? error);
                if (loaded != null)
                {
                    return GameLaunch.FromSave(loaded, commandLine.LoadPath);
                }

                Debug.LogWarning($"CivDle: save '{commandLine.LoadPath}' nejde načíst ({error}) — začíná nová hra.");
            }
            else if (!commandLine.NewGame && services.Saves.HasSave)
            {
                var loaded = services.Saves.TryLoad(services.Galaxy, out string? error);
                if (loaded != null)
                {
                    return GameLaunch.FromSave(loaded, services.Paths.MainSavePath);
                }

                Debug.LogWarning($"CivDle: hlavní save nejde načíst ({error}) — začíná nová hra.");
            }

            return GameLaunch.NewGame(services.Content, commandLine.Seed);
        }

        private void EnterLoadedScene(GameLaunch launch)
        {
            var scene = SceneManager.GetSceneByName(GameSceneName);
            foreach (var root in scene.GetRootGameObjects())
            {
                var entry = root.GetComponent<IGameSceneEntry>();
                if (entry != null)
                {
                    entry.Enter(_services!, launch);
                    return;
                }
            }

            Debug.LogError($"CivDle: scéna '{GameSceneName}' nemá kořen s IGameSceneEntry — spusť CivDle ▸ Nastavit projekt.");
        }

        private void Update()
        {
            if (_services == null)
            {
                return;
            }

            _services.Input.Update(Screen.height);
            _services.Ui?.Update();
        }

        private void OnDestroy() => _services?.Dispose();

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
