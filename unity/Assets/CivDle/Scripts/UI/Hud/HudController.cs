#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// HUD herní obrazovky (převod HUD části MonoGame <c>GameplayScreen</c>):
    /// složí šablonu <c>Hud.uxml</c> do vrstvy HUD a řídí její části — lištu
    /// surovin, stav světa, katalog budov, nástroje, odbočky, cíle, zprávy,
    /// velké okamžiky, minimapu, legendy překryvů a bublinu dlaždice.
    ///
    /// <para>Pravidla textů a stavů jsou v logice (<c>CivDle.Logic.Ui.Hud</c>);
    /// tady se jen přepisují prvky — většina řádků několikrát za sekundu
    /// (<see cref="SlowRefreshSeconds"/>), co se hýbe (čísla surovin, zprávy,
    /// nástroje), každý snímek a jen při změně.</para>
    ///
    /// <para>HUD do simulace nezapisuje jinak než akcemi hráče (výběr nástroje,
    /// slavnost, výzkum v obrazovkách) — stejně jako MonoGame verze.</para>
    /// </summary>
    public sealed class HudController : IDisposable
    {
        /// <summary>Jak často se přepisují pomalé řádky (stav světa, odznaky, pokrok cílů).</summary>
        public const float SlowRefreshSeconds = 0.25f;

        private static readonly float[] MinimapScales = { 1f, 0.85f, 0.7f };
        /// <summary>Podoby bloku odboček od nejhezčí po nejnižší: počet sloupců a kompaktní (bez nadpisů košů).</summary>
        private static readonly (int Columns, bool Compact)[] ButtonLayouts = { (5, false), (6, false), (6, true), (8, true) };

        private readonly HudContext _hud;
        private readonly HudScreens _screens;
        private readonly VisualElement _root;
        private readonly VisualElement _hudRoot;
        private readonly VisualElement _screenButtonsPanel;
        private readonly VisualElement _toolBarPanel;

        /// <summary>
        /// Místo nad spodní lištou pro proužek stavu nástroje (silnice +/−,
        /// dávky) — ten se ukazuje jen při práci, ale odbočky ho nesmí zakrýt.
        /// </summary>
        private const float StatusStripReserve = 56f;

        /// <summary>Výška hodin nad minimapou, dokud je rozvržení nespočítá.</summary>
        private const float ClockReserve = 34f;

        /// <summary>Hodiny nesmí být užší - „Podzim · Den 123 · 12:34" by se ořízlo nad zmenšenou minimapou.</summary>
        private const float ClockMinWidth = 220f;

        /// <summary>Kolik řádků zpráv se pod stavem světa nechá volných: nejdřív tři, pak jeden, pak nic.</summary>
        private static readonly int[] ToastRowsToKeep = { 3, 1 };
        private readonly Label _photoHint;
        private readonly ResourceRates _rates;
        private readonly HudLayout _layout;
        private readonly ResourceBarView _resources;
        private readonly WorldInfoView _worldInfo;
        private readonly ClockView _clock;
        private readonly SpeedBarView _speedBar;
        private readonly VisualElement _homeButton;
        private readonly BuildMenuView _buildMenu;
        private readonly ToolBarView _toolBar;
        private readonly ScreenButtonsView _screenButtons;
        private readonly ObjectivesView _objectivesView;
        private readonly ToastsView _toastsView;
        private readonly BannersView _banners;
        private readonly MinimapView _minimap;
        private readonly LegendsView _legends;
        private readonly HoverView _hover;
        private readonly RadialMenuView _radial;
        private readonly TileHover _tileHover = new TileHover();
        private readonly List<int> _fullStorage = new List<int>();
        private readonly int _maxVisualHeight;
        private float _slowTimer;
        private int _lastSeason = int.MinValue;
        private bool _visible = true;

        /// <summary>Galaxie otevřená a kolik světů v ní je — při změně se přestaví odbočky a přepínač.</summary>
        private (bool Open, int Worlds) _galaxyShape;

        /// <summary>Panely HUD, pod které nepůjdou popisky světa (<see cref="CollectPanels"/>).</summary>
        private readonly List<VisualElement> _panels = new List<VisualElement>();

        public HudController(HudContext hud, HudScreens screens)
        {
            _hud = hud;
            _screens = screens;
            var ui = hud.Ui;
            _root = ui.Catalog.Instantiate("Hud");
            _root.name = "Hud";
            ui.HudLayer.Add(_root);
            UiKit.Localize(_root, ui.Loc, ui.Tooltips);
            _hudRoot = _root.Q<VisualElement>("hud-root");
            _screenButtonsPanel = _root.Q<VisualElement>("screen-buttons");
            _toolBarPanel = _root.Q<VisualElement>("tool-bar");
            _photoHint = _root.Q<Label>("photo-hint");
            _photoHint.style.display = DisplayStyle.None;

            var content = ui.Content;
            _rates = new ResourceRates(content.Resources.Count);
            _rates.Reset(hud.Simulation);
            _layout = new HudLayout(content, hud.Simulation);
            _maxVisualHeight = BuildingGeometry.MaxVisualHeight(content);

            Toasts = new ToastFeed();
            Banner = new MomentBanner();
            Celebration = new Celebration { Enabled = !ui.Settings.Current.ReduceMotion };
            Objectives = new Objectives();
            Toggles = new OverlayToggles();

            _resources = new ResourceBarView(hud, _root, _rates);
            _worldInfo = new WorldInfoView(hud, _root);
            _clock = new ClockView(hud, _root);
            _speedBar = new SpeedBarView(hud, _root);
            _homeButton = _root.Q<VisualElement>("home-button");
            _homeButton.Add(UiKit.ToolButton(ui.Icon("ui.home"), ui.Loc["hud.backToCity"] + '\n' + ui.Loc["tip.backToCity"],
                RecenterOnCity, ui.Tooltips, "H"));
            _buildMenu = new BuildMenuView(hud, _root);
            _toolBar = new ToolBarView(hud, _root, ToggleBuildMenu, () => _buildMenu.IsOpen, StartPrayerTargeting);
            _screenButtons = new ScreenButtonsView(hud, _root, screens, Toggles, PressScreenButton);
            _objectivesView = new ObjectivesView(hud, _root, Objectives, Focus, SkipGuide);
            _toastsView = new ToastsView(_root, Toasts);
            _banners = new BannersView(_root, Banner, Celebration);
            _minimap = new MinimapView(hud, _root);
            _legends = new LegendsView(hud, _root, Toggles);
            _hover = new HoverView(_root);
            _radial = new RadialMenuView(ui, _root);
            BuildRadialMenu();

            _root.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                _resources.Layout(_root.layout.width);
                LayoutRightColumn(); // spočítá i šířku stavebního menu
            });
            _worldInfo.Panel.RegisterCallback<GeometryChangedEvent>(_ => LayoutRightColumn());
            _clock.Panel.RegisterCallback<GeometryChangedEvent>(_ => LayoutRightColumn());
            _screenButtonsPanel.RegisterCallback<GeometryChangedEvent>(_ => LayoutRightColumn());
            ui.Loc.LanguageChanged += OnLanguageChanged;
            ui.Settings.Changed += OnSettingsChanged;

            _galaxyShape = GalaxyShape();
            RebuildLayout();
            RefreshSlow();

            // Panely, pod které se nemají kreslit popisky světa (prosvítaly by
            // poloprůhledným pozadím). Hledá se jednou; panely HUD nevznikají za běhu.
            _root.Query(className: "civ-dark-panel").ForEach(_panels.Add);
            _panels.Add(_root.Q<VisualElement>("minimap"));
        }

        /// <summary>
        /// Přidá obdélníky viditelných panelů HUD (souřadnice panelu UI) — popisky
        /// světa pod ně nepůjdou. Bez alokací; volá se každý snímek.
        /// </summary>
        public void CollectPanels(List<UnityEngine.Rect> into)
        {
            if (!_visible)
            {
                return;
            }

            for (int i = 0; i < _panels.Count; i++)
            {
                var panel = _panels[i];
                if (panel.resolvedStyle.display == DisplayStyle.None || panel.resolvedStyle.visibility == Visibility.Hidden)
                {
                    continue;
                }

                var bounds = panel.worldBound;
                if (bounds.width > 0f && bounds.height > 0f && !float.IsNaN(bounds.width))
                {
                    into.Add(bounds);
                }
            }
        }

        /// <summary>Zprávy u pravého okraje.</summary>
        public ToastFeed Toasts { get; }

        /// <summary>Velký nápis průvodce.</summary>
        public MomentBanner Banner { get; }

        /// <summary>Oslava milníku.</summary>
        public Celebration Celebration { get; }

        /// <summary>Obsah panelu „co teď".</summary>
        public Objectives Objectives { get; }

        /// <summary>Překryvy zapnuté hráčem.</summary>
        public OverlayToggles Toggles { get; }

        /// <summary>Stavební katalog (testy, smoke).</summary>
        public BuildMenuView BuildMenu => _buildMenu;

        /// <summary>Nástroje (testy, smoke).</summary>
        public ToolBarView ToolBar => _toolBar;

        /// <summary>Kruhová nabídka ovladače (levá spoušť).</summary>
        public RadialMenuView Radial => _radial;

        /// <summary>Kořen HUD (testy).</summary>
        public VisualElement Root => _root;

        /// <summary>
        /// Snímek HUD. <paramref name="realDeltaTime"/> je reálný čas — čísla
        /// a zprávy dojíždějí i v pauze.
        /// </summary>
        public void Update(float realDeltaTime)
        {
            var sim = _hud.Simulation;
            bool photo = _hud.Host.PhotoMode;
            SetVisible(!photo && !CoveredByScreen());
            _photoHint.style.display = photo ? DisplayStyle.Flex : DisplayStyle.None;
            if (photo)
            {
                _photoHint.text = _hud.Ui.Loc["hud.photoMode"];
            }

            Toggles.Apply(_hud.Overlays, _hud.Ui.Content, _hud.Tools);

            // Odemčená funkce musí být vidět hned, ne až po restartu.
            if (_layout.HasChanged(sim))
            {
                RebuildLayout();
            }

            WatchGalaxy();

            _fullStorage.Clear();
            if (_rates.Update(realDeltaTime, sim, _fullStorage))
            {
                _legends.RefreshCounts();
                AnnounceFullStorage();
            }

            Toasts.Update(realDeltaTime);
            Banner.Update(realDeltaTime);
            Celebration.Update(realDeltaTime);
            WatchSeason();

            if (!_visible)
            {
                _hover.Hide();
                return;
            }

            _resources.Update(realDeltaTime);
            _worldInfo.RefreshPopulation();
            _objectivesView.RebuildIfNeeded();
            _buildMenu.Update();
            _toolBar.Update();
            _legends.Update();
            _toastsView.Update();
            _banners.Update(_root.layout.height);
            _minimap.Update(realDeltaTime);
            UpdateCursor(realDeltaTime);

            _slowTimer -= realDeltaTime;
            if (_slowTimer <= 0f)
            {
                _slowTimer = SlowRefreshSeconds;
                RefreshSlow();
            }
        }

        /// <summary>Přestaví katalog podle toho, co je teď stavitelné (Vzestup, výzkum, splněný cíl).</summary>
        public void RefreshBuildMenu() => _buildMenu.Refresh();

        /// <summary>Otevře / zavře katalog budov; zavření ruší i rozestavěnou volbu.</summary>
        public void ToggleBuildMenu() => SetBuildMenuOpen(!_buildMenu.IsOpen);

        /// <summary>
        /// Katalog budov: otevření i zavření vždy začíná s čistým stolem — duch
        /// budovy bez menu, ze kterého vznikl, by jen mátl.
        /// </summary>
        public void SetBuildMenuOpen(bool open)
        {
            if (open)
            {
                _toolBar.CloseMenu(); // dvě menu nad sebou = neprůhledný spodek obrazovky
                _buildMenu.Refresh();
            }

            _buildMenu.SetOpen(open);
            _hud.Tools.Clear();
        }

        /// <summary>Escape: zavře otevřené podmenu nebo katalog; vrací, jestli něco zavřel.</summary>
        public bool CloseTopmostMenu()
        {
            if (_toolBar.CloseMenu())
            {
                return true;
            }

            if (_buildMenu.IsOpen)
            {
                SetBuildMenuOpen(false);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Modlitba čeká na ukázání cíle na mapě; další klik ji pronese.
        /// Rozestavěná budova by cíl přebila, proto se nástroj odloží.
        /// </summary>
        public void StartPrayerTargeting(int prayerIndex, int strength)
        {
            _hud.Prayer.Start(prayerIndex, strength);
            _hud.Tools.Clear();
            SetBuildMenuOpen(false);
            Toasts.Add(_hud.Ui.Loc["faith.pickTarget"], UiPalette.TextBright);
        }

        /// <summary>Klávesa rychlosti (1/2/3): přímá volba kroku 1×, 2×, 4×.</summary>
        public void SetSpeedStep(int step) => _speedBar.SetStep(step);

        /// <summary>Mezerník: pauza a zpět.</summary>
        public void TogglePause() => _speedBar.TogglePause();

        /// <summary>Tlačítko odbočky nebo pohledu.</summary>
        public void PressScreenButton(HudScreenButton button)
        {
            switch (button)
            {
                case HudScreenButton.Speed:
                    _hud.Speed.Next();
                    _speedBar.Refresh();
                    break;
                case HudScreenButton.Home:
                    RecenterOnCity();
                    break;
                case HudScreenButton.Bottlenecks:
                    Toggles.ToggleBottlenecks();
                    AfterToggle();
                    break;
                case HudScreenButton.Network:
                    Toggles.ToggleNetwork(_hud.Ui.Content);
                    AfterToggle();
                    break;
                case HudScreenButton.Subsea:
                    Toggles.ToggleSubsea();
                    AfterToggle();
                    break;
                case HudScreenButton.Achievements or HudScreenButton.Leaderboards when _hud.Ui.IsDemo:
                    // Ticho po kliknutí by vypadalo jako rozbité tlačítko.
                    Toasts.Add(_hud.Ui.Loc["demo.locked"], UiPalette.Warn);
                    break;
                default:
                    _screens.Open(button);
                    break;
            }
        }

        /// <summary>
        /// „Ukaž mi" u hlavního cíle: otevře to, co krok potřebuje. Data říkají
        /// jen „tohle je cíl", překlad na obrazovku nebo nástroj patří sem.
        /// </summary>
        public void Focus(FocusHint focus)
        {
            var sim = _hud.Simulation;
            switch (focus.Kind)
            {
                case FocusKind.Map:
                    RecenterOnCity();
                    break;

                case FocusKind.Harvest:
                    var target = _hud.Guide.Target;
                    if (target.Kind == GuidePointer.Harvest)
                    {
                        var tree = new System.Numerics.Vector2((target.X + 0.5f) * BuildingGeometry.TileSize, (target.Y + 0.5f) * BuildingGeometry.TileSize);
                        _hud.Camera.CenterOn(tree, Mathf.Max(_hud.Camera.Zoom, 2.2f));
                    }
                    else
                    {
                        RecenterOnCity();
                    }

                    break;

                case FocusKind.Build:
                    SetBuildMenuOpen(true);
                    _buildMenu.ShowCategoryOf(focus.BuildingIndex);
                    // Rovnou i vybrat — hráč jen klikne do mapy. Už vybranou nechat (přepínač by ji vypnul).
                    if (sim.IsBuildingBuildable(focus.BuildingIndex) && _hud.Tools.SelectedBuilding != focus.BuildingIndex)
                    {
                        _hud.Tools.ToggleBuilding(focus.BuildingIndex);
                    }

                    break;

                case FocusKind.Tool when focus.Target == "plant":
                    SetBuildMenuOpen(false);
                    _hud.Tools.TogglePlant();
                    break;

                case FocusKind.Screen when focus.Target == "tech":
                    _screens.Open(HudScreenButton.Tech);
                    break;

                case FocusKind.Screen when focus.Target == "quests":
                    _screens.Open(HudScreenButton.Quests);
                    break;

                case FocusKind.Screen when focus.Target == "ascend":
                    _screens.Open(HudScreenButton.Ascend);
                    break;
            }
        }

        /// <summary>„Zpět na město": těžiště zástavby (nebo start, když nic nestojí).</summary>
        public void RecenterOnCity()
        {
            var camera = _hud.Camera;
            var buildings = _hud.Simulation.Buildings;
            if (buildings.Length == 0)
            {
                var (x, y) = _hud.Guide.StartTile;
                camera.CenterOn(new System.Numerics.Vector2((x + 0.5f) * BuildingGeometry.TileSize, (y + 0.5f) * BuildingGeometry.TileSize), Mathf.Max(camera.Zoom, 1.8f));
                return;
            }

            double sumX = 0, sumY = 0;
            for (int i = 0; i < buildings.Length; i++)
            {
                sumX += buildings[i].X + 0.5;
                sumY += buildings[i].Y + 0.5;
            }

            camera.CenterOn(new System.Numerics.Vector2(
                (float)(sumX / buildings.Length * BuildingGeometry.TileSize),
                (float)(sumY / buildings.Length * BuildingGeometry.TileSize)), Mathf.Max(camera.Zoom, 1.8f));
        }

        /// <summary>Vypne průvodce natrvalo; hlavním cílem se stane první nesplněný úkol.</summary>
        public void SkipGuide()
        {
            _hud.Simulation.SkipTutorial();
            Objectives.MarkDirty();
        }

        /// <summary>Po Vzestupu nebo načtení: čísla bez dojíždění, měření od nuly.</summary>
        public void Snap()
        {
            _resources.Snap();
            _rates.Reset(_hud.Simulation);
        }

        public void Dispose()
        {
            _hud.Ui.Loc.LanguageChanged -= OnLanguageChanged;
            _hud.Ui.Settings.Changed -= OnSettingsChanged;
            _minimap.Dispose();
            _hud.Ui.Tooltips.HideAll();
            _root.RemoveFromHierarchy();
        }

        private void RebuildLayout()
        {
            _toolBar.Rebuild();
            _screenButtons.Rebuild(galaxyOpen: _galaxyShape.Open);
            RebuildWorldSwitcher();
            _buildMenu.Refresh();
            LayoutRightColumn(); // jiný počet odboček = jiná výška bloku
        }

        private void RefreshSlow()
        {
            _worldInfo.Refresh(_hud.Ui.IsDemo);
            _clock.Refresh();
            _speedBar.Refresh();
            _resources.RefreshSlow();
            _screenButtons.Refresh();
            _objectivesView.RefreshProgress();
            _toolBar.RefreshSlow();
            _buildMenu.RefreshSlow();
        }

        private void AfterToggle()
        {
            _screenButtons.Refresh();
            _legends.Update();
            _legends.RefreshCounts();
        }

        /// <summary>Sklad přetéká a výroba propadá — jednou za čas to říct (idle hra nesmí vyrábět do prázdna potichu).</summary>
        private void AnnounceFullStorage()
        {
            if (_hud.Host.CaptureMode)
            {
                return;
            }

            var loc = _hud.Ui.Loc;
            foreach (int resource in _fullStorage)
            {
                Toasts.Add(loc.Format("toast.storageFull", loc[_hud.Ui.Content.Resources[resource].NameKey]), UiPalette.TextBright);
            }
        }

        /// <summary>Změna období je událost, ne stav — ohlásí se jednou.</summary>
        private void WatchSeason()
        {
            var sim = _hud.Simulation;
            int index = sim.CurrentSeasonIndex;
            if (_lastSeason != int.MinValue && index != _lastSeason && sim.CurrentSeason is { } season && !_hud.Host.CaptureMode)
            {
                Toasts.Add(_hud.Ui.Loc.Format("toast.season", _hud.Ui.Loc[season.NameKey]), season.TintColor.ToRgba());
            }

            _lastSeason = index;
        }

        /// <summary>Terén pod kurzorem a bublina dlaždice (až kurzor chvíli stojí).</summary>
        private void UpdateCursor(float deltaTime)
        {
            var pointer = _hud.Pointer.MousePosition;
            var (tileX, tileY) = WorldInfoView.TileUnder(_hud.Camera, pointer);

            bool canHover = !_hud.Host.PointerOverUi && !_hud.Host.CaptureMode
                && _hud.Camera.Zoom >= DetailLevel.Scale(LandmarkPainter.MinZoom);
            if (!canHover)
            {
                _tileHover.Reset();
                _hover.Hide();
                return;
            }

            if (!_tileHover.Update(tileX, tileY, deltaTime))
            {
                _hover.Hide();
                return;
            }

            var panel = _root.panel;
            if (panel == null)
            {
                return;
            }

            var info = TileHover.Describe(_hud.Ui.Content, _hud.Ui.Loc, _hud.Simulation, tileX, tileY, _maxVisualHeight);
            var cursor = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pointer.X, pointer.Y));
            _hover.Show(tileX, tileY, info, cursor, _root.layout.size);
        }

        /// <summary>
        /// Pravý sloupec: stav světa nahoře, pod ním zprávy, dole odbočky nad
        /// minimapou. Když se to pod sebe nevejde (nízké okno, větší písmo),
        /// odbočky se přesunou vlevo od minimapy a zprávy se odsunou od
        /// odboček — nic nesmí ležet přes stav světa ani přes jiný panel.
        /// </summary>
        private void LayoutRightColumn()
        {
            float height = _root.layout.height;
            float worldBottom = _worldInfo.Bottom;
            if (float.IsNaN(height) || float.IsNaN(worldBottom) || height <= 0f)
            {
                return;
            }

            const float gap = 8f;

            // Nejdřív plná minimapa a nejméně sloupců odboček; když se mezi stav
            // světa a minimapu nevejdou, víc sloupců (nižší blok), pak menší minimapa.
            // Pod stavem světa se přitom nechá místo na zprávy (aspoň tři řádky,
            // pak aspoň jeden), aby neležely přes odbočky; teprve když nejde ani
            // to, se zprávy s odbočkami překryjí.
            float minimapScale = 0.7f;
            var buttons = ButtonLayouts[ButtonLayouts.Length - 1];
            bool fits = false;
            foreach (int rows in ToastRowsToKeep)
            {
                float toasts = rows > 0 ? rows * ToastsView.RowHeight + gap : 0f;
                foreach (float scale in MinimapScales)
                {
                    float reserve = MinimapView.OuterSize * scale + 18f + ClockReserve + 6f;
                    foreach (var candidate in ButtonLayouts)
                    {
                        if (worldBottom + gap + toasts + _screenButtons.EstimateHeight(candidate.Columns, candidate.Compact) + reserve <= height)
                        {
                            minimapScale = scale;
                            buttons = candidate;
                            fits = true;
                            break;
                        }
                    }

                    if (fits)
                    {
                        break;
                    }
                }

                if (fits)
                {
                    break;
                }
            }

            // Hodiny (období, den) sedí nad minimapou, odbočky nad nimi;
            // „zpět do města" vlevo od spodního rohu minimapy.
            float minimapOuter = MinimapView.OuterSize * minimapScale;
            float clockHeight = float.IsNaN(_clock.Panel.layout.height) ? ClockReserve : _clock.Panel.layout.height;
            _clock.Panel.style.bottom = 12f + minimapOuter + 6f;
            _clock.Panel.style.width = Mathf.Max(minimapOuter, ClockMinWidth);
            _homeButton.style.right = 12f + minimapOuter + 8f;
            float minimapReserve = minimapOuter + 18f + clockHeight + 6f;
            float bottom = minimapReserve;
            if (!fits)
            {
                // Nevejdou se nad minimapu: vedle ní, ale NAD spodní lištou
                // nástrojů. Dřív šly až k dolnímu okraji v nejširší podobě
                // a v nižším okně ležely přes lištu — kliky na Silnice a další
                // nástroje chytal jejich panel a „nic se nedělo".
                float barTop = _toolBarPanel.worldBound.yMin - _root.worldBound.yMin;
                bottom = float.IsNaN(barTop) || barTop <= 0f || barTop > height
                    ? 140f
                    : height - barTop + StatusStripReserve;
                buttons = ButtonLayouts[ButtonLayouts.Length - 1];
                foreach (var candidate in ButtonLayouts)
                {
                    if (worldBottom + gap + _screenButtons.EstimateHeight(candidate.Columns, candidate.Compact) + bottom <= height)
                    {
                        buttons = candidate;
                        break;
                    }
                }
            }

            _minimap.SetScale(minimapScale);
            _screenButtons.SetLayout(buttons.Columns, buttons.Compact);
            // Mimo sloupec: vedle minimapy i hodin nad ní (hodiny bývají širší než zmenšená minimapa).
            float buttonsRight = fits ? 12f : 12f + Mathf.Max(MinimapView.OuterSize * minimapScale, ClockMinWidth) + 12f;
            _screenButtonsPanel.style.right = buttonsRight;
            _screenButtonsPanel.style.bottom = bottom;

            // Stavební menu uprostřed dole nesmí sáhnout na odbočky — ve sloupci
            // (kompaktní mřížka je širší než karta města) ani vedle minimapy.
            float buttonsWidth = _screenButtonsPanel.layout.width;
            if (float.IsNaN(buttonsWidth) || buttonsWidth <= 0f)
            {
                buttonsWidth = buttons.Columns * ScreenButtonsView.CellWidth + 28f;
            }

            float rightReserve = buttonsRight + buttonsWidth + 12f;
            _buildMenu.Layout(_root.layout.width, rightReserve);

            // Zprávy pod stavem světa u pravého okraje, jen tolik řádků, kolik se
            // vejde nad odbočky (odsunuté vlevo by ležely přes katalog budov).
            float buttonsHeight = _screenButtonsPanel.layout.height;
            if (float.IsNaN(buttonsHeight) || buttonsHeight <= 0f)
            {
                buttonsHeight = _screenButtons.EstimateHeight(buttons.Columns, buttons.Compact);
            }

            float buttonsTop = height - bottom - buttonsHeight;
            float room = buttonsTop - gap - (worldBottom + gap);
            _toastsView.Place(worldBottom + gap, 10f, room);
        }

        private (bool Open, int Worlds) GalaxyShape() =>
            _hud.Session is { } session ? (session.IsOpen, session.State.Records.Count) : (false, 0);

        /// <summary>
        /// Galaxie se otevře po Hvězdné bráně (svety-design.md 2.1) — HUD to
        /// jednou oznámí a ukáže odbočku; nová kolonie přidá planetu do přepínače.
        /// </summary>
        private void WatchGalaxy()
        {
            var shape = GalaxyShape();
            if (shape == _galaxyShape)
            {
                return;
            }

            if (shape.Open && !_galaxyShape.Open)
            {
                var loc = _hud.Ui.Loc;
                Banner.Show(loc["galaxy.opened.title"], loc["galaxy.opened"], UiPalette.Accent, seconds: 7f);
            }

            _galaxyShape = shape;
            RebuildLayout();
        }

        /// <summary>
        /// Přepínač světů (svety-design.md 7.8): malé planety založených světů
        /// před počtem obyvatel; aktivní zvýrazněný, klik na jiný odletí.
        /// Dokud je svět jediný, přepínač se neukáže.
        /// </summary>
        private void RebuildWorldSwitcher()
        {
            var switcher = _root.Q<VisualElement>("world-switcher");
            switcher.Clear();
            if (_hud.Session is not { IsOpen: true } session || session.State.Records.Count < 2)
            {
                switcher.style.display = DisplayStyle.None;
                return;
            }

            switcher.style.display = DisplayStyle.Flex;
            var loc = _hud.Ui.Loc;
            foreach (var world in session.Catalog.Worlds)
            {
                if (!session.State.Records.ContainsKey(world.Id))
                {
                    continue;
                }

                string id = world.Id;
                bool active = id == session.State.ActiveWorldId;
                var button = UiKit.ToolButton(_hud.Ui.Icon($"planet.{id}"),
                    loc[world.NameKey] + '\n' + loc[active ? "galaxy.youAreHere" : "galaxy.travel"],
                    () =>
                    {
                        if (!active)
                        {
                            _hud.Ui.Flow.Travel(session, id);
                        }
                    },
                    _hud.Ui.Tooltips, fallbackText: loc[world.NameKey].Substring(0, 1));
                if (active)
                {
                    button.style.backgroundColor = UiKit.Color(UiPalette.PanelAccent);
                }

                switcher.Add(button);
            }
        }

        /// <summary>Zakrývá hru obrazovka, která není překryvem (nastavení, menu)?</summary>
        private bool CoveredByScreen()
        {
            var top = _hud.Ui.Screens.Top;
            return top != null && !top.IsOverlay;
        }

        private void SetVisible(bool visible)
        {
            if (visible == _visible)
            {
                return;
            }

            _visible = visible;
            _hudRoot.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible)
            {
                _hud.Ui.Tooltips.HideAll();
            }
        }

        private void OnLanguageChanged()
        {
            UiKit.Localize(_root, _hud.Ui.Loc, _hud.Ui.Tooltips);
            BuildRadialMenu();
            Objectives.MarkDirty();
            RebuildLayout();
            RefreshSlow();
        }

        /// <summary>
        /// Kruhová nabídka: položky dělají přesně to, co tlačítka v liště — jiná
        /// cesta k témuž, ne druhá sada nástrojů (MonoGame <c>BuildRadialMenu</c>).
        /// </summary>
        private void BuildRadialMenu()
        {
            var loc = _hud.Ui.Loc;
            var tools = _hud.Tools;
            _radial.SetItems(new[]
            {
                new Logic.Input.RadialItem("ui.build", loc["hud.build"], ToggleBuildMenu),
                new Logic.Input.RadialItem("ui.road", loc["hud.road"], tools.ToggleRoad),
                new Logic.Input.RadialItem("ui.demolish", loc["hud.merge"], tools.ToggleMerge),
                new Logic.Input.RadialItem("ui.plant", loc["hud.plant"], tools.TogglePlant),
                new Logic.Input.RadialItem("ui.tech", loc["hud.tech"], () => _screens.Open(HudScreenButton.Tech)),
                new Logic.Input.RadialItem("ui.quests", loc["hud.quests"], () => _screens.Open(HudScreenButton.Quests)),
            });
        }

        private void OnSettingsChanged(Core.Config.GameSettings settings)
        {
            Celebration.Enabled = !settings.ReduceMotion;
        }
    }
}
