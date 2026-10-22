#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Výrobní řetězce (převod MonoGame <c>ChainsScreen</c>): odkud se která
    /// surovina bere a kam jde. Otočený pohled pro hráče, kterému dojdou
    /// prkna a neví, <b>co postavit</b> — začni u toho, co potřebuješ.
    ///
    /// <para>Ukazují se i <b>zamčené</b> budovy, jen ztlumeně: skrýt je by
    /// znamenalo odpovědět „tuhle surovinu nikdo nevyrábí", což je lež.
    /// Nic nemění; pohled odvozuje <see cref="ProductionChains"/>.</para>
    ///
    /// <para>Hledání (i podle jména budovy — hráč často neví, jak se surovina
    /// jmenuje, ale ví, že ji dělá pila) překresluje jen seznam: pole se při
    /// psaní nepřestavuje, jinak by ztratilo kurzor.</para>
    /// </summary>
    public sealed class ChainsScreen : DialogScreen
    {
        private const float PanelWidth = 720f;

        private readonly Simulation? _simulation;
        private readonly ProductionChains _chains;
        private readonly TextField _searchField;
        private SearchIndex _search = new SearchIndex(Array.Empty<string>());
        private VisualElement? _list;

        /// <summary>Kterou surovinu si hráč prohlíží; −1 = seznam.</summary>
        private int _selected = -1;

        /// <param name="simulation">
        /// Rozehraná hra, nebo <c>null</c> z hlavního menu — jen kvůli „tohle už
        /// umíš"; bez ní se ukáže celý strom bez zámků.
        /// </param>
        public ChainsScreen(UiContext ui, Simulation? simulation = null)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            _chains = new ProductionChains(ui.Content);
            _searchField = new TextField { name = "chains-search" };
            _searchField.style.width = 260f;
            _searchField.RegisterValueChangedCallback(evt => Search(evt.newValue));
            Rebuild();
        }

        /// <summary>Escape vede o krok zpět: z detailu suroviny na seznam, ze seznamu ven.</summary>
        public override bool HandleEscape()
        {
            if (_selected >= 0)
            {
                ShowList();
                return true;
            }

            return base.HandleEscape();
        }

        public override void OnLanguageChanged()
        {
            RebuildSearchIndex();
            base.OnLanguageChanged();
        }

        /// <summary>Kolik surovin hledání nechá (testy a smoke nemají klávesnici).</summary>
        internal int Search(string query)
        {
            _search.Search(query);
            FillList();
            return _search.IsFiltering ? _search.MatchCount : Ui.Content.Resources.Count;
        }

        /// <summary>Rozklikne surovinu (tlačítko, testy).</summary>
        internal void ShowResource(int resourceIndex)
        {
            _selected = resourceIndex;
            Rebuild();
        }

        private void ShowList()
        {
            _selected = -1;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["chains.title"], loc[_selected < 0 ? "chains.hint" : "chains.backHint"]);
            var scroll = RememberScroll(560f, _selected < 0 ? "list" : "detail");
            if (_selected < 0)
            {
                if (_search.Count != Ui.Content.Resources.Count)
                {
                    RebuildSearchIndex();
                }

                var row = new VisualElement();
                row.AddToClassList("civ-picker");
                row.Add(UiKit.Label(loc["search.label"]));
                row.Add(_searchField);
                Body.Add(row);
                _list = scroll;
                FillList();
            }
            else
            {
                _list = null;
                Detail(scroll, _selected);
                AddButton(loc["chains.back"], ShowList);
            }

            Body.Add(scroll);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Rejstřík z jmen surovin i budov, které je vyrábějí — hráč často neví,
        /// jak se surovina jmenuje, ale ví, že ji dělá pila.
        /// </summary>
        private void RebuildSearchIndex()
        {
            var loc = Ui.Loc;
            var resources = Ui.Content.Resources;
            var entries = new string[resources.Count];
            for (int i = 0; i < resources.Count; i++)
            {
                var text = new StringBuilder(loc[resources[i].NameKey]);
                foreach (var step in _chains.ProducersOf(i))
                {
                    text.Append(' ').Append(loc[Ui.Content.Buildings[step.BuildingIndex].NameKey]);
                }

                entries[i] = text.ToString();
            }

            _search = new SearchIndex(entries);
            _search.Search(_searchField.value ?? string.Empty);
        }

        /// <summary>Všechny (nebo hledané) suroviny jako řádky.</summary>
        private void FillList()
        {
            if (_list is not { } list)
            {
                return;
            }

            list.Clear();
            var loc = Ui.Loc;
            var resources = Ui.Content.Resources;
            for (int i = 0; i < resources.Count; i++)
            {
                if (_search.IsFiltering && !_search.IsMatch(i))
                {
                    continue;
                }

                int captured = i;
                var row = Row(list);
                if (Ui.Icon($"icon.{resources[i].Id}") is { } icon)
                {
                    var image = UiKit.Icon(icon, 20f);
                    image.style.marginRight = 8f;
                    row.Add(image);
                }

                Cell(row, loc[resources[i].NameKey], 200f, UiPalette.Text);

                // Rovnou v seznamu je vidět, jestli se surovina vyrábí, nebo
                // sbírá — nejčastější otázka nemá potřebovat proklik.
                bool raw = _chains.IsRaw(captured);
                Cell(row, raw ? loc["chains.raw"] : loc.Format("chains.madeBy", _chains.ProducersOf(captured).Count),
                    220f, raw ? UiPalette.Accent : UiPalette.TextDim);
                SmallButton(row, loc["chains.show"], () => ShowResource(captured));
            }
        }

        /// <summary>Detail jedné suroviny: kdo ji dělá, z čeho, a kdo ji spotřebuje.</summary>
        private void Detail(VisualElement box, int resourceIndex)
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            Line(box, loc[content.Resources[resourceIndex].NameKey], UiPalette.TextBright);
            if (_chains.IsRaw(resourceIndex))
            {
                Line(box, loc["chains.rawHint"], UiPalette.Accent);
            }
            else
            {
                var ingredients = _chains.IngredientsOf(resourceIndex, content);
                if (ingredients.Count > 0)
                {
                    Line(box, loc.Format("chains.needs", string.Join(", ", ingredients.Select(r => loc[content.Resources[r].NameKey]))), UiPalette.Warn);
                }

                AddSteps(box, loc["chains.producers"], _chains.ProducersOf(resourceIndex));
            }

            AddSteps(box, loc["chains.consumers"], _chains.ConsumersOf(resourceIndex));
        }

        private void AddSteps(VisualElement box, string caption, IReadOnlyList<ChainStep> steps)
        {
            var loc = Ui.Loc;
            Header(box, caption);
            if (steps.Count == 0)
            {
                Line(box, loc["chains.none"], UiPalette.TextDim);
                return;
            }

            foreach (var step in steps)
            {
                var def = Ui.Content.Buildings[step.BuildingIndex];

                // Zamčené ztlumeně, ne skrytě.
                bool known = _simulation is null || _simulation.IsBuildingUnlocked(step.BuildingIndex);
                var card = Card(box);
                Line(card, loc[def.NameKey], known ? UiPalette.Text : UiPalette.TextDim);
                Line(card, loc.Format("chains.rate", $"{step.PerSecond:0.##}"), UiPalette.TextDim);
                if (!known)
                {
                    Line(card, loc["chains.locked"], UiPalette.Warn);
                }
            }
        }
    }
}
