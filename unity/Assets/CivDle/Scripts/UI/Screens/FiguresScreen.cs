#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Významné osobnosti města (převod MonoGame <c>FiguresScreen</c>): kdo
    /// právě žije, co dokud žije zlepšuje, a na koho už město jen vzpomíná.
    ///
    /// <para>Bonus osobnosti je jediný ve hře, který <b>sám od sebe zmizí</b>.
    /// Bez místa, kde je vidět „zbývá 20 %", by hráči jednoho dne klesla
    /// výroba a neměl by kde zjistit proč. Čte simulaci, nic v ní nemění.</para>
    /// </summary>
    public sealed class FiguresScreen : DialogScreen
    {
        private readonly Simulation _simulation;

        public FiguresScreen(UiContext ui, Simulation simulation)
            : base(ui, 560f)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var figures = _simulation.Figures;
            var catalog = Ui.Content.Figures;
            SetTitle(loc["figures.title"]);
            if (figures.Remembered.Count == 0)
            {
                Line(Body, loc["figures.empty"], UiPalette.Text);
                AddButton(loc["panel.close"], Close);
                return;
            }

            var list = RememberScroll(320f);

            // Žijící napřed: jen u nich se dá s bonusem ještě něco naplánovat.
            var living = figures.Living;
            for (int i = 0; i < living.Count; i++)
            {
                var def = catalog[living[i].FigureIndex];
                int percent = (int)Math.Round(figures.LifeLeft(living[i], _simulation.TickCount) * 100);
                Entry(list, def.Id, $"{loc["figures.alive"]} — {loc.Format("figures.lifeLeft", percent)}", UiPalette.Good);
            }

            // Mrtví zůstávají v seznamu: socha na mapě je jejich, a hráč má
            // právo vědět, čí je.
            var remembered = figures.Remembered;
            for (int i = 0; i < remembered.Count; i++)
            {
                if (!IsAlive(living, remembered[i]))
                {
                    Entry(list, catalog[remembered[i]].Id, loc["figures.remembered"], UiPalette.TextDim);
                }
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private static bool IsAlive(IReadOnlyList<LivingFigure> living, int figureIndex)
        {
            for (int i = 0; i < living.Count; i++)
            {
                if (living[i].FigureIndex == figureIndex)
                {
                    return true;
                }
            }

            return false;
        }

        private void Entry(VisualElement list, string id, string status, Rgba statusColor)
        {
            var loc = Ui.Loc;
            var card = Card(list);
            Line(card, loc[$"figure.{id}"], UiPalette.TextBright);
            Line(card, loc[$"figure.{id}.desc"], UiPalette.Text);
            Line(card, status, statusColor);
        }
    }
}
