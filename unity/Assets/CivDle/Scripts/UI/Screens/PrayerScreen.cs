#nullable enable
using System;
using CivDle.Core;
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
            : base(ui, 860f)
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

            Body.Add(Header(faith));
            var list = RememberScroll(470f);
            var grid = new VisualElement();
            grid.AddToClassList("civ-prayer-grid");
            for (int i = 0; i < faith.Prayers.Count; i++)
            {
                PrayerCard(grid, faith, i);
            }

            list.Add(grid);
            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Kolik víry hráč má a volba síly — obojí platí pro všechny karty pod tím.</summary>
        private VisualElement Header(FaithCatalog faith)
        {
            var loc = Ui.Loc;
            var row = new VisualElement();
            row.AddToClassList("civ-prayer-header");

            var stock = new VisualElement();
            stock.AddToClassList("civ-prayer-stock");
            var resource = Ui.Content.Resources[faith.FaithResourceIndex];
            stock.Add(UiKit.Icon(Ui.Icon($"icon.{resource.Id}"), 24f));
            stock.Add(UiKit.Label(Numbers.Format(_simulation.GetResource(faith.FaithResourceIndex)), "civ-prayer-stock-value"));
            stock.Add(UiKit.Label(loc[resource.NameKey], "civ-prayer-stock-name"));
            row.Add(stock);

            var picker = new VisualElement();
            picker.AddToClassList("civ-picker");
            picker.Add(UiKit.Label(loc.Format("faith.strength", _strength)));
            for (int level = 1; level <= Simulation.MaxPrayerStrength; level++)
            {
                int captured = level;
                var button = UiKit.SmallButton(level.ToString(), () => SetStrength(captured));
                button.EnableInClassList("civ-selected", level == _strength);
                picker.Add(button);
            }

            Ui.Tooltips.Attach(picker, loc["tip.faith"]);
            row.Add(picker);
            return row;
        }

        internal void SetStrength(int strength)
        {
            _strength = Math.Max(1, Math.Min(Simulation.MaxPrayerStrength, strength));
            Rebuild();
        }

        /// <summary>
        /// Karta modlitby jako ve stavebním menu: ikona a jméno, co udělá, šance
        /// jako pruh a cena — červená jen tehdy, když víra nestačí. Tlačítko je
        /// vidět vždy, nedostupné je jen zašedlé (dřív zmizelo a karta působila
        /// rozbitě).
        /// </summary>
        private void PrayerCard(VisualElement grid, FaithCatalog faith, int index)
        {
            var loc = Ui.Loc;
            var prayer = faith.Prayers[index];
            int cost = prayer.CostAt(_strength);
            bool affordable = _simulation.GetResource(faith.FaithResourceIndex) >= cost;
            double chance = prayer.ChanceAt(_strength);

            var card = new VisualElement();
            card.AddToClassList("civ-prayer-card");
            card.EnableInClassList("civ-prayer-smite", prayer.Effect.StartsWith("smite_", StringComparison.Ordinal));

            var head = new VisualElement();
            head.AddToClassList("civ-build-head");
            head.Add(UiKit.Icon(Ui.Icon(IconOf(prayer)) ?? Ui.Icon("ui.faith"), 30f));
            head.Add(UiKit.Label(loc[prayer.NameKey], "civ-build-name"));
            card.Add(head);

            card.Add(UiKit.Label(loc[prayer.DescriptionKey], "civ-prayer-desc"));

            var chanceRow = new VisualElement();
            chanceRow.AddToClassList("civ-prayer-chance");
            chanceRow.Add(SlimBar(chance, 120f));
            chanceRow.Add(UiKit.Label(loc.Format("faith.chanceShort", (int)Math.Round(chance * 100)), "civ-prayer-chance-text"));
            card.Add(chanceRow);

            var footer = new VisualElement();
            footer.AddToClassList("civ-prayer-footer");
            var price = new VisualElement();
            price.AddToClassList("civ-cost-entry");
            var resource = Ui.Content.Resources[faith.FaithResourceIndex];
            price.Add(UiKit.Icon(Ui.Icon($"icon.{resource.Id}"), 16f));
            var amount = UiKit.Label(Numbers.Format(cost), "civ-cost-amount");
            amount.style.color = UiKit.Color(affordable ? UiPalette.TextBright : UiPalette.Bad);
            price.Add(amount);
            footer.Add(price);
            var pray = UiKit.SmallButton(loc["faith.pray"], () => Pray(index, prayer));
            pray.SetEnabled(affordable);
            footer.Add(pray);
            card.Add(footer);
            grid.Add(card);
        }

        /// <summary>Ikona modlitby podle jejího účinku (sdílené ikony, žádné nové sprity).</summary>
        private static string IconOf(PrayerDef prayer) => prayer.Effect switch
        {
            "bless_rain" => "ui.season.spring",
            "bless_harvest" => "icon.food",
            "bless_growth" => "ui.population",
            "bless_cleanse" => "ui.plant",
            "bless_regrow" => "icon.wood",
            "bless_reveal" => "ui.frontier",
            "bless_windfall" => "icon.tools",
            "bless_festival" => "ui.festival",
            "smite_meteor" => "ui.demolish",
            "smite_flood" => "ui.subsea",
            "smite_blight" => "ui.season.autumn",
            _ => "ui.faith",
        };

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
