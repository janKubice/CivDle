#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>Podmenu nástrojů nad lištou (stejné místo i chování jako katalog budov).</summary>
    public enum ToolMenu
    {
        None,
        Zones,
        Terraform,
        Plant,
    }

    /// <summary>
    /// Dolní lišta nástrojů, které mění mapu (MonoGame <c>BuildToolButtons</c>),
    /// podmenu zón, krajiny a druhů k sázení (<c>FillToolMenu</c>) a proužek
    /// se stavem nástroje (<c>UpdateStatusLabel</c>: hláška, přepínač silnic,
    /// násobič hromadné stavby).
    ///
    /// <para>Jedna řada ikon, ne řádek slov; zóny a krajina bydlí v podmenu,
    /// ne každá vlastní ikonou. Které ikony v liště jsou, říká
    /// <see cref="HudButtons.ToolButtons"/>; modlitby a šablony otevírají
    /// vlastní obrazovku.</para>
    /// </summary>
    public sealed class ToolBarView
    {
        private readonly HudContext _hud;
        private readonly Action _toggleBuildMenu;
        private readonly Func<bool> _isBuildMenuOpen;
        private readonly Action<int, int> _startPrayer;
        private readonly VisualElement _bar;
        private readonly VisualElement _menuPanel;
        private readonly ScrollView _menuItems;
        private readonly VisualElement _status;
        private readonly Label _statusText;
        private readonly VisualElement _roadModes;
        private readonly VisualElement _batches;
        private readonly Button _roadAdd;
        private readonly Button _roadErase;
        private readonly List<(int Size, Button Button)> _batchButtons = new List<(int, Button)>();
        private readonly List<(HudToolButton Tool, Button Button)> _toolButtons = new List<(HudToolButton, Button)>();
        private readonly List<CostGrid> _menuCosts = new List<CostGrid>();
        private Button? _festival;
        private string _festivalTip = string.Empty;
        private int _statusKey = int.MinValue;

        /// <param name="startPrayer">Modlitba čeká na cíl na mapě (index, síla) — obrazovka modliteb se mezitím zavře.</param>
        public ToolBarView(HudContext hud, VisualElement root, Action toggleBuildMenu, Func<bool> isBuildMenuOpen, Action<int, int> startPrayer)
        {
            _hud = hud;
            _toggleBuildMenu = toggleBuildMenu;
            _isBuildMenuOpen = isBuildMenuOpen;
            _startPrayer = startPrayer;
            _bar = root.Q<VisualElement>("tool-bar");
            _menuPanel = root.Q<VisualElement>("tool-menu");
            _menuItems = root.Q<ScrollView>("tool-menu-items");
            UiKit.StyleScrollers(_menuItems);
            _status = root.Q<VisualElement>("status");
            _statusText = root.Q<Label>("status-text");
            _roadModes = root.Q<VisualElement>("road-modes");
            _batches = root.Q<VisualElement>("batches");

            var loc = hud.Ui.Loc;
            var tips = hud.Ui.Tooltips;
            _roadAdd = ModeButton("+", () => _hud.Tools.SetRoadErasing(false), loc["tip.road"], tips);
            _roadErase = ModeButton("−", () => _hud.Tools.SetRoadErasing(true), loc["tip.roadErase"], tips);
            _roadModes.Add(_roadAdd);
            _roadModes.Add(_roadErase);
            foreach (int size in hud.Tools.BatchSizes)
            {
                int captured = size;
                var button = ModeButton($"×{size}", () => _hud.Tools.SetBatchSize(captured), loc["tip.batch"], tips);
                _batches.Add(button);
                _batchButtons.Add((size, button));
            }

            CloseMenu();
        }

        /// <summary>Které podmenu je otevřené.</summary>
        public ToolMenu OpenMenu { get; private set; } = ToolMenu.None;

        /// <summary>Přestaví ikony lišty (odemčená funkce, změna jazyka).</summary>
        public void Rebuild()
        {
            _bar.Clear();
            _toolButtons.Clear();
            _festival = null;
            var content = _hud.Ui.Content;
            var sim = _hud.Simulation;
            var loc = _hud.Ui.Loc;
            var tips = _hud.Ui.Tooltips;

            foreach (var tool in HudButtons.ToolButtons(content, sim))
            {
                Button? button = tool switch
                {
                    HudToolButton.Build => UiKit.ToolButton(Icon("ui.build"),
                        loc["hud.build"] + '\n' + loc["tip.build"] + '\n' + loc["tip.bulkBuild"], _toggleBuildMenu, tips),
                    HudToolButton.Plant => PlantButton(),
                    HudToolButton.Road => UiKit.ToolButton(Icon("ui.road"), loc["hud.road"] + '\n' + loc["tip.road"], Exclusive(_hud.Tools.ToggleRoad), tips),
                    HudToolButton.Merge => UiKit.ToolButton(Icon("ui.demolish"), loc["hud.merge"] + '\n' + loc["tip.merge"], Exclusive(_hud.Tools.ToggleMerge), tips),
                    HudToolButton.Zones => UiKit.ToolButton(Icon("ui.zone"), loc["hud.zones"] + '\n' + loc["tip.zones"], () => ToggleMenu(ToolMenu.Zones), tips),
                    HudToolButton.Terraform => UiKit.ToolButton(Icon("ui.terraform"), loc["hud.terraform"] + '\n' + loc["tip.terraform"], () => ToggleMenu(ToolMenu.Terraform), tips),
                    HudToolButton.Festival => FestivalButton(),

                    // Modlitby jsou vlastní obrazovka: nesou volbu síly a čísla
                    // (cena vs. šance), která se do lišty nevejdou.
                    HudToolButton.Faith => UiKit.ToolButton(Icon("ui.faith"), loc["hud.faith"] + '\n' + loc["tip.faith"],
                        Exclusive(() => _hud.Ui.Screens.Push(new Screens.PrayerScreen(_hud.Ui, _hud.Simulation, _startPrayer))), tips),
                    // Šablony: jedna ikona, seznam a sdílení na vlastní obrazovce.
                    HudToolButton.Templates => UiKit.ToolButton(Icon("ui.template"), loc["hud.templates"] + '\n' + loc["tip.templates"], Exclusive(OpenTemplates), tips),
                    _ => null,
                };

                if (button != null)
                {
                    _bar.Add(button);
                    _toolButtons.Add((tool, button));
                }
            }
        }

        /// <summary>
        /// Nástroj „místo" katalogu: zavře otevřené stavební menu i podmenu,
        /// ať hráč nemá otevřený katalog budov a v ruce silnici nebo sázení
        /// (dřív menu zůstalo viset a nebylo jasné, co klik do mapy udělá).
        /// </summary>
        private Action Exclusive(Action action) => () =>
        {
            if (_isBuildMenuOpen())
            {
                _toggleBuildMenu();
            }

            CloseMenu();
            action();
        };

        /// <summary>Otevře šablony; rozdělaný nástroj se odloží (duch by zůstal pod kurzorem).</summary>
        private void OpenTemplates()
        {
            var tools = _hud.Tools;
            tools.Clear();
            _hud.Ui.Screens.Push(new Screens.TemplatesScreen(_hud.Ui, tools.ToggleTemplateCapture, tools.ToggleTemplate));
        }

        /// <summary>Zavře podmenu (Escape, otevření katalogu budov).</summary>
        public bool CloseMenu()
        {
            bool wasOpen = OpenMenu != ToolMenu.None;
            OpenMenu = ToolMenu.None;
            _menuPanel.style.display = DisplayStyle.None;
            _menuItems.Clear();
            _menuCosts.Clear();
            return wasOpen;
        }

        /// <summary>Snímek: zvýraznění aktivních nástrojů a proužek stavu.</summary>
        public void Update()
        {
            var tools = _hud.Tools;
            foreach (var (tool, button) in _toolButtons)
            {
                bool active = tool switch
                {
                    HudToolButton.Build => _isBuildMenuOpen(),
                    HudToolButton.Plant => tools.PlantMode || OpenMenu == ToolMenu.Plant,
                    HudToolButton.Road => tools.RoadToolActive,
                    HudToolButton.Merge => tools.MergeMode,
                    HudToolButton.Zones => tools.ZoneMode || OpenMenu == ToolMenu.Zones,
                    HudToolButton.Terraform => tools.TerraformIndex >= 0 || OpenMenu == ToolMenu.Terraform,
                    _ => false,
                };
                button.EnableInClassList("civ-active", active);
            }

            if (_menuCosts.Count > 0)
            {
                bool cues = _hud.Ui.Settings.Current.ColorCues;
                foreach (var cost in _menuCosts)
                {
                    cost.Refresh(_hud.Simulation, cues);
                }
            }

            UpdateStatus();
        }

        /// <summary>Slavnost: dostupnost a odpočet v bublině (nízká frekvence).</summary>
        public void RefreshSlow()
        {
            if (_festival == null)
            {
                return;
            }

            var (enabled, tooltip) = HudText.Festival(_hud.Ui.Loc, _hud.Simulation);
            _festival.SetEnabled(enabled);
            _festivalTip = tooltip;
        }

        private void UpdateStatus()
        {
            var tools = _hud.Tools;

            // Hláška se skládá z textů — přepočítá se jen při změně stavu nástroje.
            int key = HashCode.Combine(
                HashCode.Combine(tools.SelectedBuilding, tools.GhostX, tools.GhostY, tools.GhostResult, tools.GhostVisible),
                HashCode.Combine(tools.BulkPlan.Count, tools.BulkBuildable, tools.RoadGhostPath.Count, tools.RoadGhostBuildable, tools.RoadEraseMode),
                HashCode.Combine(tools.MergeMode, tools.MergeGhostActive, tools.TerraformIndex, tools.PlantMode, tools.ZoneMode, tools.MovingBuildingIndex),
                HashCode.Combine(tools.TemplateCaptureMode, tools.ActiveTemplate, tools.TemplatePlaceable, tools.RoadToolActive, tools.BatchSize, tools.AffordableCount));
            if (key == _statusKey)
            {
                return;
            }

            _statusKey = key;
            var view = ToolStatus.Describe(_hud.Ui.Content, _hud.Ui.Loc, _hud.Simulation, tools);
            _status.style.display = view.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!view.Visible)
            {
                return;
            }

            HudViews.Apply(_statusText, view.Line);
            _roadModes.style.display = view.ShowRoadModes ? DisplayStyle.Flex : DisplayStyle.None;
            _roadAdd.EnableInClassList("civ-selected", !tools.RoadEraseMode);
            _roadErase.EnableInClassList("civ-selected", tools.RoadEraseMode);

            _batches.style.display = view.ShowBatches ? DisplayStyle.Flex : DisplayStyle.None;
            if (view.ShowBatches)
            {
                int affordable = tools.AffordableCount;
                foreach (var (size, button) in _batchButtons)
                {
                    button.EnableInClassList("civ-selected", size == tools.BatchSize);
                    // Zšedne, na co hráč nemá — ať se nediví, že ×25 položí tři kusy.
                    button.style.opacity = affordable >= size ? 1f : 0.45f;
                }
            }
        }

        private Button PlantButton()
        {
            var loc = _hud.Ui.Loc;
            bool manySpecies = HudButtons.UnlockedPlantSpecies(_hud.Ui.Content, _hud.Simulation).Count > 1;
            return UiKit.ToolButton(
                Icon("ui.plant"),
                loc["hud.plant"] + '\n' + loc["tip.plant"] + (manySpecies ? '\n' + loc["tip.plantSpecies"] : string.Empty),
                manySpecies ? () => ToggleMenu(ToolMenu.Plant) : Exclusive(_hud.Tools.TogglePlant),
                _hud.Ui.Tooltips);
        }

        private Button FestivalButton()
        {
            var loc = _hud.Ui.Loc;
            var boost = _hud.Ui.Content.Gameplay.Boost;
            string description = loc["hud.festival"] + '\n' + loc.Format("tip.festival",
                boost.Multiplier.ToString("0.#"), boost.DurationSeconds, boost.CooldownSeconds);
            var button = new Button(() => _hud.Simulation.TryStartBoost());
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-tool-button");
            button.AddToClassList("civ-warning");
            if (Icon("ui.festival") is { } icon)
            {
                button.Add(UiKit.Icon(icon, UiKit.IconButtonSize - 14f));
            }
            else
            {
                button.text = "!";
            }

            _hud.Ui.Tooltips.Attach(button, () => description + (_festivalTip.Length > 0 ? "\n" + _festivalTip : string.Empty));
            _festival = button;
            RefreshSlow();
            return button;
        }

        /// <summary>Otevře podmenu, nebo ho zavře, když už je otevřené to samé (přepínač, ne jednosměrka).</summary>
        public void ToggleMenu(ToolMenu menu)
        {
            if (OpenMenu == menu)
            {
                CloseMenu();
                return;
            }

            if (_isBuildMenuOpen())
            {
                _toggleBuildMenu(); // dvě otevřená menu nad sebou = neprůhledný spodek obrazovky
            }

            OpenMenu = menu;
            _menuPanel.style.display = DisplayStyle.Flex;
            Fill(menu);
        }

        private void Fill(ToolMenu menu)
        {
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            var sim = _hud.Simulation;
            _menuItems.Clear();
            _menuCosts.Clear();
            switch (menu)
            {
                case ToolMenu.Plant:
                    var species = content.Gameplay.Planting.Species;
                    foreach (int index in HudButtons.UnlockedPlantSpecies(content, sim))
                    {
                        int captured = index;
                        var kind = species[index];
                        string yields = kind.Amount > 0
                            ? $"+{kind.Amount} {loc[content.Resources[kind.ResourceIndex].NameKey]}"
                            : string.Empty;
                        string icon = Icon($"node.{kind.Id}") != null ? $"node.{kind.Id}" : "node.tree";
                        AddItem(icon, loc[kind.NameKey], () => SelectPlantSpecies(captured), kind.Cost, yields,
                            loc[kind.NameKey] + (yields.Length > 0 ? "\n" + yields : string.Empty));
                    }

                    break;

                case ToolMenu.Zones:
                    for (int z = 0; z < content.ZoneTypes.Count; z++)
                    {
                        int typeIndex = z;
                        var zone = content.ZoneTypes[z];
                        var names = new List<string>();
                        foreach (int building in zone.BuildingIndices)
                        {
                            names.Add(loc[content.Buildings[building].NameKey]);
                        }

                        string list = string.Join(", ", names);
                        AddItem("ui.zone", loc[zone.NameKey], () => _hud.Tools.ToggleZone(typeIndex), null, list,
                            loc.Format("tip.zone", list));
                    }

                    break;

                case ToolMenu.Terraform:
                    foreach (int actionIndex in HudButtons.UnlockedTerraformActions(content, sim))
                    {
                        var action = content.Terraform[actionIndex];
                        int captured = actionIndex;
                        AddItem("ui.terraform", loc[action.NameKey], () => _hud.Tools.ToggleTerraform(captured), action.Cost,
                            string.Empty, loc[action.DescriptionKey]);
                    }

                    break;
            }
        }

        /// <summary>
        /// Karta podmenu jako v katalogu budov: ikona a jméno, cena jako mřížka
        /// surovin (chybějící červeně) a krátký řádek, co volba dá. Dřív jen
        /// tlačítko se slovem a cena schovaná v bublině.
        /// </summary>
        private void AddItem(string iconId, string text, Action activate,
            IReadOnlyList<Core.Content.ResourceAmount>? cost, string detail, string tooltip)
        {
            var button = new Button(() =>
            {
                activate();
                CloseMenu(); // otevřené menu by překáželo přesně v tom, co si hráč vybral dělat
            });
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-build-item");

            var head = new VisualElement();
            head.AddToClassList("civ-build-head");
            if (Icon(iconId) is { } icon)
            {
                head.Add(UiKit.Icon(icon, 34f));
            }

            head.Add(UiKit.Label(text, "civ-build-name"));
            button.Add(head);

            if (cost != null && cost.Count > 0)
            {
                var grid = new CostGrid(_hud.Ui, cost);
                button.Add(grid.Root);
                _menuCosts.Add(grid);
            }

            if (detail.Length > 0)
            {
                button.Add(UiKit.Label(detail, "civ-build-effect"));
            }

            button.Query<VisualElement>().ForEach(child =>
            {
                if (child != button)
                {
                    child.pickingMode = PickingMode.Ignore;
                }
            });

            _hud.Ui.Tooltips.Attach(button, tooltip);
            _menuItems.Add(button);
        }

        /// <summary>Vybere druh a rovnou zapne sázení — hráč chtěl sázet, ne listovat.</summary>
        private void SelectPlantSpecies(int speciesIndex)
        {
            _hud.Simulation.SelectPlantSpecies(speciesIndex);
            if (!_hud.Tools.PlantMode)
            {
                _hud.Tools.TogglePlant();
            }
        }

        private UnityEngine.Sprite? Icon(string id) => _hud.Ui.Icon(id);

        private static Button ModeButton(string text, Action onClick, string tooltip, Controls.Tooltips tips)
        {
            var button = UiKit.SmallButton(text, onClick, tooltip, tips);
            button.AddToClassList("civ-mode-button");
            return button;
        }
    }
}
