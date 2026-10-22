#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Guvernér jednoho sídla (převod MonoGame <c>SettlementPlanScreen</c>):
    /// co se v <b>tomhle</b> městě smí stavět. Plán guvernéra byl jeden pro
    /// celou říši, takže „hornické město" a „obilnice" nešly mít zároveň.
    ///
    /// <para>Vlastní plán <b>nahradí</b> říšský, nesčítá se s ním; dokud si ho
    /// sídlo nevezme, jede podle říšského. Rozhodnutí, podle kterého plánu se
    /// na dlaždici staví, je v simulaci.</para>
    /// </summary>
    public sealed class SettlementPlanScreen : DialogScreen
    {
        private const float PanelWidth = 560f;
        private readonly Simulation _simulation;
        private readonly int _nameIndex;

        public SettlementPlanScreen(UiContext ui, Simulation simulation, int nameIndex)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            _nameIndex = nameIndex;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            bool own = _simulation.HasOwnPlan(_nameIndex);
            SetTitle(Ui.Content.SettlementNames[_nameIndex]);
            Line(Body, loc[own ? "settlementPlan.own" : "settlementPlan.empire"], own ? UiPalette.Good : UiPalette.Text);
            if (!own)
            {
                SmallButton(Body, loc["settlementPlan.take"], () =>
                {
                    _simulation.GiveOwnPlan(_nameIndex);
                    Rebuild();
                }).style.alignSelf = Align.FlexStart;
                AddButton(loc["panel.close"], Close);
                return;
            }

            Line(Body, loc["settlementPlan.hint"], UiPalette.TextDim);
            Body.Add(CategoryGrid());

            // Vrácení pod říšský plán je vedle kategorií schválně: je to
            // nejčastější věc, kterou hráč po experimentování chce.
            SmallButton(Body, loc["settlementPlan.drop"], () =>
            {
                _simulation.DropOwnPlan(_nameIndex);
                Rebuild();
            }).style.alignSelf = Align.FlexStart;
            AddButton(loc["panel.close"], Close);
        }

        private VisualElement CategoryGrid()
        {
            var loc = Ui.Loc;
            var plan = _simulation.PlanForSettlement(_nameIndex);
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            foreach (string category in AutoBuildCategories())
            {
                string captured = category;
                bool allowed = plan.AllowsCategory(category);
                var button = UiKit.SmallButton(loc[$"category.{category}"], () => ToggleCategory(captured));
                button.style.width = 160f;
                button.style.height = 30f;
                button.style.marginRight = 6f;
                button.style.marginBottom = 5f;
                button.style.backgroundColor = UiKit.Color(allowed ? UiPalette.PanelGood : UiPalette.Panel);
                button.style.color = UiKit.Color(allowed ? White : UiPalette.TextDim);
                grid.Add(button);
            }

            return grid;
        }

        /// <summary>Přepne povolení kategorie ve vlastním plánu (tlačítko, testy).</summary>
        internal void ToggleCategory(string category)
        {
            var current = _simulation.PlanForSettlement(_nameIndex);
            current.SetCategoryAllowed(category, !current.AllowsCategory(category));
            Rebuild();
        }

        /// <summary>
        /// Kategorie z dat, ne pevný seznam — jinak by budovy z modů neměly
        /// jak se do nabídky dostat.
        /// </summary>
        private IEnumerable<string> AutoBuildCategories() =>
            Ui.Content.Buildings.All
                .Where(b => b.AutoBuild)
                .Select(b => b.Category)
                .Distinct()
                .OrderBy(c => c, StringComparer.Ordinal);
    }
}
