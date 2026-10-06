#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Detail budovy (převod MonoGame <c>BuildingInfoScreen</c>): co to je, proč
    /// nevyrábí, napojení na cesty, stavba nebo stupně projektu, okolí, svoz,
    /// milníky, zakladatel, čtvrť, zamoření — a co s budovou dál: vylepšit
    /// (i všechny stejné), sloučit, přesunout, zbourat. Simulace mezitím stojí.
    /// </summary>
    public sealed class BuildingInfoScreen : DialogScreen
    {
        private readonly Simulation _simulation;
        private readonly int _buildingIndex;
        private readonly Action<int> _onStartMove;

        /// <summary>Výsledek posledního vkladu do projektu (jen pro tuhle obrazovku).</summary>
        private string? _projectNote;

        /// <param name="onStartMove">Přesun budovy řídí herní scéna (nástroj mapy).</param>
        public BuildingInfoScreen(UiContext ui, Simulation simulation, int buildingIndex, Action<int> onStartMove)
            : base(ui, 460f)
        {
            _simulation = simulation;
            _buildingIndex = buildingIndex;
            _onStartMove = onStartMove;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            var sim = _simulation;
            if (_buildingIndex >= sim.Buildings.Length)
            {
                Close(); // budova mezitím zmizela (Vzestup, zboření)
                return;
            }

            var instance = sim.Buildings[_buildingIndex];
            var def = content.Buildings[instance.DefIndex];
            SetTitle(loc[def.NameKey], loc.Format("panel.building.info", loc[$"category.{def.Category}"], instance.X, instance.Y));
            if (Ui.Icon($"building.{def.Id}") is { } icon)
            {
                var image = UiKit.Icon(icon, 34f);
                image.style.alignSelf = Align.Center;
                Body.Add(image);
            }

            // Proč budova nevyrábí — první otázka, se kterou ji hráč rozklikne.
            if (TileHover.StallKey(instance.Stall) is { } stallKey)
            {
                Line(Body, loc[stallKey], BuildingGeometry.StallColor(instance.Stall), center: true);
            }

            // Napojení na síť: bez cesty vyrábí pomaleji.
            if (def.Recipe != null && content.Gameplay.Roads.DisconnectedProductionMult < 1.0)
            {
                bool connected = sim.IsBuildingConnected(_buildingIndex);
                Line(Body, connected
                        ? loc["building.roadConnected"]
                        : loc.Format("building.roadMissing", (int)Math.Round(content.Gameplay.Roads.DisconnectedProductionMult * 100)),
                    connected ? UiPalette.Good : UiPalette.Warn, center: true);
            }

            if (!instance.IsComplete && sim.IsProjectSite(_buildingIndex))
            {
                AddProjectSection(def);
            }
            else if (!instance.IsComplete)
            {
                Line(Body, loc.Format("building.underConstruction", (int)Math.Round(sim.ConstructionProgress01(_buildingIndex) * 100)), UiPalette.TextBright, center: true);
                Line(Body, loc.Format("building.buildTimeLeft", DurationFormat.FromTicks(instance.BuildTicksRemaining)), new Rgba(211, 211, 211), center: true);
            }

            // Bonus za okolí — i nulový: „stojí špatně" je stejně užitečné jako „stojí dobře".
            if (def.Adjacency != null)
            {
                double bonus = instance.AdjacencyMult - 1f;
                Line(Body, bonus > 0
                        ? loc.Format("building.adjacencyGood", BuildingSummary.Percent(bonus))
                        : loc["building.adjacencyNone"],
                    bonus > 0 ? UiPalette.Good : UiPalette.Text, center: true);
            }

            if (def.Recipe != null && instance.HaulMult < 0.995f)
            {
                Line(Body, loc.Format("building.haulPenalty", BuildingSummary.Percent(instance.HaulMult)), UiPalette.Warn, center: true);
            }

            AddMilestones(def, instance.DefIndex);

            // Kdo budovu založil — celý smysl pojmenovaných obyvatel.
            if (sim.FounderOf(instance.X, instance.Y) is { Length: > 0 } founder)
            {
                var label = Line(Body, loc.Format("citizen.founder", founder), UiPalette.TextBright, center: true);
                Ui.Tooltips.Attach(label, () => loc["tip.citizens"]);
            }

            AddDistrict(def, instance);

            if (def.Recipe != null && instance.PollutionMult < 0.995f)
            {
                Line(Body, loc.Format("building.pollutionPenalty", BuildingSummary.Percent(instance.PollutionMult)), UiPalette.Bad, center: true);
            }

            // Co budova sama dělá s okolím — ať jde poznat viník, ne jen následek.
            if (def.AffectsPollution)
            {
                Line(Body, loc[def.Pollution.IsCleaner ? "building.cleansArea" : "building.pollutesArea"],
                    def.Pollution.IsCleaner ? UiPalette.Warn : UiPalette.TextBright, center: true);
            }

            if (instance.IsComplete)
            {
                AddUpgrade(instance.DefIndex);
                AddMerge(instance.DefIndex, instance.X, instance.Y);
            }

            // Přesunout a zbourat se odemykají — na začátku hráč jen staví.
            if (sim.IsFeatureUnlocked("move"))
            {
                AddButton(loc["building.move"], () =>
                {
                    Close();
                    _onStartMove(_buildingIndex);
                });
            }

            if (sim.IsFeatureUnlocked("demolish"))
            {
                AddButton(loc["building.demolish"], () =>
                {
                    _simulation.TryDemolish(_buildingIndex);
                    Close();
                });
            }

            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Staveniště projektu: stupeň, co chybí, tlačítko „Vložit" (čas tu neplatí).</summary>
        private void AddProjectSection(BuildingDef def)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            int stageCount = def.ProjectOrNull!.Stages.Count;
            int stage = sim.ProjectStageIndex(_buildingIndex);
            Line(Body, loc.Format("project.stage", stage + 1, stageCount,
                (int)Math.Round(sim.ProjectStageProgress01(_buildingIndex) * 100)), UiPalette.TextBright, center: true);

            var missing = new List<ResourceAmount>();
            foreach (var cost in sim.ProjectStageCost(_buildingIndex))
            {
                double left = cost.Amount - sim.ProjectInvested(_buildingIndex, cost.ResourceIndex);
                if (left > 0.5)
                {
                    missing.Add(new ResourceAmount(cost.ResourceIndex, (int)Math.Ceiling(Math.Min(left, int.MaxValue))));
                }
            }

            Line(Body, loc.Format("project.missing", CostFormat.Line(Ui.Content, loc, missing)), new Rgba(211, 211, 211), center: true);
            Body.Add(UiKit.MenuButton(loc["project.invest"], () =>
            {
                double invested = _simulation.TryInvestInProject(_buildingIndex);
                _projectNote = invested > 0
                    ? loc.Format("project.invested", Numbers.Format(invested))
                    : loc["project.nothingToInvest"];
                Rebuild();
            }));

            if (_projectNote != null)
            {
                Line(Body, _projectNote, UiPalette.Accent, center: true);
            }
        }

        /// <summary>Milník za počet budov: stupeň, co dává a kolik chybí do dalšího (ta mrkev).</summary>
        private void AddMilestones(BuildingDef def, int defIndex)
        {
            if (def.Milestones is not { } milestones)
            {
                return;
            }

            var loc = Ui.Loc;
            var sim = _simulation;
            int tier = sim.MilestoneTier(defIndex);
            long toNext = sim.MilestoneToNextTier(defIndex);
            long built = sim.MilestoneCount(defIndex);
            if (tier > 0)
            {
                Line(Body, loc.Format("building.milestoneTier", tier,
                    BuildingSummary.Percent(sim.MilestoneMultiplier(defIndex) - 1.0)), UiPalette.Good, center: true);
            }

            var label = Line(Body, toNext > 0
                    ? loc.Format("building.milestoneNext", toNext, built)
                    : loc.Format("building.milestoneMax", built),
                toNext > 0 ? UiPalette.TextBright : UiPalette.Text, center: true);
            Ui.Tooltips.Attach(label, () => loc.Format("tip.milestones", milestones.Every));
        }

        /// <summary>Čtvrť: kam budova patří, co jí to dává — a stinná stránka nahlas.</summary>
        private void AddDistrict(BuildingDef def, BuildingInstance instance)
        {
            if (_simulation.DistrictOf(_buildingIndex) is not { } district)
            {
                return;
            }

            var loc = Ui.Loc;
            var type = Ui.Content.Districts.Types[district.TypeIndex];
            Line(Body, loc.Format("building.inDistrict", loc[type.NameKey], district.BuildingCount), type.MapColor.ToRgba(), center: true);
            if (instance.DistrictMult > 1.001f)
            {
                Line(Body, loc.Format("building.districtBonus", BuildingSummary.Percent(instance.DistrictMult - 1f)), UiPalette.Good, center: true);
            }

            if (type.PollutionMult > 1.001 && def.AffectsPollution && !def.Pollution.IsCleaner)
            {
                var label = Line(Body, loc["building.districtSmog"], UiPalette.TextBright, center: true);
                Ui.Tooltips.Attach(label, () => loc["tip.district"]);
            }
        }

        private void AddUpgrade(int defIndex)
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            var def = content.Buildings[defIndex];
            if (!def.HasUpgrade)
            {
                Line(Body, loc["building.maxLevel"], UiPalette.Text, center: true);
                return;
            }

            var next = content.Buildings[def.UpgradesToIndex];
            Line(Body, loc.Format("panel.cost", CostFormat.Line(content, loc, def.UpgradeCost)), new Rgba(128, 128, 128), center: true);

            // Když to nejde, řekne se proč — zašedlé tlačítko nechá hráče hádat.
            var result = _simulation.CanUpgrade(_buildingIndex);
            if (result != PlacementResult.Ok)
            {
                Line(Body, loc[UpgradeProblemKey(result)], UiPalette.Warn, center: true);
                return;
            }

            Body.Add(UiKit.IconButton(Ui.Icon("icon.upgrade"), loc.Format("building.upgrade", loc[next.NameKey]), () =>
            {
                if (_simulation.TryUpgradeBuilding(_buildingIndex) == PlacementResult.Ok)
                {
                    Rebuild();
                }
            }));

            // „A rovnou všechny stejné ve čtvrti" — s počtem a cenou dopředu.
            var (count, cost) = _simulation.PreviewUpgradeAll(_buildingIndex);
            if (count > 1)
            {
                Line(Body, loc.Format("panel.cost", CostFormat.Line(content, loc, cost)), new Rgba(128, 128, 128), center: true);
                Body.Add(UiKit.IconButton(Ui.Icon("icon.upgrade"), loc.Format("building.upgradeAll", count), () =>
                {
                    if (_simulation.TryUpgradeAllLike(_buildingIndex) > 0)
                    {
                        Rebuild();
                    }
                }));
            }
        }

        /// <summary>Sloučení bloku 2×2 přímo z panelu — a když nejde, proč.</summary>
        private void AddMerge(int defIndex, int tileX, int tileY)
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            var def = content.Buildings[defIndex];
            if (!def.CanMergeIntoBigger || !_simulation.IsFeatureUnlocked("merge"))
            {
                return;
            }

            var target = content.Buildings[def.MergesToIndex];
            Line(Body, loc.Format("panel.cost", CostFormat.Line(content, loc, def.MergeCost)), new Rgba(211, 211, 211), center: true);
            var result = _simulation.CanMerge(tileX, tileY);
            if (result == PlacementResult.Ok)
            {
                Body.Add(UiKit.IconButton(Ui.Icon("icon.merge"), loc.Format("building.merge", loc[target.NameKey]), () =>
                {
                    _simulation.TryMerge(tileX, tileY);
                    Close();
                }));
                return;
            }

            Line(Body, loc[MergeProblemKey(result)], UiPalette.Warn, center: true);
        }

        private static string UpgradeProblemKey(PlacementResult result) => result switch
        {
            PlacementResult.NotEnoughResources => "building.upgradeNoResources",
            PlacementResult.NotUnlocked => "building.upgradeLocked",
            _ => "building.upgradeUnavailable",
        };

        private static string MergeProblemKey(PlacementResult result) => result switch
        {
            PlacementResult.NotEnoughResources => "building.mergeNoResources",
            PlacementResult.NotUnlocked => "building.mergeLocked",
            _ => "building.mergeNoBlock",
        };
    }
}
