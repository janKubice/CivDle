#nullable enable
using System;
using System.Linq;
using CivDle.Core.Galaxy;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.UI;
using CivDle.UI.Screens;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.App
{
    /// <summary>
    /// Tok hry: menu → načítání → hra → menu (implementace <see cref="IGameFlow"/>;
    /// obdoba MonoGame <c>WorldLauncher</c>, <c>MainMenuScreen.ContinueGame</c>
    /// a <c>ScreenManager.SaveGame</c>).
    ///
    /// <para>Jediné místo, které mění scény: <c>Menu</c> (živé město za
    /// menu) a <c>Game</c>. Načítání a dohánění offline času běží jako
    /// obrazovka nad scénou, ze které se odchází; scéna hry se načte, až je
    /// simulace hotová.</para>
    ///
    /// <para><b>Ukládání</b> jde přes galaktickou session (stav ostatních
    /// světů a hodin), když hra nějakou má — stejně jako v MonoGame.</para>
    /// </summary>
    public sealed class GameFlow : IGameFlow
    {
        /// <summary>Scéna hlavního menu.</summary>
        public const string MenuScene = "Menu";

        /// <summary>Herní scéna.</summary>
        public const string GameScene = "Game";

        private readonly GameServices _services;
        private readonly System.Random _random = new System.Random();
        private UiContext? _ui;

        public GameFlow(GameServices services) => _services = services;

        /// <summary>Hra, která se právě hraje (save, autosave); <c>null</c> v menu.</summary>
        public GameLaunch? Current { get; private set; }

        /// <summary>
        /// Těsně před uložením rozehrané hry — herní scéna zapíše kroniku do
        /// profilu (rekordy, odehraný čas), ať je save i profil ze stejné chvíle.
        /// </summary>
        public event Action? Saving;

        public bool HasSave => _services.Slots.AnySave;

        /// <inheritdoc />
        public void SelectSlot(int index)
        {
            _services.Slots.Select(index);
            _services.Profile.Current.ActiveSaveSlot = _services.Slots.ActiveIndex;
            _services.Profile.Save();
        }

        /// <summary>Připojí UI (kontext vzniká až s panelem).</summary>
        public void Attach(UiContext ui) => _ui = ui;

        /// <inheritdoc />
        public string? Continue()
        {
            // Aktivní slot může být prázdný (hráč začal novou hru a hned ji zavřel):
            // Pokračovat pak bere naposledy uloženou hru z ostatních slotů.
            if (!_services.Saves.HasSave && _services.Slots.MostRecent() is int recent && recent >= 0)
            {
                SelectSlot(recent);
            }

            var loaded = _services.Saves.TryLoad(_services.Galaxy, out string? error);
            if (loaded == null)
            {
                // Hráč teď nejspíš začne novou hru a její autosave by nečitelný
                // soubor přepsal — napřed se odloží vedle (opravit ho může příští verze).
                string? kept = _services.Saves.PreserveUnreadable(DateTime.UtcNow);
                Debug.LogWarning($"CivDle: hlavní save nejde načíst ({error}); odložen jako {kept ?? "(nešlo odložit)"}.");
                return kept != null
                    ? $"{_services.Loc["menu.loadFailed"]} ({System.IO.Path.GetFileName(kept)})"
                    : _services.Loc["menu.loadFailed"];
            }

            var launch = GameLaunch.FromSave(loaded, _services.Paths.MainSavePath, _services.Galaxy);
            // Dohon offline času si vezme načítací obrazovka po dávkách, aby okno žilo.
            var catchUp = new OfflineCatchUp(loaded.Simulation, loaded.Metadata.SavedAtUtc, DateTime.UtcNow);
            Load("loading.savedGame", launch, catchUp);
            return null;
        }

        /// <inheritdoc />
        public void QuickStart()
        {
            var content = _services.Content;
            var seeds = content.Gameplay.Onboarding.QuickStartSeeds;
            long seed = seeds.Count > 0 ? seeds[_random.Next(seeds.Count)] : Core.WorldGen.SeedUtil.NewRandom();
            StartCustom(seed, content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false);
        }

        /// <inheritdoc />
        public void StartCustom(long seed, int presetIndex, bool sandbox, bool frontier)
        {
            var launch = GameLaunch.NewWorld(_services.Content, seed, presetIndex, sandbox, frontier, _services.Galaxy);
            Load("loading.newWorld", launch, catchUp: null);
        }

        /// <inheritdoc />
        public bool SaveNow()
        {
            if (Current is not { } game)
            {
                return false;
            }

            Saving?.Invoke();
            var simulation = game.Simulation;
            var metadata = new SaveMetadata(game.Metadata.Seed, game.Metadata.SizeId, game.Metadata.PresetId, DateTime.UtcNow);
            bool saved;
            if (game.Session is { } session && ReferenceEquals(session.Active, simulation) && !simulation.InScenario)
            {
                session.State.Observe(simulation);
                session.State.Refresh(simulation);
                saved = _services.Saves.TrySave(simulation, metadata, session.State);
            }
            else
            {
                saved = SavesFor(simulation).TrySave(simulation, metadata);
            }

            // Popisek slotu pro výběr slotu (jméno města, lidé, čas) - jen u hlavních her, výzvy mají svůj soubor.
            if (saved && !simulation.InScenario)
            {
                _services.Slots.WriteInfo(new SaveSlotInfo(
                    Logic.Capture.ShareCardText.Headline(simulation, _services.Loc),
                    simulation.Population,
                    simulation.TickCount / (double)Simulation.TicksPerSecond,
                    simulation.Content.World.Id,
                    DateTime.UtcNow));
            }

            return saved;
        }

        /// <inheritdoc />
        public void QuitToMenu()
        {
            SaveNow();
            ShowMenu(status: null);
        }

        /// <inheritdoc />
        public void Exit()
        {
            SaveNow();
            Current = null;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <inheritdoc />
        /// <remarks>
        /// Pořadí je jako v MonoGame: nejdřív svět, pak obsah, pak save, pak
        /// scéna. Kdyby scéna vznikla dřív než obsah, svět by si vzal budovy
        /// Domoviny a kreslil kolonii jejími sprity.
        /// </remarks>
        public void Travel(GalaxySession session, string worldId)
        {
            var entry = session.SwitchTo(worldId);
            var target = session.Catalog.Find(worldId)!;
            var launch = LaunchOf(session, entry.Simulation);
            if (entry.CatchUp is null)
            {
                Arrive(launch, target);
                return;
            }

            // Hodiny pryč: poctivé dohánění s ukazatelem. Až doběhne, připíše se
            // obchod za nepřítomnost a teprve pak se ukládá.
            if (_ui == null)
            {
                entry.Complete();
                Current = launch;
                SaveNow();
                EnterGame(launch);
                return;
            }

            _ui.Screens.ReplaceAll(new LoadingScreen(_ui, "loading.travel", entry.CatchUp, offline =>
            {
                entry.Complete();
                Current = launch;
                SaveNow();
                EnterGame(launch.WithOffline(offline));
            }));
        }

        /// <inheritdoc />
        public void Land(GalaxySession session, int x, int y)
        {
            var target = session.ShipTarget!;
            var colony = session.Colonize(x, y);
            Arrive(LaunchOf(session, colony), target);
        }

        /// <inheritdoc />
        public void StartChallenge(int scenarioIndex)
        {
            var content = _services.Content;
            var scenario = content.Scenarios[scenarioIndex];
            var simulation = Core.Sim.ScenarioWorld.Create(content, scenarioIndex);
            var preset = Core.Sim.ScenarioWorld.PresetFor(content, scenario);
            string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
            var metadata = new SaveMetadata(scenario.Seed, sizeId, preset.Id, DateTime.UtcNow);
            Load("loading.newWorld", new GameLaunch(simulation, metadata, $"výzva {scenario.Id}"), catchUp: null);
        }

        /// <inheritdoc />
        public string? ContinueChallenge()
        {
            var loaded = _services.Saves.Sibling(ChallengeSave).TryLoad(_services.Content, out string? error);
            if (loaded == null)
            {
                Debug.LogWarning($"CivDle: save výzvy nejde načíst ({error}).");
                return _services.Loc["menu.loadFailed"];
            }

            Load("loading.savedGame", new GameLaunch(loaded.Simulation, loaded.Metadata, "výzva ze savu"), catchUp: null);
            return null;
        }

        /// <inheritdoc />
        public string? StartNewGamePlus(Simulation current, string cityName, System.Collections.Generic.IReadOnlyList<Core.Content.ScenarioRule> rules)
        {
            // Napřed uložit a archivovat — raději nic než přijít o město.
            SaveNow();
            if (_services.Saves.TryArchive(cityName, DateTime.UtcNow) == null)
            {
                return _services.Loc["ngplus.archiveFailed"];
            }

            var content = _services.Content;
            int biome = rules.Contains(Core.Content.ScenarioRule.SingleBiome) ? content.Biomes.IndexOf("desert") : -1;
            var worldRules = rules.Count == 0 ? Core.Content.WorldRules.None : new Core.Content.WorldRules(rules, biome);
            long seed = Core.WorldGen.SeedUtil.NewRandom();
            int presetIndex = content.WorldGen.DefaultPresetIndex;
            var simulation = Core.Sim.ScenarioWorld.CreateFree(content, seed, presetIndex, worldRules);
            string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
            var metadata = new SaveMetadata(seed, sizeId, content.WorldGen.Presets[presetIndex].Id, DateTime.UtcNow);
            var session = GalaxySession.Resume(_services.Galaxy, new LoadedSave(simulation, metadata, null));
            Load("loading.newWorld", new GameLaunch(simulation, metadata, $"nová hra+ (seed {seed})", session), catchUp: null);
            return null;
        }

        /// <inheritdoc />
        public string? RestoreArchive(string path)
        {
            if (!_services.Saves.TryRestoreFromArchive(path, DateTime.UtcNow)
                || _services.Saves.TryLoad(_services.Galaxy, out _) is not { } loaded)
            {
                return _services.Loc["menu.loadFailed"];
            }

            // Archivované město mohlo mít galaxii — vrací se celá, s koloniemi.
            Load("loading.savedGame", GameLaunch.FromSave(loaded, _services.Paths.MainSavePath, _services.Galaxy), catchUp: null);
            return null;
        }

        /// <summary>Uloží nový svět a přeletí na něj (přelet jde přeskočit).</summary>
        private void Arrive(GameLaunch launch, Core.Content.WorldDef target)
        {
            Current = launch;
            _ui?.UseWorldContent(launch.Simulation.Content);
            SaveNow();
            if (_ui == null)
            {
                EnterGame(launch);
                return;
            }

            _ui.Screens.ReplaceAll(new WarpScreen(_ui, target, () => EnterGame(launch)));
        }

        /// <summary>Hra na aktivním světě galaxie: metadata (seed, velikost, předvolba) z jeho záznamu.</summary>
        private static GameLaunch LaunchOf(GalaxySession session, Simulation simulation)
        {
            var record = session.State.Active;
            var metadata = new SaveMetadata(simulation.Seed, record.SizeId, record.PresetId, DateTime.UtcNow);
            return new GameLaunch(simulation, metadata, $"svět {record.WorldId}", session);
        }

        /// <summary>Hlavní menu nad živým městem (scéna <c>Menu</c>).</summary>
        public void ShowMenu(string? status)
        {
            Current = null;
            _ui?.UseWorldContent(null);
            _services.ShowPresence(Core.Platform.RichPresence.InMenu);
            LoadScene(MenuScene, root =>
            {
                if (root.GetComponent<IMenuSceneEntry>() is { } entry)
                {
                    entry.Enter(_services, status);
                    return true;
                }

                return false;
            });
        }

        /// <summary>Rovnou do hry (přepínače příkazové řádky, testy) — bez menu a načítací obrazovky.</summary>
        public void EnterGame(GameLaunch launch)
        {
            Current = launch;
            _ui?.Screens.Clear();
            _ui?.UseWorldContent(launch.Session?.Active.Content ?? launch.Simulation.Content);
            LoadScene(GameScene, root =>
            {
                if (root.GetComponent<IGameSceneEntry>() is { } entry)
                {
                    entry.Enter(_services, launch);
                    return true;
                }

                return false;
            });
        }

        private void Load(string titleKey, GameLaunch launch, OfflineCatchUp? catchUp)
        {
            if (_ui == null)
            {
                EnterGame(launch);
                return;
            }

            _ui.Screens.ReplaceAll(new LoadingScreen(_ui, titleKey, catchUp, offline => EnterGame(launch.WithOffline(offline))));
        }

        /// <summary>Slot rozehrané výzvy vedle hlavního savu (výzva nepřepíše město).</summary>
        public const string ChallengeSave = "challenge.civdle";

        private SaveStore SavesFor(Simulation simulation) =>
            simulation.InScenario ? _services.Saves.Sibling(ChallengeSave) : _services.Saves;

        /// <summary>Načte scénu a předá vstup kořeni, který ho přijme.</summary>
        private static void LoadScene(string name, Func<GameObject, bool> enter)
        {
            var loading = SceneManager.LoadSceneAsync(name);
            if (loading == null)
            {
                Debug.LogError($"CivDle: scéna '{name}' není v Build Settings — spusť CivDle ▸ Nastavit projekt.");
                return;
            }

            loading.completed += _ =>
            {
                // Načtená scéna je teď aktivní. Hledat ji podle jména nejde: stejně
                // pojmenovaná předchozí (třeba ta, ze které se odchází) se ještě
                // může uvolňovat — a vstup by dostal kořen, který za chvíli zmizí.
                var scene = SceneManager.GetActiveScene();
                if (scene.name != name)
                {
                    scene = LastLoaded(name);
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    if (enter(root))
                    {
                        return;
                    }
                }

                Debug.LogError($"CivDle: scéna '{name}' nemá vstupní kořen — spusť CivDle ▸ Nastavit projekt.");
            };
        }

        /// <summary>Poslední načtená scéna daného jména (záloha, když aktivní je jiná).</summary>
        private static Scene LastLoaded(string name)
        {
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.name == name && scene.isLoaded)
                {
                    return scene;
                }
            }

            return SceneManager.GetSceneByName(name);
        }
    }

    /// <summary>Vstup scény menu: převezme služby (a případnou hlášku, třeba „save nejde načíst").</summary>
    public interface IMenuSceneEntry
    {
        void Enter(GameServices services, string? status);
    }
}
