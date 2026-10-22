#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Okno anomálie (převod MonoGame <c>ExpeditionScreen</c>): co to je, co
    /// stojí se tam vypravit a co už se přivezlo. Bez okna s cenou a odměnou
    /// je anomálie jen ozdoba; s ním je to rozhodnutí.
    ///
    /// <para>Odměna se schválně neukazuje předem — kdyby ji hráč viděl,
    /// nešlo by o výpravu, ale o nákup. Pravidla („jedna výprava naráz",
    /// „máš na to") jsou v simulaci.</para>
    /// </summary>
    public sealed class ExpeditionScreen : DialogScreen
    {
        private readonly Simulation _simulation;
        private readonly PointOfInterest _poi;

        public ExpeditionScreen(UiContext ui, Simulation simulation, PointOfInterest poi)
            : base(ui, 620f)
        {
            _simulation = simulation;
            _poi = poi;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var def = Ui.Content.PointsOfInterest[_poi.KindIndex];
            SetTitle(loc[def.NameKey]);
            Line(Body, loc[def.DescriptionKey], UiPalette.Text);
            Line(Body, CostFormat.Line(Ui.Content, loc, def.Cost) + "   " + DurationFormat.Human(def.DurationTicks / Simulation.TicksPerSecond), UiPalette.Accent);

            // Odměna zůstane utajená.
            Line(Body, loc["poi.reward"], UiPalette.TextDim);
            AddAction();
            AddRelics();
            AddButton(loc["panel.close"], Close);
        }

        private void AddAction()
        {
            var loc = Ui.Loc;
            if (_simulation.ExpeditionRunning)
            {
                Line(Body, loc.Format("poi.running", (int)Math.Round(_simulation.ExpeditionProgress * 100)), UiPalette.Accent);
                Line(Body, loc["poi.busy"], UiPalette.Warn);
                return;
            }

            if (_simulation.CanSendExpedition(_poi.X, _poi.Y) == PlacementResult.NotEnoughResources)
            {
                Line(Body, loc["poi.tooPoor"], UiPalette.Bad);
                return;
            }

            SmallButton(Body, loc["poi.send"], Send).style.alignSelf = Align.FlexStart;
        }

        /// <summary>Vyšle výpravu (tlačítko, testy); povedené vyslání okno zavře.</summary>
        internal void Send()
        {
            if (_simulation.TrySendExpedition(_poi.X, _poi.Y) == PlacementResult.Ok)
            {
                Close();
            }
        }

        /// <summary>
        /// Co už se přivezlo. Je to tady, a ne na vlastní obrazovce, protože se
        /// relikvie sbírají právě tudy — jinde by na ně hráč nenarazil.
        /// </summary>
        private void AddRelics()
        {
            var loc = Ui.Loc;
            var relics = _simulation.Relics;
            Header(Body, loc["poi.relics"]).style.color = UiKit.Color(UiPalette.TextBright);
            if (relics.Count == 0)
            {
                Line(Body, loc["poi.noRelics"], UiPalette.TextDim);
                return;
            }

            var catalog = Ui.Content.PointsOfInterest.Relics;
            for (int i = 0; i < relics.Count; i++)
            {
                Line(Body, loc[catalog[relics[i]].NameKey], UiPalette.Good);
            }
        }
    }
}
