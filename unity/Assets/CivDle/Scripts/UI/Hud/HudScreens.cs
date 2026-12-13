#nullable enable
using System;
using CivDle.Core.Sim;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui.Hud;
using CivDle.UI.Screens;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Odbočky z HUD do obrazovek: co jde otevřít a čím. Jedno místo, kam
    /// fáze převodu přidávají obrazovky — HUD ukazuje jen tlačítka, za
    /// kterými něco je (prázdné tlačítko by slibovalo mechaniku, ke které se
    /// hráč nedostane).
    ///
    /// <para>Zkratky panelů (T výzkum, Q úkoly, U Vzestup…) se chovají jako
    /// v MonoGame: týmž písmenem se panel zavře, jiným se přepne — panely se
    /// nevrší na sebe.</para>
    /// </summary>
    public sealed class HudScreens
    {
        private readonly UiContext _ui;
        private readonly Simulation _simulation;
        private readonly Camera2D _camera;
        private readonly Core.Galaxy.GalaxySession? _session;
        private readonly Action? _saveTimelapse;
        private readonly Logic.Audio.CarillonPlayer? _carillon;

        /// <param name="camera">Kamera scény — seznam sídel a cizí města na ni umí skočit.</param>
        /// <param name="session">Galaxie hry — mapa galaxie se nabízí, až je otevřená.</param>
        /// <param name="carillon">Přehrávač zvonohry scény — notový editor přes něj hraje ukázku.</param>
        public HudScreens(UiContext ui, Simulation simulation, Camera2D camera, Action? saveTimelapse, Core.Galaxy.GalaxySession? session = null, Logic.Audio.CarillonPlayer? carillon = null)
        {
            _ui = ui;
            _simulation = simulation;
            _camera = camera;
            _session = session;
            _saveTimelapse = saveTimelapse;
            _carillon = carillon;
        }

        /// <summary>Má odbočka už obrazovku?</summary>
        public bool CanOpen(HudScreenButton button) => button is
            HudScreenButton.Quests or HudScreenButton.Contracts or HudScreenButton.Tech or HudScreenButton.Ascend
            or HudScreenButton.Achievements or HudScreenButton.Leaderboards
            or HudScreenButton.ChroniclePage or HudScreenButton.Chronicle
            or HudScreenButton.GrandWork or HudScreenButton.Figures or HudScreenButton.Doctrines
            or HudScreenButton.Election or HudScreenButton.Legacy or HudScreenButton.Stats
            or HudScreenButton.Settlements or HudScreenButton.Chains or HudScreenButton.Frontier
            or HudScreenButton.Governor or HudScreenButton.Orbit
            || (button == HudScreenButton.Galaxy && _session is { IsOpen: true })
            || (button == HudScreenButton.Carillon && _carillon != null);

        /// <summary>Nová obrazovka odbočky; <c>null</c>, když ještě není převedená.</summary>
        public IUiScreen? Create(HudScreenButton button) => button switch
        {
            // Zakázky bydlí na obrazovce úkolů (jsou na ní záložkou nástěnky).
            HudScreenButton.Quests or HudScreenButton.Contracts => new QuestsScreen(_ui, _simulation),
            HudScreenButton.Tech => new TechScreen(_ui, _simulation),
            HudScreenButton.Ascend => new AscensionScreen(_ui, _simulation, _saveTimelapse, _camera),
            HudScreenButton.Achievements => new AchievementsScreen(_ui, _simulation),
            HudScreenButton.Leaderboards => new LeaderboardScreen(_ui, _simulation),
            HudScreenButton.ChroniclePage => new ChroniclePageScreen(_ui, _simulation),
            HudScreenButton.Chronicle => new ChronicleScreen(_ui),
            HudScreenButton.GrandWork => new GrandWorkScreen(_ui, _simulation),
            HudScreenButton.Figures => new FiguresScreen(_ui, _simulation),
            HudScreenButton.Doctrines => new DoctrinesScreen(_ui, _simulation),
            HudScreenButton.Election => new ElectionScreen(_ui, _simulation),
            HudScreenButton.Legacy => new LegacyScreen(_ui, _simulation),
            HudScreenButton.Stats => new StatsScreen(_ui, _simulation.History),
            HudScreenButton.Settlements => new SettlementsScreen(_ui, _simulation, _camera),
            HudScreenButton.Chains => new ChainsScreen(_ui, _simulation),
            HudScreenButton.Frontier => new FrontierScreen(_ui, _simulation),
            HudScreenButton.Governor => new PoliciesScreen(_ui, _simulation),
            HudScreenButton.Orbit => new OrbitScreen(_ui, _simulation),
            HudScreenButton.Galaxy when _session is { IsOpen: true } session => new GalaxyScreen(_ui, session),
            HudScreenButton.Carillon when _carillon != null => new CarillonScreen(_ui, _simulation, _carillon),
            _ => null,
        };

        /// <summary>Otevře odbočku (je-li převedená); vrací, jestli se něco otevřelo.</summary>
        public bool Open(HudScreenButton button)
        {
            if (Create(button) is not { } screen)
            {
                return false;
            }

            _ui.Screens.Push(screen);
            return true;
        }

        /// <summary>
        /// Zkratka panelu: otevře ho, nebo ho týmž písmenem zavře, nebo přepne
        /// z jiného panelu. Vrací, jestli klávesu spotřebovala. Poslouchá jen nad
        /// hrou a nad samotnými panely — v dialogu nebo při psaní ne.
        /// </summary>
        public bool TryTogglePanel(KeyMap keys, IKeyboardInput keyboard)
        {
            var top = _ui.Screens.Top;
            bool overGame = top == null || PanelOf(top) != null;
            if (!overGame)
            {
                return false;
            }

            foreach (var (action, button) in Panels)
            {
                if (!keys.WasPressed(keyboard, action) || !CanOpen(button))
                {
                    continue;
                }

                if (top != null && PanelOf(top) == button)
                {
                    _ui.Screens.Pop();
                    return true;
                }

                if (top != null)
                {
                    _ui.Screens.Pop(); // jiný panel navrchu: přepnout, ne vršit
                }

                Open(button);
                return true;
            }

            return false;
        }

        private static readonly (GameAction Action, HudScreenButton Button)[] Panels =
        {
            (GameAction.OpenTech, HudScreenButton.Tech),
            (GameAction.OpenQuests, HudScreenButton.Quests),
            (GameAction.OpenChains, HudScreenButton.Chains),
            (GameAction.OpenAscend, HudScreenButton.Ascend),
            (GameAction.OpenSettlements, HudScreenButton.Settlements),
        };

        private static HudScreenButton? PanelOf(IUiScreen screen) => screen switch
        {
            TechScreen => HudScreenButton.Tech,
            QuestsScreen => HudScreenButton.Quests,
            AscensionScreen => HudScreenButton.Ascend,
            SettlementsScreen => HudScreenButton.Settlements,
            ChainsScreen => HudScreenButton.Chains,
            _ => null,
        };
    }
}
