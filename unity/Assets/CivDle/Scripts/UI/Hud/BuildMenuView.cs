#nullable enable
using System.Collections.Generic;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Vyskakovací stavební katalog nad lištou nástrojů (MonoGame
    /// <c>_buildMenuPanel</c>): hledání, záložky kategorií a řada budov.
    /// Každá budova ukazuje rovnou, co dělá a co potřebuje — hráč vybírá
    /// z řady ikon a bez toho by musel najet na každou zvlášť.
    ///
    /// <para>Obsah (co je stavitelné, hledání) řeší <see cref="BuildCatalog"/>;
    /// tady se jen skládají karty: ikona a jméno, cena jako mřížka surovin
    /// (<see cref="CostGrid"/> - červeně jen ta, která chybí), co budova
    /// dělá a co potřebuje. Barvy se obnovují každý snímek, ale styl se
    /// přepíše jen při změně.</para>
    /// </summary>
    public sealed class BuildMenuView
    {
        private readonly HudContext _hud;
        private readonly BuildCatalog _catalog;
        private readonly VisualElement _panel;
        private readonly TextField _search;
        private readonly VisualElement _tabs;
        private readonly ScrollView _items;
        private readonly List<Item> _buttons = new List<Item>();
        private int _selected = -2;

        public BuildMenuView(HudContext hud, VisualElement root)
        {
            _hud = hud;
            _catalog = new BuildCatalog(hud.Ui.Content, hud.Ui.Loc);
            _panel = root.Q<VisualElement>("build-menu");
            _search = root.Q<TextField>("build-search");
            _tabs = root.Q<VisualElement>("build-categories");
            _items = root.Q<ScrollView>("build-items");
            UiKit.StyleScrollers(_items);
            _search.RegisterValueChangedCallback(evt =>
            {
                _catalog.Search(evt.newValue, _hud.Simulation);
                Populate();
            });
            SetOpen(false);
        }

        /// <summary>Je katalog otevřený?</summary>
        /// <summary>Nejširší menu (px rozhraní) — víc karet vedle sebe už oko nepřehlédne.</summary>
        public const float MaxWidth = 1180f;

        /// <summary>Nejužší menu — aspoň tři karty vedle sebe.</summary>
        public const float MinWidth = 560f;

        /// <summary>
        /// Kolik místa na každé straně menu patří panelům u okraje (úkoly vlevo,
        /// karta města, odbočky a minimapa vpravo).
        /// </summary>
        public const float SideReserve = 330f;

        public bool IsOpen { get; private set; }

        /// <summary>
        /// Pevná šířka podle obrazovky, ne podle počtu budov v kategorii: dřív
        /// menu s každou záložkou měnilo šířku i výšku (víc surovin, posuvník)
        /// a skákalo pod rukou. Výška je pevná v hud.uss (karty i řada).
        /// </summary>
        /// <param name="hudWidth">Šířka HUD (px rozhraní).</param>
        /// <param name="rightReserve">
        /// Kolik místa u pravého okraje zabírají panely dole (odbočky vedle
        /// minimapy v nízkém okně); menu je uprostřed, takže platí pro obě strany.
        /// </param>
        public void Layout(float hudWidth, float rightReserve)
        {
            if (float.IsNaN(hudWidth) || hudWidth <= 0f)
            {
                return;
            }

            float reserve = UnityEngine.Mathf.Max(SideReserve, rightReserve);
            _panel.style.width = UnityEngine.Mathf.Clamp(hudWidth - 2f * reserve, MinWidth, MaxWidth);
        }

        /// <summary>Budovy, které katalog teď ukazuje (smoke, testy).</summary>
        public IReadOnlyList<int> Items => _catalog.Items;

        /// <summary>Otevře / zavře katalog (stav drží i tlačítko „Stavět").</summary>
        public void SetOpen(bool open)
        {
            IsOpen = open;
            _panel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!open)
            {
                _hud.Ui.Tooltips.HideAll();
            }
        }

        /// <summary>
        /// Přestaví katalog podle toho, co je stavitelné (odemčení, Vzestup,
        /// splněný Velký cíl odemkl pomník, změna jazyka).
        /// </summary>
        public void Refresh()
        {
            _catalog.Refresh(_hud.Simulation);
            PopulateTabs();
            Populate();
        }

        /// <summary>Otevře záložku dané budovy (průvodce „Ukaž mi").</summary>
        public void ShowCategoryOf(int defIndex)
        {
            if (_search.value.Length > 0)
            {
                _search.SetValueWithoutNotify(string.Empty);
                _catalog.Search(string.Empty, _hud.Simulation);
            }

            _catalog.SelectCategory(_hud.Ui.Content.Buildings[defIndex].Category, _hud.Simulation);
            PopulateTabs();
            Populate();
        }

        /// <summary>Hledání (smoke test nemá klávesnici).</summary>
        public int Search(string query)
        {
            _search.value = query;
            return _catalog.Items.Count;
        }

        /// <summary>Snímek: dostupnost cen, zvýraznění vybrané budovy.</summary>
        public void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            var sim = _hud.Simulation;
            bool cues = _hud.Ui.Settings.Current.ColorCues;
            int selected = _hud.Tools.SelectedBuilding;
            bool selectionChanged = selected != _selected;
            _selected = selected;

            foreach (var item in _buttons)
            {
                // Mřížka ceny obarví jen tu surovinu, která chybí; karta celá zešedne.
                bool affordable = item.Cost.Refresh(sim, cues);
                if (affordable != item.Affordable)
                {
                    item.Affordable = affordable;
                    item.Button.EnableInClassList("civ-unaffordable", !affordable);
                }

                if (selectionChanged)
                {
                    item.Button.EnableInClassList("civ-selected", item.DefIndex == selected);
                }
            }
        }

        /// <summary>Řádky „chce sídlo Metropole: 123/300" — sídlo mezitím roste (nízká frekvence).</summary>
        public void RefreshSlow()
        {
            if (!IsOpen)
            {
                return;
            }

            foreach (var item in _buttons)
            {
                if (item.Rank != null && _catalog.RankLine(item.DefIndex, _hud.Simulation) is { } rank)
                {
                    HudViews.Apply(item.Rank, rank);
                }
            }
        }

        private void PopulateTabs()
        {
            _tabs.Clear();
            var loc = _hud.Ui.Loc;
            foreach (string category in _catalog.Categories)
            {
                string captured = category;
                var tab = new Button(() =>
                {
                    _catalog.SelectCategory(captured, _hud.Simulation);
                    PopulateTabs();
                    Populate();
                })
                {
                    text = loc[$"category.{category}"],
                };
                tab.AddToClassList("civ-button");
                tab.AddToClassList("civ-build-tab");
                tab.EnableInClassList("civ-selected", category == _catalog.SelectedCategory && !_catalog.IsSearching);
                _tabs.Add(tab);
            }
        }

        private void Populate()
        {
            _items.Clear();
            _buttons.Clear();
            _selected = -2;
            foreach (int defIndex in _catalog.Items)
            {
                var item = CreateItem(defIndex);
                _items.Add(item.Button);
                _buttons.Add(item);
            }

            Update();
            RefreshSlow();
        }

        private Item CreateItem(int defIndex)
        {
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            var def = content.Buildings[defIndex];
            var button = new Button(() => _hud.Tools.ToggleBuilding(defIndex));
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-build-item");

            // Hlava karty: ikona a jméno vedle sebe.
            var head = new VisualElement();
            head.AddToClassList("civ-build-head");
            var sprite = _hud.Ui.Icon($"building.{def.Id}");
            if (sprite != null)
            {
                head.Add(UiKit.Icon(sprite, 34f));
            }

            head.Add(UiKit.Label(loc[def.NameKey], "civ-build-name"));
            button.Add(head);

            // Cena jako mřížka: ikona, počet, jméno suroviny.
            var cost = new CostGrid(_hud.Ui, def.BuildCost);
            button.Add(cost.Root);

            string effect = BuildingSummary.Effect(content, loc, def);
            if (effect.Length > 0)
            {
                button.Add(UiKit.Label(effect, "civ-build-effect"));
            }

            string needs = BuildingSummary.Needs(content, loc, def);
            if (needs.Length > 0)
            {
                button.Add(UiKit.Label(loc.Format("hud.build.needs", needs), "civ-build-needs"));
            }

            Label? rank = null;
            if (BuildingSummary.RequiredRank(content, def) != null)
            {
                rank = UiKit.Label(string.Empty, "civ-build-needs");
                button.Add(rank);
            }

            button.Query<VisualElement>().ForEach(child =>
            {
                if (child != button)
                {
                    child.pickingMode = PickingMode.Ignore;
                }
            });

            // Popis se skládá z definice — nová budova v JSON má vysvětlení hned.
            _hud.Ui.Tooltips.Attach(button, () => BuildingSummary.Describe(_hud.Ui.Content, _hud.Ui.Loc, def));
            return new Item(defIndex, button, cost, rank);
        }

        private sealed class Item
        {
            public Item(int defIndex, Button button, CostGrid cost, Label? rank)
            {
                DefIndex = defIndex;
                Button = button;
                Cost = cost;
                Rank = rank;
            }

            public int DefIndex { get; }

            public Button Button { get; }

            public CostGrid Cost { get; }

            public Label? Rank { get; }

            /// <summary>Naposledy zobrazená dostupnost (null = ještě nezobrazeno).</summary>
            public bool? Affordable { get; set; }
        }
    }
}
