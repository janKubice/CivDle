#nullable enable
using System.Collections.Generic;
using CivDle.Core;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Seznam sídel (převod MonoGame <c>SettlementsScreen</c>): každé sídlo
    /// je karta se jménem, stupněm a čísly; klik přenese kameru na jeho
    /// těžiště, tlačítko vedle otevře guvernéra sídla. Pod nimi objevená
    /// cizí města — klik otevře jejich obrazovku (<see cref="CityScreen"/>).
    ///
    /// <para>Čte simulaci, zapisuje jen do kamery. Ukazují se jen OBJEVENÁ
    /// města: seznam nesmí prozradit, co je za mlhou.</para>
    /// </summary>
    public sealed class SettlementsScreen : DialogScreen
    {
        private const float JumpZoom = 2.2f;

        private readonly Simulation _simulation;
        private readonly Camera2D _camera;

        /// <summary>Čísla k sídlům — jeden seznam na celou obrazovku, přepisuje se při přestavbě.</summary>
        private readonly List<SettlementStat> _stats = new List<SettlementStat>();
        private readonly List<NpcCity> _cities = new List<NpcCity>();

        public SettlementsScreen(UiContext ui, Simulation simulation, Camera2D camera)
            : base(ui, 880f)
        {
            _simulation = simulation;
            _camera = camera;
            Rebuild();
        }

        /// <summary>Návrat od guvernéra sídla: sídlo mohlo dostat vlastní plán.</summary>
        public override void OnActivated()
        {
            base.OnActivated();
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var names = Ui.Content.SettlementNames;
            var settlements = _simulation.Settlements;
            SetTitle(loc["hud.settlements"]);

            // Původních 340×360 bylo na seznam měst s diplomacií málo: karty se
            // mačkaly a text se lámal doprostřed slova.
            var list = RememberScroll(560f);
            if (settlements.Count == 0)
            {
                Line(list, loc["panel.settlements.empty"], LightGray);
            }
            else
            {
                // Čísla k sídlům jedním průchodem zástavbou, ne jedním na řádek —
                // u říše o desítkách měst by to jinak bylo desetkrát celé město.
                _simulation.DescribeSettlements(_stats);
                var grid = new VisualElement();
                grid.AddToClassList("civ-settle-grid");
                for (int i = 0; i < settlements.Count; i++)
                {
                    SettlementCard(grid, settlements[i], names, StatFor(settlements[i].NameIndex));
                }

                list.Add(grid);
            }

            AddNpcCities(list);
            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Karta sídla: jméno a hodnost, tři čísla jako dlaždičky (kolik lidí
        /// se vejde, pracovní místa, služby), co hlavně vyrábí a tlačítka „na
        /// mapě" a „plán". Dřív odstavec řádků vedle osamoceného tlačítka.
        /// </summary>
        private void SettlementCard(VisualElement grid, Settlement settlement, IReadOnlyList<string> names, SettlementStat stat)
        {
            var loc = Ui.Loc;
            var card = new VisualElement();
            card.AddToClassList("civ-settle-card");

            var head = new VisualElement();
            head.AddToClassList("civ-settle-head");
            head.Add(UiKit.Label(names[settlement.NameIndex], "civ-settle-name"));
            var rank = Ui.Content.SettlementRanks.At(settlement.RankIndex);
            if (rank != null)
            {
                head.Add(UiKit.Label(loc[rank.NameKey], "civ-settle-rank"));
            }

            head.Add(UiKit.Label(loc.Format("panel.settlements.buildings", settlement.BuildingCount), "civ-settle-count"));
            card.Add(head);

            // Populaci na sídlo hra nezná (je to agregát pro celou říši), takže
            // se ukazuje kapacita — předstírat přesnost by bylo horší.
            var stats = new VisualElement();
            stats.AddToClassList("civ-settle-stats");
            Stat(stats, Numbers.Format(stat.Housing), loc["panel.settlements.housing"]);
            Stat(stats, Numbers.Format(stat.Jobs), loc["panel.settlements.jobs"]);
            Stat(stats, Numbers.Format(stat.Services), loc["panel.settlements.services"]);
            card.Add(stats);

            if (stat.TopResourceIndex >= 0)
            {
                var resource = Ui.Content.Resources[stat.TopResourceIndex];
                var makes = new VisualElement();
                makes.AddToClassList("civ-settle-makes");
                makes.Add(UiKit.Icon(Ui.Icon($"icon.{resource.Id}"), 18f));
                makes.Add(UiKit.Label(loc.Format("panel.settlements.makes", loc[resource.NameKey]), "civ-settle-makes-text"));
                card.Add(makes);
            }

            // Jede sídlo podle vlastního plánu, nebo říšského? Bez toho by hráč
            // po nastavení jednoho města nepoznal, které další má vlastní pravidla.
            var actions = new VisualElement();
            actions.AddToClassList("civ-settle-actions");
            bool own = _simulation.HasOwnPlan(settlement.NameIndex);
            int nameIndex = settlement.NameIndex;
            SmallButton(actions, loc["panel.settlements.show"], () => JumpTo(settlement));
            SmallButton(actions, loc[own ? "panel.settlements.ownPlan" : "panel.settlements.empirePlan"],
                () => Ui.Screens.Push(new SettlementPlanScreen(Ui, _simulation, nameIndex)),
                tooltip: loc["tip.settlementPlan"]);
            card.Add(actions);
            grid.Add(card);
        }

        private static void Stat(VisualElement parent, string value, string caption)
        {
            var box = new VisualElement();
            box.AddToClassList("civ-settle-stat");
            box.Add(UiKit.Label(value, "civ-settle-stat-value"));
            box.Add(UiKit.Label(caption, "civ-settle-stat-caption"));
            parent.Add(box);
        }

        private void AddNpcCities(VisualElement list)
        {
            var loc = Ui.Loc;
            if (!_simulation.NpcCitiesEnabled)
            {
                return;
            }

            Header(list, loc["npc.title"]);
            var grid = new VisualElement();
            grid.AddToClassList("civ-settle-grid");
            list.Add(grid);
            var catalog = Ui.Content.NpcCities;
            _simulation.CollectCitiesNear(_simulation.CityCenterX, _simulation.CityCenterY, NpcCityMap.CellTiles * 3, _cities);
            bool any = false;
            foreach (var city in _cities)
            {
                if (!_simulation.IsCityDiscovered(city))
                {
                    continue;
                }

                any = true;
                var state = _simulation.NpcStateOf(city.Key);
                var archetype = catalog.Archetypes[city.ArchetypeIndex];
                var captured = city;
                var card = CardButton(grid, () => Ui.Screens.Push(new CityScreen(Ui, _simulation, _camera, captured)));
                card.AddToClassList("civ-settle-card");
                Ui.Tooltips.Attach(card, loc["npc.openTip"]);
                Line(card, CityScreen.NameOf(Ui.Content, city), archetype.MapColor.ToRgba());
                Line(card, loc[archetype.NameKey], Gray);
                if (state.Absorbed)
                {
                    Line(card, loc["npc.joined"], UiPalette.Good);
                    continue;
                }

                Line(card, loc.Format("npc.relation", state.Relation) + "   " + loc.Format("npc.trades", state.Trades), LightGray);
                Line(card, state.RoadLinked ? loc["npc.linked"] : loc["npc.noLink"], state.RoadLinked ? UiPalette.Good : UiPalette.Warn);
            }

            if (!any)
            {
                Line(list, loc["npc.none"], UiPalette.TextDim);
            }
        }

        /// <summary>Karta, na kterou se kliká (celá plocha je tlačítko).</summary>
        private static VisualElement CardButton(VisualElement parent, System.Action onClick)
        {
            var card = new Button(onClick);
            card.AddToClassList("civ-card");
            card.AddToClassList("civ-card-button");
            parent.Add(card);
            return card;
        }

        private SettlementStat StatFor(int nameIndex)
        {
            for (int i = 0; i < _stats.Count; i++)
            {
                if (_stats[i].NameIndex == nameIndex)
                {
                    return _stats[i];
                }
            }

            return new SettlementStat(nameIndex, 0, 0, 0, 0, -1);
        }

        private void JumpTo(Settlement settlement)
        {
            _camera.CenterOn(new System.Numerics.Vector2(settlement.CenterX * BuildingGeometry.TileSize, settlement.CenterY * BuildingGeometry.TileSize), JumpZoom);
            Close();
        }

        /// <summary>Šedá vedlejších řádků (MonoGame <c>Color.Gray</c>).</summary>
        private static readonly Rgba Gray = new Rgba(128, 128, 128);
    }
}
