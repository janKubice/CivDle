#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Pravý dolní blok nad minimapou: čas, pohledy a odbočky do obrazovek ve
    /// čtyřech koších podle otázky, kterou si hráč klade (co vidím, co město
    /// chce, kam se posouvám, co se stalo). Převod MonoGame
    /// <c>BuildScreenButtons</c>.
    ///
    /// <para>Které odbočky v bloku jsou, říká <see cref="HudButtons"/>;
    /// otevřít jdou jen ty, jejichž obrazovky už existují
    /// (<see cref="HudScreens.CanOpen"/>). Ikony nesou odznak „kolik toho
    /// čeká" a písmeno zkratky — zkratka, o které se hráč nedozví, je tajemství.</para>
    /// </summary>
    public sealed class ScreenButtonsView
    {
        private readonly HudContext _hud;
        private readonly HudScreens _screens;
        private readonly OverlayToggles _toggles;
        private readonly Action<HudScreenButton> _onPressed;
        private readonly VisualElement _panel;
        private readonly Dictionary<HudScreenButton, Entry> _entries = new Dictionary<HudScreenButton, Entry>();
        private readonly List<VisualElement> _grids = new List<VisualElement>();
        private readonly List<int> _sectionCounts = new List<int>();

        /// <summary>Šířka jedné buňky mřížky (tlačítko 46 px + mezera 6 px + rezerva).</summary>
        public const float CellWidth = 53f;

        /// <summary>Kolik ikon je v řadě (5 = stejně široké jako karta města; v nízkém okně víc, ať je blok nižší).</summary>
        public int Columns { get; private set; } = 5;

        /// <summary>
        /// Kompaktní blok pro nízká okna: všechny ikony v jedné mřížce bez
        /// nadpisů košů (pořadí košů zůstává). Nadpisy berou na 768p přes
        /// sto pixelů, které pak chybí zprávám.
        /// </summary>
        public bool Compact { get; private set; }

        private bool _galaxyOpen;

        public ScreenButtonsView(HudContext hud, VisualElement root, HudScreens screens, OverlayToggles toggles, Action<HudScreenButton> onPressed)
        {
            _hud = hud;
            _screens = screens;
            _toggles = toggles;
            _onPressed = onPressed;
            _panel = root.Q<VisualElement>("screen-buttons");
        }

        /// <summary>Přestaví blok (odemčená funkce, změna jazyka).</summary>
        public void Rebuild(bool galaxyOpen)
        {
            _galaxyOpen = galaxyOpen;
            _panel.Clear();
            _entries.Clear();
            _grids.Clear();
            _sectionCounts.Clear();
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            VisualElement? grid = null;
            HudSection? section = null;
            foreach (var (buttonSection, button) in HudButtons.ScreenButtons(content, _hud.Simulation, galaxyOpen))
            {
                if (!IsAvailable(button))
                {
                    continue;
                }

                if (section != buttonSection)
                {
                    // Počty po koších vždy (odhad výšky obou podob z nich vychází,
                    // jinak by se kompaktní a plná podoba přepínaly donekonečna).
                    section = buttonSection;
                    _sectionCounts.Add(0);
                    if (!Compact || grid == null)
                    {
                        if (!Compact)
                        {
                            _panel.Add(UiKit.Label(loc[SectionKey(buttonSection)], "civ-section-label"));
                        }

                        grid = new VisualElement();
                        grid.AddToClassList("civ-icon-grid");
                        grid.style.width = Columns * CellWidth;
                        _panel.Add(grid);
                        _grids.Add(grid);
                    }
                }

                var entry = Create(button);
                grid!.Add(entry.Root);
                _sectionCounts[_sectionCounts.Count - 1]++;
                _entries[button] = entry;
            }

            Refresh();
        }

        /// <summary>Přestaví mřížky na jiný počet sloupců a podobu (rozvržení pravého sloupce).</summary>
        public void SetLayout(int columns, bool compact)
        {
            if (compact != Compact)
            {
                Compact = compact;
                Columns = columns;
                Rebuild(_galaxyOpen);
                return;
            }

            if (columns == Columns)
            {
                return;
            }

            Columns = columns;
            foreach (var grid in _grids)
            {
                grid.style.width = columns * CellWidth;
            }
        }

        /// <summary>
        /// Odhad výšky bloku pro daný počet sloupců (px): řady ikon a nadpisy
        /// košů. Počítá se z počtů, ne z rozvržení, aby se volba sloupců
        /// nehoupala mezi dvěma stavy.
        /// </summary>
        public float EstimateHeight(int columns, bool compact)
        {
            // Naměřeno na snímcích HUD: řada ikon i s mezerou 58 px, nadpis koše 30 px.
            const float row = 58f;
            const float label = 30f;
            const float padding = 28f;
            float height = padding;
            if (compact)
            {
                int total = 0;
                foreach (int count in _sectionCounts)
                {
                    total += count;
                }

                return height + row * ((total + columns - 1) / columns);
            }

            foreach (int count in _sectionCounts)
            {
                height += label + row * ((count + columns - 1) / columns);
            }

            return height;
        }

        /// <summary>Odznaky, rychlost a zvýraznění zapnutých překryvů (nízká frekvence).</summary>
        public void Refresh()
        {
            var sim = _hud.Simulation;
            var content = _hud.Ui.Content;
            SetBadge(HudScreenButton.Quests, HudBadges.RemainingQuests(content, sim), UiPalette.PanelAccent);
            SetBadge(HudScreenButton.Contracts, HudBadges.ReadyContracts(sim), UiPalette.PanelGood);
            SetBadge(HudScreenButton.Tech, HudBadges.AffordableTechs(content, sim), UiPalette.PanelAccent);
            SetBadge(HudScreenButton.Election, HudBadges.ElectionDot(sim), UiPalette.Panel);

            var overlays = _toggles;
            SetActive(HudScreenButton.Bottlenecks, overlays.Bottlenecks);
            SetActive(HudScreenButton.Network, overlays.Network >= 0);
            SetActive(HudScreenButton.Subsea, overlays.Subsea);

            if (_entries.TryGetValue(HudScreenButton.Speed, out var speed))
            {
                var game = _hud.Speed;
                string icon = game.IsPaused ? "ui.pause" : game.Multiplier > 1.0 ? "ui.fast" : "ui.play";
                if (speed.IconId != icon)
                {
                    speed.IconId = icon;
                    speed.Icon!.style.backgroundImage = _hud.Ui.Icon(icon) is { } sprite ? new StyleBackground(sprite) : StyleKeyword.None;
                }

                // Násobič v rohu: pro 2× i 3× je tatáž ikona „rychle".
                int multiplier = game.IsPaused || game.Multiplier <= 1.0 ? 0 : (int)Math.Round(game.Multiplier);
                SetBadge(HudScreenButton.Speed, multiplier, UiPalette.PanelAccent);
                speed.Button.EnableInClassList("civ-warning", game.IsPaused);
            }
        }

        /// <summary>Jde odbočku v téhle fázi převodu otevřít?</summary>
        private bool IsAvailable(HudScreenButton button) => button switch
        {
            HudScreenButton.Speed or HudScreenButton.Home or HudScreenButton.Bottlenecks
                or HudScreenButton.Network or HudScreenButton.Subsea => true,
            _ => _screens.CanOpen(button),
        };

        private Entry Create(HudScreenButton button)
        {
            var loc = _hud.Ui.Loc;
            var (iconId, tooltip) = Describe(button);
            var tool = UiKit.ToolButton(_hud.Ui.Icon(iconId), tooltip, () => _onPressed(button), _hud.Ui.Tooltips, Fallback(button));
            var root = new VisualElement();
            root.AddToClassList("civ-badged");
            root.Add(tool);

            var badge = new Label { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("civ-badge");
            badge.style.display = DisplayStyle.None;
            root.Add(badge);

            if (KeyAction(button) is { } action)
            {
                var key = _hud.Ui.Profile.Keys.KeyFor(action);
                if (key != GameKey.None)
                {
                    var hint = new Label(key.ToString()) { pickingMode = PickingMode.Ignore };
                    hint.AddToClassList("civ-key-hint");
                    root.Add(hint);
                }
            }

            VisualElement? icon = tool.childCount > 0 ? tool[0] : null;
            return new Entry(root, tool, badge, icon, iconId);
        }

        private (string Icon, string Tooltip) Describe(HudScreenButton button)
        {
            var loc = _hud.Ui.Loc;
            string Tip(string name, string tip) => loc[name] + '\n' + loc[tip];
            return button switch
            {
                HudScreenButton.Speed => ("ui.play", loc["tip.speed"]),
                HudScreenButton.Home => ("ui.home", Tip("hud.backToCity", "tip.backToCity")),
                HudScreenButton.Bottlenecks => ("ui.inspector", Tip("hud.bottlenecks", "tip.bottlenecks")),
                HudScreenButton.Network => ("ui.power", OverlayNetworks.Count(_hud.Ui.Content) > 1
                    ? Tip("hud.networkOverlay", "tip.networkOverlay")
                    : Tip("hud.powerOverlay", "tip.powerOverlay")),
                HudScreenButton.Subsea => ("ui.subsea", Tip("hud.subseaOverlay", "tip.subseaOverlay")),
                HudScreenButton.Settlements => ("ui.settlements", Tip("hud.settlements", "tip.settlements")),
                HudScreenButton.Quests => ("ui.quests", Tip("hud.quests", "tip.quests")),
                HudScreenButton.Contracts => ("ui.contracts", Tip("hud.contracts", "tip.contracts")),
                HudScreenButton.Governor => ("ui.governor", Tip("hud.governor", "tip.governor")),
                HudScreenButton.Frontier => ("ui.frontier", Tip("hud.frontier", "tip.frontierPanel")),
                HudScreenButton.Tech => ("ui.tech", Tip("hud.tech", "tip.tech")),
                HudScreenButton.Ascend => ("ui.ascend", Tip("hud.ascend", "tip.ascend")),
                HudScreenButton.GrandWork => ("ui.grandwork", Tip("hud.grandwork", "grandwork.desc")),
                HudScreenButton.Legacy => ("ui.legacy", Tip("hud.legacy", "legacy.desc")),
                HudScreenButton.Orbit => ("orbit.planet", Tip("hud.orbit", "tip.orbit")),
                HudScreenButton.Galaxy => ("ui.galaxy", Tip("hud.galaxy", "tip.galaxy")),
                HudScreenButton.Figures => ("ui.figures", Tip("figures.title", "tip.figures")),
                HudScreenButton.Doctrines => ("ui.doctrines", Tip("doctrines.title", "tip.doctrines")),
                HudScreenButton.Stats => ("ui.stats", Tip("hud.stats", "tip.stats")),
                HudScreenButton.Carillon => ("ui.carillon", Tip("carillon.title", "tip.carillon")),
                HudScreenButton.Chains => ("ui.chains", Tip("menu.chains", "tip.chains")),
                HudScreenButton.ChroniclePage => ("ui.chronicle", Tip("chronicle.page.title", "tip.chroniclePage")),
                HudScreenButton.Achievements => ("ui.trophy", Tip("hud.achievements", _hud.Ui.IsDemo ? "demo.locked" : "tip.achievements")),
                HudScreenButton.Leaderboards => ("ui.leaderboard", Tip("hud.leaderboards", _hud.Ui.IsDemo ? "demo.locked" : "board.title")),
                HudScreenButton.Election => ("ui.vote", Tip("hud.election", "tip.election")),
                HudScreenButton.Chronicle => ("ui.chronicle", Tip("menu.chronicle", "tip.chronicle")),
                _ => ("ui.play", string.Empty),
            };
        }

        private static string Fallback(HudScreenButton button) => button.ToString().Substring(0, 1);

        /// <summary>Akce, jejíž klávesa se na tlačítku ukazuje (přenastavitelná — čte se z KeyMap).</summary>
        private static GameAction? KeyAction(HudScreenButton button) => button switch
        {
            HudScreenButton.Bottlenecks => GameAction.Bottlenecks,
            HudScreenButton.Network => GameAction.PowerOverlay,
            HudScreenButton.Subsea => GameAction.SubseaOverlay,
            HudScreenButton.Settlements => GameAction.OpenSettlements,
            HudScreenButton.Quests => GameAction.OpenQuests,
            HudScreenButton.Tech => GameAction.OpenTech,
            HudScreenButton.Ascend => GameAction.OpenAscend,
            HudScreenButton.Chains => GameAction.OpenChains,
            _ => null,
        };

        private static string SectionKey(HudSection section) => section switch
        {
            HudSection.View => "hud.section.view",
            HudSection.City => "hud.section.city",
            HudSection.Progress => "hud.section.progress",
            _ => "hud.section.records",
        };

        private void SetBadge(HudScreenButton button, int count, Rgba color)
        {
            if (!_entries.TryGetValue(button, out var entry) || entry.BadgeCount == count)
            {
                return;
            }

            entry.BadgeCount = count;
            entry.Badge.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            entry.Badge.text = count > 99 ? "99+" : count.ToString();
            entry.Badge.style.backgroundColor = UiKit.Color(color);
        }

        private void SetActive(HudScreenButton button, bool active)
        {
            if (_entries.TryGetValue(button, out var entry))
            {
                entry.Button.EnableInClassList("civ-active", active);
            }
        }

        private sealed class Entry
        {
            public Entry(VisualElement root, Button button, Label badge, VisualElement? icon, string iconId)
            {
                Root = root;
                Button = button;
                Badge = badge;
                Icon = icon;
                IconId = iconId;
            }

            public VisualElement Root { get; }

            public Button Button { get; }

            public Label Badge { get; }

            public VisualElement? Icon { get; }

            public string IconId { get; set; }

            public int BadgeCount { get; set; } = -1;
        }
    }
}
