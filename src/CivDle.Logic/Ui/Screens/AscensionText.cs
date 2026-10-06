using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui.Hud;

namespace CivDle.Logic.Ui.Screens;

/// <summary>
/// Přepínač „kolik úrovní koupit jedním kliknutím" (×1 / ×5 / ×25 / Max) —
/// stav a texty MonoGame <c>PurchaseBatch</c> bez prvků UI. Vzestup i Odkaz
/// ho mají stejný, ať se obě vrstvy prestiže chovají stejně.
/// </summary>
public sealed class PurchaseBatch
{
    /// <summary>Nabídka dávek. <see cref="int.MaxValue"/> = „Max", tedy na co body stačí.</summary>
    public static readonly int[] Sizes = { 1, 5, 25, int.MaxValue };

    /// <summary>Kolik úrovní se kupuje jedním kliknutím.</summary>
    public int Size { get; set; } = 1;

    /// <summary>Popisek volby dávky („×5", „Max").</summary>
    public static string SizeLabel(Localization loc, int size) =>
        size == int.MaxValue ? loc["prestige.batchMax"] : "×" + size;

    /// <summary>
    /// Text tlačítka koupě: při dávce ukáže, kolik úrovní na body opravdu
    /// vyjde, a jejich součet — „Koupit ×5" a pak koupit tři je horší než nic
    /// neslibovat.
    /// </summary>
    public static string BuyLabel(Localization loc, string singleKey, int levels, long nextCost, long batchCost) =>
        levels > 1
            ? loc.Format("prestige.buyMany", levels, Numbers.Format(batchCost))
            : loc.Format(singleKey, Numbers.Format(nextCost));
}

/// <summary>
/// Texty obrazovky Vzestupu (převod pomocníků MonoGame <c>AscensionScreen</c>):
/// co Vzestup přežije, co nové měřítko odemkne a proč je uzel zamčený.
/// </summary>
public static class AscensionText
{
    /// <summary>
    /// Co Vzestup přežije (dědictví z Odkazu) v jedné větě — jediná věc, kterou
    /// hráč nevidí na číslech a pozná ji až při resetu, kdy je pozdě.
    /// </summary>
    public static HudLine Inheritance(Localization loc, Simulation sim)
    {
        var parts = new List<string>(4);
        if (sim.InheritedTechs > 0)
        {
            parts.Add(loc.Format("prestige.inherit.techs", sim.InheritedTechs));
        }

        if (sim.InheritedBuildings > 0)
        {
            parts.Add(loc.Format("prestige.inherit.buildings", sim.InheritedBuildings));
        }

        if (sim.InheritedRoads > 0)
        {
            parts.Add(loc.Format("prestige.inherit.roads", sim.InheritedRoads));
        }

        if (sim.InheritedWonders > 0)
        {
            parts.Add(loc.Format("prestige.inherit.wonders", sim.InheritedWonders));
        }

        if (sim.InheritedResourceShare > 0)
        {
            parts.Add(loc.Format("prestige.inherit.resources", (int)Math.Round(sim.InheritedResourceShare * 100)));
        }

        if (sim.InheritsMap)
        {
            parts.Add(loc["prestige.inherit.map"]);
        }

        if (sim.InheritsHistory)
        {
            parts.Add(loc["prestige.inherit.history"]);
        }

        return parts.Count > 0
            ? new HudLine(loc.Format("prestige.inherit", string.Join(" · ", parts)), UiPalette.Good)
            : new HudLine(loc["prestige.inherit.none"], UiPalette.TextDim);
    }

    /// <summary>
    /// Stupně měřítka, které Vzestup na úroveň <paramref name="levelAfter"/>
    /// odemkne, a co na nich jde stavět; když žádný, nejbližší další stupeň
    /// s novými stavbami a kolik Vzestupů k němu chybí. Prázdné, když už
    /// žádný stupeň nic neodemyká.
    /// </summary>
    public static string TierUnlocks(GameContent content, Localization loc, Simulation sim, int levelAfter)
    {
        var reached = new List<string>();
        AscensionTierDef? later = null;
        foreach (var tier in content.AscensionTiers.All)
        {
            if (tier.Order <= sim.AscensionLevel || tier.UnlockedBuildingIndices.Count == 0)
            {
                continue;
            }

            if (tier.Order <= levelAfter)
            {
                reached.Add(loc.Format("prestige.preview.tier", loc[tier.NameKey], BuildingNames(content, loc, tier)));
            }
            else if (later is null || tier.Order < later.Order)
            {
                later = tier;
            }
        }

        if (reached.Count > 0)
        {
            return string.Join("\n", reached);
        }

        return later is null
            ? string.Empty
            : loc.Format("prestige.preview.tierLater", loc[later.NameKey], later.Order - levelAfter,
                BuildingNames(content, loc, later));
    }

