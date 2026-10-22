#nullable enable
using System;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Konec první kapitoly (endgame.md C2; převod MonoGame <c>EndingScreen</c>):
    /// brána je otevřená a hra to hráči <b>řekne</b> — časosběr od první
    /// chalupy, kronika, statistiky a titulky se jmény sídel a osobností
    /// z <b>téhle</b> hry. Potom hra běží dál; brána nic neresetuje.
    ///
    /// <para><b>Epilog galaxie</b> (svety-design.md 2.7) je tatáž sekvence nad
    /// celou galaxií: časosběr každého založeného světa (svět se načte ze
    /// snímku jen ke čtení), kronika Domoviny, statistiky galaxie a titulky se
    /// sídly všech světů. Nová hra+ se v něm nenabízí.</para>
    ///
    /// <para>Časosběr a kronika jsou vlastní obrazovky, které se vloží navrch;
    /// po zavření se pokračuje další stránkou. Escape přeskočí stránku — nikdo
    /// nesmí být v titulcích uvězněný. Ze simulace jen čte
    /// (<see cref="EndingSummary"/>, <see cref="GalaxyEndingSummary"/>).</para>
    /// </summary>
    public sealed class EndingScreen : UiScreen
    {
        /// <summary>Rychlost titulků v pixelech za sekundu.</summary>
        private const float CreditsSpeed = 38f;

        private const float PanelWidth = 720f;

        private enum Page
        {
            Title,
            Timelapse,
            Chronicle,
            Stats,
            Credits,
            Final,
        }

        private readonly Simulation _simulation;
        private readonly EndingSummary _summary;
        private readonly bool _replay;
        private readonly Action? _newGamePlus;
        private readonly GalaxySession? _galaxy;
        private readonly GalaxyEndingSummary? _galaxySummary;
        private readonly VisualElement _column;
        private int _timelapseWorld;
        private Page _page = Page.Title;
        private bool _waitingForChild;
        private ScrollView? _credits;
        private float _creditsOffset;

        /// <param name="simulation">Hra, jejíž konec se ukazuje (jen se čte); v epilogu Domovina.</param>
        /// <param name="replay">Přehrává se z menu — na konci „zpět do menu", ne „pokračovat".</param>
        /// <param name="newGamePlus">Nová hra+ (jen při prvním dohrání); <c>null</c> = nenabízí se.</param>
        /// <param name="galaxy">Galaxie pro epilog druhé kapitoly; <c>null</c> = konec první kapitoly.</param>
        public EndingScreen(UiContext ui, Simulation simulation, bool replay, Action? newGamePlus, GalaxySession? galaxy = null)
            : base(ui, "Blank")
        {
            _simulation = simulation;
            _summary = EndingSummary.Of(simulation);
            _replay = replay;
            _galaxy = galaxy;
            _galaxySummary = galaxy == null ? null : GalaxyEndingSummary.Of(galaxy);
            _newGamePlus = galaxy == null ? newGamePlus : null;
            var canvas = Q<VisualElement>("canvas");
            canvas.AddToClassList("civ-fill-center");
            _column = UiKit.DarkPanel("ending");
            _column.style.width = PanelWidth;
            _column.style.maxHeight = Length.Percent(92);
            canvas.Add(_column);
            Build();
        }

        public override bool IsOverlay => false;

        /// <summary>Rovnou stránka statistik (snímky obrazovky) — bez vkládání časosběru a kroniky.</summary>
        internal void ShowStats()
        {
            _page = Page.Stats;
            Build();
        }

        /// <summary>Je sekvence na poslední stránce (testy, smoke)?</summary>
        internal bool IsOnFinalPage => _page == Page.Final;

        /// <summary>
        /// Návrat z časosběru nebo kroniky — pokračuje se dál (v epilogu
        /// galaxie nejdřív časosběrem dalšího světa).
        /// </summary>
        public override void OnActivated()
        {
            base.OnActivated();
            if (!_waitingForChild)
            {
                return;
            }

            _waitingForChild = false;
            if (_page == Page.Timelapse && PushNextWorldTimelapse())
            {
                return;
            }

            Next();
        }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        public override void Update(float deltaTime)
        {
            if (_page == Page.Credits && _credits != null)
            {
                _creditsOffset += deltaTime * CreditsSpeed;
                _credits.scrollOffset = new Vector2(0f, _creditsOffset);
            }
        }

        /// <summary>Escape přeskočí stránku; na poslední stránce nedělá nic.</summary>
        public override bool HandleEscape()
        {
            if (_page != Page.Final)
            {
                Next();
            }

            return true;
        }

        /// <summary>Další stránka (tlačítko, Escape, testy); časosběr a kronika jako vlastní obrazovky.</summary>
        internal void Next()
        {
            _page++;
            switch (_page)
            {
                case Page.Timelapse when _galaxySummary != null:
                    if (!PushNextWorldTimelapse())
                    {
                        Next();
                    }

                    return;
                case Page.Timelapse when _simulation.HistoryEnabled && _simulation.History.Count > 1:
                    _waitingForChild = true;
                    Ui.Screens.Push(new TimelapseScreen(Ui, _simulation.Content, _simulation.History, _simulation.Terrain, _simulation.Seed));
                    return;
                case Page.Timelapse:
                    Next(); // bez kroniky snímků není co přehrát
                    return;
                case Page.Chronicle:
                    _waitingForChild = true;
                    Ui.Screens.Push(new ChroniclePageScreen(Ui, _simulation));
                    return;
                case Page.Final:
                    // Hráč sekvenci viděl celou — z menu ji teď jde pustit znovu.
                    var profile = Ui.Profile.Current;
                    if (_galaxySummary != null ? !profile.GalaxyEndingSeen : !profile.ChapterEndingSeen)
                    {
                        if (_galaxySummary != null)
                        {
                            profile.GalaxyEndingSeen = true;
                        }
                        else
                        {
                            profile.ChapterEndingSeen = true;
                        }

                        Ui.Profile.Save();
                    }

                    break;
            }

            _creditsOffset = 0f;
            Build();
        }

        /// <summary>
        /// Epilog galaxie: časosběr dalšího světa, který kroniku má. Svět se
        /// načte ze snímku jen ke čtení a po zavření časosběru se zahodí.
        /// </summary>
        private bool PushNextWorldTimelapse()
        {
            if (_galaxySummary == null || _galaxy == null)
            {
                return false;
            }

            while (_timelapseWorld < _galaxySummary.Worlds.Count)
            {
                var world = _galaxy.PeekWorld(_galaxySummary.Worlds[_timelapseWorld++].WorldId);
                if (world.HistoryEnabled && world.History.Count > 1)
                {
                    _waitingForChild = true;
                    Ui.Screens.Push(new TimelapseScreen(Ui, world.Content, world.History, world.Terrain, world.Seed));
                    return true;
                }
            }

            return false;
        }

        private void Build()
        {
            _column.Clear();
            _credits = null;
            switch (_page)
            {
                case Page.Stats when _galaxySummary != null:
                    GalaxyStatsPage(_galaxySummary);
                    break;
                case Page.Stats:
                    StatsPage();
                    break;
                case Page.Credits when _galaxySummary != null:
                    GalaxyCreditsPage(_galaxySummary);
                    break;
                case Page.Credits:
                    CreditsPage();
                    break;
                case Page.Final:
                    FinalPage();
                    break;
                default:
                    // Časosběr a kronika mají vlastní obrazovku; pod nimi stačí titul.
                    TitlePage();
                    break;
            }
        }

        private void TitlePage()
        {
            var loc = Ui.Loc;
            bool galaxy = _galaxySummary != null;
            Centered(loc[galaxy ? "ending.galaxy.title" : "ending.title"], UiPalette.TextBright).AddToClassList("civ-dialog-title");
            Wrapped(loc[galaxy ? "ending.galaxy.subtitle" : "ending.subtitle"], UiPalette.Text);
            MenuButton(loc["ending.next"], Next);
        }

        private void StatsPage()
        {
            var loc = Ui.Loc;
            Centered(loc["ending.stats"], UiPalette.TextBright).AddToClassList("civ-dialog-title");
            Stat("ending.stat.time", DurationFormat.Human(_summary.GameSeconds));
            Stat("ending.stat.peak", Numbers.Format(_summary.PeakPopulation));
            Stat("ending.stat.buildings", Numbers.Format(_summary.Buildings));
            Stat("ending.stat.ascensions", Numbers.Format(_summary.Ascensions));
            Stat("ending.stat.wonders", Numbers.Format(_summary.WondersCompleted));
            Stat("ending.stat.contracts", Numbers.Format(_summary.ContractsCompleted));
            if (_summary.WavesRepelled > 0)
            {
                Stat("ending.stat.waves", Numbers.Format(_summary.WavesRepelled));
            }

            Stat("ending.stat.challenges", Numbers.Format(Ui.Profile.Current.WonChallenges.Count));
            MenuButton(loc["ending.next"], Next);
        }

        /// <summary>Galaxie v číslech: součty přes všechny světy a řádek za každý svět.</summary>
        private void GalaxyStatsPage(GalaxyEndingSummary summary)
        {
            var loc = Ui.Loc;
            Centered(loc["ending.galaxy.stats"], UiPalette.TextBright).AddToClassList("civ-dialog-title");
            Stat("ending.stat.time", DurationFormat.Human(summary.GalacticSeconds));
            Stat("ending.galaxy.stat.worlds", Numbers.Format(summary.Worlds.Count));
            Stat("ending.stat.peak", Numbers.Format(summary.PeakPopulation));
            Stat("ending.stat.buildings", Numbers.Format(summary.Buildings));
            Stat("ending.galaxy.stat.stars", Numbers.Format(summary.Stars));
            Stat("ending.stat.wonders", Numbers.Format(summary.WondersCompleted));
            Stat("ending.stat.ascensions", Numbers.Format(summary.Ascensions));
            Stat("ending.galaxy.stat.trade", Numbers.Format(summary.TradeShipped));
            foreach (var world in summary.Worlds)
            {
                Centered(loc.Format("ending.galaxy.stat.world", loc[$"world.{world.WorldId}"],
                    Numbers.Format(world.Summary.PeakPopulation), Numbers.Format(world.Stars)), UiPalette.TextDim);
            }

            MenuButton(loc["ending.next"], Next);
        }

        /// <summary>
        /// Titulky: jména sídel a osobností z téhle hry. Hráč je vymyslet nemusel,
        /// ale žil s nimi hodiny — proto patří do titulků víc než jména vývojářů.
        /// </summary>
        private void CreditsPage()
        {
            var loc = Ui.Loc;
            var content = _simulation.Content;
            var list = CreditsList();
            Credit(list, loc["ending.credits.settlements"], UiPalette.Accent);
            foreach (int name in _summary.SettlementNameIndices)
            {
                if (content.SettlementNames.Count > 0)
                {
                    Credit(list, content.SettlementNames[name % content.SettlementNames.Count], UiPalette.Text);
                }
            }

            Figures(list, content);
            Credit(list, loc["ending.credits.thanks"], UiPalette.TextBright).style.marginTop = 30f;
            Spacer(list);
            MenuButton(loc["ending.next"], Next);
        }

        /// <summary>Titulky galaxie: za každý svět jeho sídla (jména z obsahu toho světa), nakonec osobnosti Domoviny.</summary>
        private void GalaxyCreditsPage(GalaxyEndingSummary summary)
        {
            var loc = Ui.Loc;
            var list = CreditsList();
            foreach (var world in summary.Worlds)
            {
                var names = Ui.Galaxy.For(world.WorldId).SettlementNames;
                Credit(list, loc[$"world.{world.WorldId}"], UiPalette.Accent).style.marginTop = 24f;
                foreach (int name in world.Summary.SettlementNameIndices)
                {
                    if (names.Count > 0)
                    {
                        Credit(list, names[name % names.Count], UiPalette.Text);
                    }
                }
            }

            Figures(list, Ui.HomeContent);
            Credit(list, loc["ending.credits.thanks"], UiPalette.TextBright).style.marginTop = 30f;
            Spacer(list);
            MenuButton(loc["ending.next"], Next);
        }

        private void Figures(VisualElement list, GameContent content)
        {
            if (_summary.FigureIndices.Count == 0)
            {
                return;
            }

            Credit(list, Ui.Loc["ending.credits.figures"], UiPalette.Accent).style.marginTop = 30f;
            foreach (int figure in _summary.FigureIndices)
            {
                if (figure >= 0 && figure < content.Figures.Count)
                {
                    Credit(list, Ui.Loc[$"figure.{content.Figures[figure].Id}"], UiPalette.Text);
                }
            }
        }

        private void FinalPage()
        {
            var loc = Ui.Loc;
            string prefix = _galaxySummary == null ? "ending.final" : "ending.galaxy.final";
            Centered(loc[prefix], UiPalette.TextBright).AddToClassList("civ-dialog-title");
            Wrapped(loc[_replay ? prefix + ".replay" : prefix + ".desc"], UiPalette.Text);
            if (_replay)
            {
                MenuButton(loc["ending.backToMenu"], Close);
                return;
            }

            MenuButton(loc["ending.continue"], Close);
            if (_newGamePlus is { } newGamePlus)
            {
                MenuButton(loc["ending.newGamePlus"], newGamePlus);
            }
        }

        /// <summary>Posuvný seznam titulků s prázdnem nahoře — titulky přijedou zespodu, ne hned celé.</summary>
        private VisualElement CreditsList()
        {
            _credits = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden };
            _credits.style.height = 420f;
            _column.Add(_credits);
            Spacer(_credits);
            return _credits;
        }

        private static void Spacer(VisualElement list)
        {
            var space = new VisualElement();
            space.style.height = 360f;
            list.Add(space);
        }

        private static Label Credit(VisualElement list, string text, Rgba color)
        {
            var label = UiKit.Label(text, "civ-line");
            label.AddToClassList("civ-line-center");
            label.style.color = UiKit.Color(color);
            list.Add(label);
            return label;
        }

        private void Stat(string key, string value) => Centered(Ui.Loc.Format(key, value), UiPalette.Text);

        private Label Centered(string text, Rgba color)
        {
            var label = UiKit.Label(text, "civ-line");
            label.AddToClassList("civ-line-center");
            label.style.color = UiKit.Color(color);
            _column.Add(label);
            return label;
        }

        private void Wrapped(string text, Rgba color)
        {
            var label = UiKit.Label(text, "civ-line");
            label.style.color = UiKit.Color(color);
            label.style.marginTop = 8f;
            label.style.marginBottom = 8f;
            _column.Add(label);
        }

        private void MenuButton(string text, Action onClick) => _column.Add(UiKit.MenuButton(text, onClick));
    }
}
