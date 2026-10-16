#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Modlitby (převod MonoGame <c>PrayerScreen</c>): hráč vybere prosbu,
    /// nastaví sílu a obětuje víru. Rozhodnutí je jediné svého druhu ve hře —
    /// <b>jistá drobnost, nebo drahý hazard</b> — proto je u každé prosby
    /// cena i šance vedle sebe.
    ///
    /// <para>Modlitba mířená na místo se nepronese odsud: obrazovka se zavře
    /// a hráč klikne na mapu (<see cref="PrayerTargeting"/>). Cílit naslepo
    /// z menu by znamenalo přivolat meteorit někam, kam hráč nevidí.</para>
    /// </summary>
    public sealed class PrayerScreen : DialogScreen
    {
        /// <summary>Rámeček prosby (světlý text na půl síly).</summary>
        private static readonly Rgba CardBorder = new Rgba(236, 238, 242, 128);

        private readonly Simulation _simulation;
        private readonly Action<int, int> _startTargeting;
        private int _strength = 1;

        /// <param name="startTargeting">Modlitba s cílem čeká na klik do mapy (index, síla).</param>
        public PrayerScreen(UiContext ui, Simulation simulation, Action<int, int> startTargeting)
            : base(ui, 560f)
        {
            _simulation = simulation;
            _startTargeting = startTargeting;
            Rebuild();
        }

        /// <summary>Zvolená síla (testy).</summary>
        internal int Strength => _strength;

        protected override void Build()
        {
            var loc = Ui.Loc;
            var faith = Ui.Content.Faith;
            SetTitle(loc["faith.title"]);
            if (!_simulation.FaithEnabled)
            {
                Line(Body, loc["faith.locked"], White);
                AddButton(loc["panel.close"], Close);
                return;
            }

            Body.Add(StrengthPicker());
            var list = RememberScroll(420f);
            for (int i = 0; i < faith.Prayers.Count; i++)
            {
                PrayerCard(list, faith, i);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Volba síly — společná pro všechny modlitby, ať se nemusí opakovat u každé.</summary>
        private VisualElement StrengthPicker()
        {
            var row = new VisualElement();
            row.AddToClassList("civ-picker");
            row.Add(UiKit.Label(Ui.Loc.Format("faith.strength", _strength)));
            for (int level = 1; level <= Simulation.MaxPrayerStrength; level++)
            {
                int captured = level;
                var button = UiKit.SmallButton(level.ToString(), () => SetStrength(captured));
                button.EnableInClassList("civ-selected", level == _strength);
                row.Add(button);
            }

            return row;
        }

        /// <summary>Změní sílu (tlačítko, testy).</summary>
        internal void SetStrength(int strength)
        {
            _strength = Math.Max(1, Math.Min(Simulation.MaxPrayerStrength, strength));
            Rebuild();
        }

        private void PrayerCard(VisualElement list, FaithCatalog faith, int index)
        {
            var loc = Ui.Loc;
            var prayer = faith.Prayers[index];
            int cost = prayer.CostAt(_strength);
            bool affordable = _simulation.GetResource(faith.FaithResourceIndex) >= cost;

            var card = Card(list, UiPalette.Panel, CardBorder);
            Ui.Tooltips.Attach(card, loc["tip.faith"]);
            Line(card, loc[prayer.NameKey], UiPalette.TextBright);
            Line(card, loc[prayer.DescriptionKey], LightGray);

            // Cena a šance vedle sebe — to je celé to rozhodnutí, a musí být
            // vidět dřív, než hráč klikne.
            Line(card, loc.Format("faith.chance", (int)Math.Round(prayer.ChanceAt(_strength) * 100), cost),
                affordable ? UiPalette.Good : UiPalette.Warn);
            if (affordable)
            {
                SmallButton(card, loc["faith.pray"], () => Pray(index, prayer)).style.alignSelf = Align.FlexStart;
            }
        }

        private void Pray(int index, PrayerDef prayer)
        {
            if (prayer.NeedsTarget)
            {
                // Cíl si hráč ukáže na mapě — přivolat meteorit naslepo z menu
                // by byla past, ne rozhodnutí.
                Close();
                _startTargeting(index, _strength);
                return;
            }

            _simulation.TryPray(index, _strength, _simulation.CityCenterX, _simulation.CityCenterY);
            Rebuild();
        }
    }
}
