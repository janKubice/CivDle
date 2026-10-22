#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Jedno cizí město (převod MonoGame <c>CityScreen</c>): kdo to je, jak
    /// si stojíte a co se s tím dá dělat — dar, cesta, odkup. Město je místo,
    /// ne položka seznamu, takže se otevře i klikem na mapě.
    ///
    /// <para>Čte simulaci a posílá do ní příkazy hráče; kameru posouvá jen
    /// na požádání („ukaž mi ho").</para>
    /// </summary>
    public sealed class CityScreen : DialogScreen
    {
        private const float JumpZoom = 2.2f;
        private const float PanelWidth = 620f;

        private readonly Simulation _simulation;
        private readonly Camera2D _camera;
        private readonly NpcCity _city;

        /// <summary>Odkud může cesta vyjít: hráčova sídla, od nejbližšího k městu.</summary>
        private readonly List<(string Name, int X, int Y)> _origins = new List<(string, int, int)>();
        private int _originIndex;

        /// <summary>Poslední pokus o cestu selhal (mezi sídlem a městem není kudy).</summary>
        private bool _connectFailed;

        public CityScreen(UiContext ui, Simulation simulation, Camera2D camera, NpcCity city)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            _camera = camera;
            _city = city;
            CollectOrigins();
            Rebuild();
        }

        /// <summary>Jméno města ze společné množiny jmen sídel.</summary>
        public static string NameOf(GameContent content, in NpcCity city) =>
            content.SettlementNames[city.NameIndex % content.SettlementNames.Count];

        protected override void Build()
        {
            var loc = Ui.Loc;
            var catalog = Ui.Content.NpcCities;
            var archetype = catalog.Archetypes[_city.ArchetypeIndex];
            var state = _simulation.NpcStateOf(_city.Key);
            SetTitle(NameOf(Ui.Content, _city), loc[archetype.NameKey]);
            TitleLabel.style.color = UiKit.Color(archetype.MapColor.ToRgba());
            if (state.Absorbed)
            {
                Line(Body, loc["npc.joined"], UiPalette.Good, center: true);
            }
            else
            {
                StatusCard(catalog, state);
                ActionsCard(catalog, state);

                // Obestavění je tichá cesta, o které se hráč jinak nedozví —
                // patří sem, ne do nápovědy někde stranou.
                Line(Body, loc.Format("npc.surround", _simulation.SurroundBuildingsFor(_city.Key)), UiPalette.TextDim, center: true);
            }

            AddButton(loc["npc.showMe"], ShowMe);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Odkud může cesta vyjít. Silnice přes půl říše z náhodného konce mapy
        /// není to, co hráč chtěl — nejbližší sídlo je předvolba.
        /// </summary>
        private void CollectOrigins()
        {
            var names = Ui.Content.SettlementNames;
            var ranks = Ui.Content.SettlementRanks;
            foreach (var settlement in _simulation.Settlements)
            {
                string name = names[settlement.NameIndex % names.Count];
                if (ranks.At(settlement.RankIndex) is { } rank)
                {
                    name = $"{name} · {Ui.Loc[rank.NameKey]}";
                }

                _origins.Add((name, (int)settlement.CenterX, (int)settlement.CenterY));
            }

            // Bez rozpoznaného sídla (úplný začátek) zůstává střed města —
            // prázdná nabídka by tlačítko zbytečně zamkla.
            if (_origins.Count == 0)
            {
                _origins.Add((Ui.Loc["npc.connectFromCentre"], _simulation.CityCenterX, _simulation.CityCenterY));
            }

            _origins.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
        }

        private long Distance((string Name, int X, int Y) origin)
        {
            long dx = origin.X - _city.X;
            long dy = origin.Y - _city.Y;
            return (dx * dx) + (dy * dy);
        }

        /// <summary>Vztah, obchody a spojení — tři čísla, na kterých diplomacie stojí.</summary>
        private void StatusCard(NpcCityCatalog catalog, NpcCityState state)
        {
            var loc = Ui.Loc;
            var card = Card(Body);
            Line(card, loc.Format("npc.relation", state.Relation), White);

            // Pruh vztahu: číslo řekne kolik, pruh „jak daleko ještě k odkupu".
            var bar = ProgressBar(state.Relation / (double)Simulation.MaxRelation, PanelWidth - 70f, tall: false);
            bar.style.alignSelf = Align.FlexStart;
            card.Add(bar);
            Line(card, loc.Format("npc.trades", state.Trades), LightGray);

            // Konjunktura musí být vidět právě teď: trvá minuty a je to jediný
            // důvod, proč se na souseda podívat zrovna dnes.
            if (_simulation.IsCityInDemandSpike(_city.Key))
            {
                Line(card, loc["npc.spike"], UiPalette.Good);
            }

            Line(card, state.RoadLinked ? loc["npc.linked"] : loc["npc.noLink"], state.RoadLinked ? UiPalette.Good : UiPalette.Warn);
            if (state.Relation < catalog.BuyRelation)
            {
                Line(card, loc.Format("npc.needRelation", catalog.BuyRelation), UiPalette.Text);
            }
        }

        /// <summary>Co se dá udělat — s cenou u každé akce, ať se nemusí hádat.</summary>
        private void ActionsCard(NpcCityCatalog catalog, NpcCityState state)
        {
            var loc = Ui.Loc;
            var card = Card(Body);

            // Ceny ze simulace, ne z katalogu: u většího města jsou vyšší.
            CostAction(card, loc["npc.gift"], _simulation.GiftCostFor(_city.Key), () => _simulation.TryGiftCity(_city.Key));
            if (!state.RoadLinked)
            {
                CostAction(card, loc["npc.connect"], catalog.RoadCost, StartConnect);

                // Odkud cesta povede — jen když je z čeho vybírat.
                if (_origins.Count > 1)
                {
                    Line(card, loc["npc.connectFrom"], UiPalette.Text);
                    var row = Row(card);
                    row.style.flexWrap = Wrap.Wrap;
                    for (int i = 0; i < _origins.Count; i++)
                    {
                        int index = i;
                        var button = SmallButton(row, _origins[i].Name, () =>
                        {
                            _originIndex = index;
                            Rebuild();
                        });
                        button.style.marginRight = 6f;

                        // Zvolený zdroj se zvýrazní — jinak hráč neví, co je nastavené.
                        if (index == _originIndex)
                        {
                            button.style.backgroundColor = UiKit.Color(UiPalette.PanelAccent);
                        }
                    }
                }

                if (_connectFailed)
                {
                    Line(card, loc["npc.noRoute"], UiPalette.Bad);
                }
            }

            if (state.Relation >= catalog.BuyRelation)
            {
                CostAction(card, loc["npc.buy"], _simulation.BuyCostFor(_city.Key), () => _simulation.TryBuyCity(_city.Key));
            }
        }

        /// <summary>
        /// Řádek akce: tlačítko a cena vedle. Cena i tlačítko <b>mění barvu
        /// podle toho, jestli na ni hráč má</b> — jinak by jediný způsob, jak
        /// zjistit, že dar nejde, bylo kliknout a sledovat, že se nic nestalo.
        /// </summary>
        private void CostAction(VisualElement parent, string label, IReadOnlyList<ResourceAmount> cost, Action perform)
        {
            bool affordable = _simulation.CanAfford(cost);
            var row = Row(parent);
            SmallButton(row, label, () =>
            {
                perform();
                Rebuild();
            }, affordable).style.marginRight = 10f;
            Line(row, CostFormat.Line(Ui.Content, Ui.Loc, cost), affordable ? UiPalette.Good : UiPalette.Bad);
        }

        /// <summary>Postaví cestu z vybraného sídla a zapamatuje si, jestli to vyšlo.</summary>
        private void StartConnect()
        {
            var origin = _origins[Math.Max(0, Math.Min(_originIndex, _origins.Count - 1))];
            _connectFailed = _simulation.TryConnectCity(_city.Key, origin.X, origin.Y) == DiplomacyResult.NoRoute;
        }

        private void ShowMe()
        {
            _camera.CenterOn(new System.Numerics.Vector2(_city.X * BuildingGeometry.TileSize, _city.Y * BuildingGeometry.TileSize), JumpZoom);
            Close();
        }
    }
}
