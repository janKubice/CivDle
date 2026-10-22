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
            : base(ui, 700f)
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
                for (int i = 0; i < settlements.Count; i++)
                {
                    SettlementRow(list, settlements[i], names, StatFor(settlements[i].NameIndex));
                }
            }

            AddNpcCities(list);
            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private void SettlementRow(VisualElement list, Settlement settlement, IReadOnlyList<string> names, SettlementStat stat)
        {
            var loc = Ui.Loc;
            var row = Row(list);
            var card = CardButton(row, () => JumpTo(settlement));
            card.style.width = 460f;
            Line(card, names[settlement.NameIndex], UiPalette.Accent);

            // Stupeň před počtem: „Městečko · 24 budov" — jediné místo, kde
            // hráč vidí hierarchii sídel pohromadě.
            var rank = Ui.Content.SettlementRanks.At(settlement.RankIndex);
            Line(card, rank is null
                ? loc.Format("panel.settlements.count", settlement.BuildingCount)
                : loc.Format("panel.settlements.rank", loc[rank.NameKey], settlement.BuildingCount), Gray);

            // Populaci na sídlo hra nezná (je to agregát pro celou říši), takže
            // se ukazuje kapacita — předstírat přesnost by bylo horší.
            Line(card, loc.Format("panel.settlements.stats", Numbers.Format(stat.Housing), stat.Jobs, stat.Services), UiPalette.Text);
            if (stat.TopResourceIndex >= 0)
            {
                Line(card, loc.Format("panel.settlements.makes", loc[Ui.Content.Resources[stat.TopResourceIndex].NameKey]), UiPalette.TextDim);
            }

            // Jede sídlo podle vlastního plánu, nebo říšského? Bez toho by hráč
            // po nastavení jednoho města nepoznal, které další má vlastní pravidla.
            bool own = _simulation.HasOwnPlan(settlement.NameIndex);
            int nameIndex = settlement.NameIndex;
            SmallButton(row, loc[own ? "panel.settlements.ownPlan" : "panel.settlements.empirePlan"],
                () => Ui.Screens.Push(new SettlementPlanScreen(Ui, _simulation, nameIndex)),
                tooltip: loc["tip.settlementPlan"]).style.marginLeft = 8f;
        }

        /// <summary>
        /// Objevená cizí města: co s nimi hráč zažil. Seznam odpovídá na „koho
        /// znám a jak si stojíme"; „co teď udělám" patří na obrazovku města.
        /// </summary>
        private void AddNpcCities(VisualElement list)
        {
            var loc = Ui.Loc;
            if (!_simulation.NpcCitiesEnabled)
            {
                return;
            }

            Header(list, loc["npc.title"]);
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
                var card = CardButton(list, () => Ui.Screens.Push(new CityScreen(Ui, _simulation, _camera, captured)));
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
