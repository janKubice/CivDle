using System.Text;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Hud;

/// <summary>Co má ukázat proužek nad lištou nástrojů.</summary>
/// <param name="Visible">Je nějaký nástroj v ruce? Prázdný proužek uprostřed spodku je jen šum.</param>
/// <param name="Line">Hláška režimu („sázíš", „sem to nejde", „postaví se 3 z 5").</param>
/// <param name="ShowRoadModes">Přepínač stavět / bourat u silnic.</param>
/// <param name="ShowBatches">Násobič hromadné stavby (×1, ×5, ×25).</param>
public readonly record struct ToolStatusView(bool Visible, HudLine Line, bool ShowRoadModes, bool ShowBatches);

/// <summary>
/// Stavový proužek nástrojů — převod <c>UpdateStatusLabel</c>
/// a <c>PlacementHints</c> z MonoGame <c>GameplayScreen</c>.
///
/// <para>Nese hlášky režimů, bez kterých by hráč tápal: kolik kusů z tažené
/// řady se opravdu postaví, proč sem budova nejde, bonus za okolí
/// a postih za svoz u kurzoru.</para>
/// </summary>
public static class ToolStatus
{
    /// <summary>Stav proužku pro nástroje v ruce.</summary>
    public static ToolStatusView Describe(GameContent content, Localization loc, Simulation sim, MapTools tools)
    {
        bool batches = tools.SelectedBuilding >= 0 && content.Gameplay.BulkBuild.HasBatches;
        if (!tools.AnyActive)
        {
            return new ToolStatusView(false, HudLine.Hidden, false, batches);
        }

        var line = Line(content, loc, sim, tools);
        return new ToolStatusView(line.IsVisible, line, tools.RoadToolActive, batches);
    }

    /// <summary>„Sázet: Háj" — jméno druhu přichází z dat.</summary>
    public static string PlantSpeciesLabel(Localization loc, Simulation sim) =>
        sim.SelectedPlantSpecies is { } species
            ? loc.Format("hud.plantSpecies", loc[species.NameKey])
            : loc["hud.plant"];

    /// <summary>Kolik budov má největší sídlo hráče (0 = žádné).</summary>
    public static int LargestSettlementBuildings(Simulation sim)
    {
        var settlements = sim.Settlements;
        int largest = 0;
        for (int i = 0; i < settlements.Count; i++)
        {
            largest = Math.Max(largest, settlements[i].BuildingCount);
        }

        return largest;
    }

    private static HudLine Line(GameContent content, Localization loc, Simulation sim, MapTools tools)
    {
        if (tools.MergeMode)
        {
            // Bez bloku pod kurzorem se řekne proč — jinak hráč klika naprázdno.
            return tools.MergeGhostActive
                ? new HudLine(loc["status.merge"], UiPalette.Good)
                : new HudLine(loc["hud.mergeHint"], UiPalette.TextBright);
        }

        if (tools.RoadToolActive)
        {
            // Při tažení je nejdůležitější, kolik dlaždic z trasy opravdu vznikne.
            int planned = tools.RoadGhostPath.Count;
            if (planned > 1)
            {
                int usable = tools.RoadGhostBuildable;
                return new HudLine(
                    loc.Format("build.bulkCount", usable, planned),
                    usable == planned ? White : usable > 0 ? UiPalette.TextBright : UiPalette.Bad);
            }

            return tools.RoadEraseMode
                ? new HudLine(loc["status.roadErase"], UiPalette.TextBright)
                : new HudLine(loc["status.road"], UiPalette.Text);
        }

        if (tools.TerraformIndex >= 0)
        {
            return new HudLine(loc[content.Terraform[tools.TerraformIndex].NameKey], UiPalette.Accent);
        }

        if (tools.PlantMode)
        {
            return new HudLine(PlantSpeciesLabel(loc, sim), UiPalette.Accent);
        }

        if (tools.ZoneMode)
        {
            return new HudLine(loc[content.ZoneTypes[tools.ZonePaintTypeIndex].NameKey], UiPalette.Accent);
        }

        if (tools.MovingBuildingIndex >= 0)
        {
            return new HudLine(loc["hud.moving"], UiPalette.Accent);
        }

        if (tools.TemplateCaptureMode)
        {
            return new HudLine(loc["status.templateCapture"], UiPalette.TextBright);
        }

        if (tools.ActiveTemplate is { } template)
        {
            return new HudLine(
                loc.Format("status.templatePlace", template.Name, tools.TemplatePlaceable, template.Buildings.Count),
                tools.TemplatePlaceable > 0 ? White : UiPalette.Bad);
        }

        // Pojistka pro každý další nástroj: níž se sahá do katalogu budov indexem.
        if (tools.SelectedBuilding < 0)
        {
            return HudLine.Hidden;
        }

        var def = content.Buildings[tools.SelectedBuilding];
        if (tools.BulkPlan.Count > 0)
        {
            return new HudLine(
                loc.Format("build.bulkCount", tools.BulkBuildable, tools.BulkPlan.Count),
                tools.BulkBuildable > 0 ? White : UiPalette.Bad);
        }

        if (tools.GhostVisible && tools.GhostResult != PlacementResult.Ok)
        {
            return new HudLine(
                PlacementMessage.Describe(content, loc, def, tools.GhostResult, LargestSettlementBuildings(sim)),
                UiPalette.Bad);
        }

        return new HudLine(loc.Format("build.placing", loc[def.NameKey]) + PlacementHints(loc, sim, tools, def), White);
    }

    /// <summary>
    /// Živé dopady místa pod kurzorem („+18 % za okolí", „svoz 60 %"). Bez
    /// tohohle by se hráč o obou pravidlech dozvěděl až z čísel za deset minut.
    /// Mlčení znamená „na tomhle místě nic zvláštního".
    /// </summary>
    public static string PlacementHints(Localization loc, Simulation sim, MapTools tools, BuildingDef def)
    {
        if (!tools.GhostVisible || (def.Recipe is null && !def.TakesTimeToBuild))
        {
            return string.Empty;
        }

        var hints = new StringBuilder();
        if (def.TakesTimeToBuild)
        {
            hints.Append("  ").Append(loc.Format("tip.build.buildTime", DurationFormat.FromTicks(def.BuildTicks)));
        }

        if (def.HasAdjacencyBonus)
        {
            double bonus = sim.AdjacencyMultiplierAt(tools.SelectedBuilding, tools.GhostX, tools.GhostY) - 1.0;
            if (bonus > 0)
            {
                hints.Append("  ").Append(loc.Format("build.adjacencyBonus", BuildingSummary.Percent(bonus)));
            }
        }

        double haul = def.Recipe is null ? 1.0 : sim.HaulMultiplierAt(tools.GhostX, tools.GhostY);
        if (haul < 0.995)
        {
            hints.Append("  ").Append(loc.Format("build.haulPenalty", BuildingSummary.Percent(haul)));
        }

        return hints.ToString();
    }

    private static Rgba White => new(255, 255, 255);
}