    /// <summary>
    /// Které vylepšení zamčenému uzlu chybí — jmenovitě. Samotné „Zamčeno" je
    /// slepá ulička: hráč vidí, že nemůže, a neví proč.
    /// </summary>
    public static string MissingPrerequisites(GameContent content, Localization loc, Simulation sim, int upgradeIndex)
    {
        var upgrade = content.PrestigeUpgrades[upgradeIndex];
        var missing = new List<string>();
        foreach (int prerequisite in upgrade.PrerequisiteIndices)
        {
            if (sim.UpgradeLevel(prerequisite) <= 0)
            {
                missing.Add(loc[content.PrestigeUpgrades[prerequisite].NameKey]);
            }
        }

        return missing.Count == 0
            ? loc["prestige.locked"]
            : loc.Format("prestige.lockedBy", string.Join(", ", missing));
    }

    private static string BuildingNames(GameContent content, Localization loc, AscensionTierDef tier)
    {
        var names = new List<string>(tier.UnlockedBuildingIndices.Count);
        foreach (int building in tier.UnlockedBuildingIndices)
        {
            names.Add(loc[content.Buildings[building].NameKey]);
        }

        return string.Join(", ", names);
    }
}

/// <summary>
/// Bilance doběhnutého běhu (převod MonoGame <c>RunSummaryScreen</c>): jak
/// dlouho trval, kam město došlo a jestli dál než minule. Řádky, které by
/// byly nuly, se vynechávají — „0 divů světa" je v slavnostní chvíli šum.
/// </summary>
public static class RunSummaryText
{
    /// <summary>Nadpis bilance.</summary>
    public static string Title(Localization loc, RunSummary summary) => loc.Format("run.title", summary.Level);

    /// <summary>Řádky bilance v pořadí, jak se ukazují.</summary>
    public static List<HudLine> Lines(GameContent content, Localization loc, RunSummary summary)
    {
        var lines = new List<HudLine>
        {
            new(loc.Format("run.duration", DurationFormat.Human(summary.DurationSeconds)), new Primitives.Rgba(211, 211, 211)),
            new(loc.Format("run.peak", Numbers.Format(summary.PeakPopulation)), UiPalette.Text),
            new(loc.Format("run.buildings", summary.Buildings), UiPalette.Text),
        };

        if (summary.HasDoctrine && summary.DoctrineIndex < content.Doctrines.Count)
        {
            lines.Add(new HudLine(loc.Format("run.doctrine", loc[content.Doctrines[summary.DoctrineIndex].NameKey]), UiPalette.Text));
        }

        if (summary.Techs > 0)
        {
            lines.Add(new HudLine(loc.Format("run.techs", summary.Techs), UiPalette.Text));
        }

        if (summary.Wonders > 0)
        {
            lines.Add(new HudLine(loc.Format("run.wonders", summary.Wonders), UiPalette.Text));
        }

        lines.Add(new HudLine(loc.Format("run.points", Numbers.Format(summary.PointsEarned)), UiPalette.Accent));
        lines.Add(Record(loc, summary));
        return lines;
    }

    /// <summary>„Dál než minule", nebo o kolik chybělo — věta, kvůli které hráč zkusí další běh.</summary>
    public static HudLine Record(Localization loc, RunSummary summary)
    {
        if (summary.PreviousBestPopulation <= 0)
        {
            return new HudLine(loc["run.firstRun"], UiPalette.TextDim);
        }

        return summary.IsBestPopulation
            ? new HudLine(loc.Format("run.record", Numbers.Format(summary.PreviousBestPopulation)), UiPalette.TextBright)
            : new HudLine(loc.Format("run.behindBest", Numbers.Format(summary.PreviousBestPopulation)), UiPalette.TextDim);
    }
}
