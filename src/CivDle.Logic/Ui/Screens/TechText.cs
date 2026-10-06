using System.Text;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Screens;

/// <summary>Stav hvězdy ve stromu výzkumu — nese barvu i to, jestli pulzuje.</summary>
public enum TechNodeState
{
    /// <summary>Ještě neodhalený uzel: jen matná tečka, bez jména.</summary>
    Unknown,

    /// <summary>Hotovo (u opakovatelné až strop).</summary>
    Researched,

    /// <summary>Na tohle demo nedosáhne — jiný druh zámku než předpoklad.</summary>
    DemoLocked,

    /// <summary>Jde vyzkoumat hned — pulzuje a má prstenec.</summary>
    Available,

    /// <summary>Chybí suroviny (nebo se cena nevejde do skladu).</summary>
    Unaffordable,

    /// <summary>Zamčeno předpokladem.</summary>
    Locked,
}

/// <summary>
/// Texty a stavy stromu výzkumu (převod pomocníků MonoGame <c>TechScreen</c>):
/// stav uzlu, bublina s verdiktem („můžeš / nemáš na to / chybí X"),
/// jméno s úrovní a rejstřík hledání.
/// </summary>
public static class TechText
{
    /// <summary>Barva hotové hvězdy.</summary>
    public static readonly Rgba ResearchedColor = new(120, 235, 165);

    /// <summary>Barva hvězdy, kterou jde vyzkoumat.</summary>
    public static readonly Rgba AvailableColor = new(255, 215, 120);

    /// <summary>Barva hvězdy, na kterou nejsou suroviny.</summary>
    public static readonly Rgba UnaffordableColor = new(160, 130, 80);

    /// <summary>Barva hvězdy zamčené předpokladem.</summary>
    public static readonly Rgba LockedColor = new(78, 88, 108);

    /// <summary>Uzel, na který demo nedosáhne — teplá barva: „tohle si musím koupit".</summary>
    public static readonly Rgba DemoLockedColor = new(150, 108, 72);

    /// <summary>Neodhalený uzel — matná tečka.</summary>
    public static readonly Rgba UnknownColor = new(64, 72, 92);

    /// <summary>Spojnice k hotové prerekvizitě.</summary>
    public static readonly Rgba EdgeDoneColor = new(110, 210, 150, 190);

    /// <summary>Spojnice k nehotové prerekvizitě.</summary>
    public static readonly Rgba EdgeColor = new(70, 82, 105, 130);

    /// <summary>Stav uzlu pro kreslení.</summary>
    public static TechNodeState StateOf(Simulation sim, int techIndex)
    {
        if (!sim.IsTechKnown(techIndex))
        {
            return TechNodeState.Unknown;
        }

        // „Hotová" u opakovatelné technologie znamená až strop.
        if (sim.IsTechMaxed(techIndex))
        {
            return TechNodeState.Researched;
        }

        if (sim.IsTechBeyondDemo(techIndex))
        {
            return TechNodeState.DemoLocked;
        }

        return sim.CanResearch(techIndex) switch
        {
            PlacementResult.Ok => TechNodeState.Available,
            PlacementResult.NotEnoughResources or PlacementResult.ExceedsStorage => TechNodeState.Unaffordable,
            _ => TechNodeState.Locked,
        };
    }

    /// <summary>Barva hvězdy podle stavu.</summary>
    public static Rgba ColorOf(TechNodeState state) => state switch
    {
        TechNodeState.Researched => ResearchedColor,
        TechNodeState.DemoLocked => DemoLockedColor,
        TechNodeState.Available => AvailableColor,
        TechNodeState.Unaffordable => UnaffordableColor,
        TechNodeState.Unknown => UnknownColor,
        _ => LockedColor,
    };

    /// <summary>Jméno pod hvězdou; u opakovatelné i úroveň („Kovářství 2/5").</summary>
    public static string Name(GameContent content, Localization loc, Simulation sim, int techIndex)
    {
        var tech = content.Techs[techIndex];
        string name = loc[tech.NameKey];
        int level = sim.TechLevel(techIndex);
        return tech.IsRepeatable && level > 0 ? $"{name} {level}/{tech.MaxLevel}" : name;
    }

    /// <summary>Barva jména: hotové zeleně, zamčené tlumeně, jinak bílé.</summary>
    public static Rgba NameColor(TechNodeState state) => state switch
    {
        TechNodeState.Researched => UiPalette.Good,
        TechNodeState.Locked => UiPalette.TextDim,
        _ => new Rgba(255, 255, 255),
    };

    /// <summary>
    /// Bublina uzlu: nejdřív verdikt („můžeš / nemáš na to / zamčené, chybí X"),
    /// pak popis, úroveň a skutečná (škálovaná) cena. Neodhalený uzel
    /// neprozradí ani jméno — jinak by stačilo přejet myší a strom by byl
    /// přečtený dopředu.
    /// </summary>
    public static (string Title, string Body, Rgba Accent) Tooltip(GameContent content, Localization loc, Simulation sim, int techIndex)
    {
        if (!sim.IsTechKnown(techIndex))
        {
            return (loc["tech.unknown"], loc["tech.unknown.desc"], UiPalette.TextDim);
        }

        var tech = content.Techs[techIndex];
        bool researched = sim.IsTechMaxed(techIndex);
        var status = sim.CanResearch(techIndex);
        string verdict = researched
            ? loc["tech.researched"]
            : sim.IsTechBeyondDemo(techIndex)
                ? loc["demo.techLocked"]
                : status switch
                {
                    PlacementResult.Ok => loc["tech.canResearch"],
                    PlacementResult.NotUnlocked => loc.Format("tech.needs", MissingPrerequisites(content, loc, sim, techIndex)),
                    PlacementResult.ExceedsStorage => StorageVerdict(content, loc, sim, techIndex),
                    _ => loc["tech.tooExpensive"],
                };

        var body = new StringBuilder(verdict).Append('\n').Append(loc[tech.DescriptionKey]);
        if (tech.IsRepeatable)
        {
            body.Append('\n').Append(loc.Format("tech.level", sim.TechLevel(techIndex), tech.MaxLevel));
        }

        if (!researched)
        {
            // Skutečná cena, ne základ z dat — škáluje se počtem hotových výzkumů.
            body.Append('\n').Append(loc.Format("panel.cost", CostFormat.Line(content, loc, sim.ScaledResearchCost(techIndex))));
        }

        var accent = researched ? UiPalette.Good
            : status == PlacementResult.Ok ? UiPalette.TextBright
            : status is PlacementResult.NotEnoughResources or PlacementResult.ExceedsStorage ? UiPalette.Warn
            : UiPalette.Text;
        return (loc[tech.NameKey], body.ToString(), accent);
    }

    /// <summary>
    /// „Víc, než se vejde do skladu" s konkrétní surovinou a kapacitou — ať hráč
    /// ví, jaký sklad postavit, místo aby čekal na něco, co nepřijde.
    /// </summary>
    public static string StorageVerdict(GameContent content, Localization loc, Simulation sim, int techIndex)
    {
        var cost = sim.ScaledResearchCost(techIndex);
        int resource = sim.ResourceBeyondStorage(cost);
        if (resource < 0)
        {
            return loc["tech.tooExpensive"];
        }

        int needed = 0;
        foreach (var amount in cost)
        {
            if (amount.ResourceIndex == resource)
            {
                needed = amount.Amount;
                break;
            }
        }

        return loc.Format("tech.needsStorage",
            loc[content.Resources[resource].NameKey], Numbers.Format(needed), Numbers.Format(sim.GetStorageCap(resource)));
    }

    /// <summary>Jména chybějících prerekvizit — u zamčeného uzlu jediná užitečná informace.</summary>
    public static string MissingPrerequisites(GameContent content, Localization loc, Simulation sim, int techIndex)
    {
        var techs = content.Techs;
        var missing = new List<string>();
        foreach (int prerequisite in techs[techIndex].PrerequisiteIndices)
        {
            if (!sim.IsTechResearched(prerequisite))
            {
                missing.Add(loc[techs[prerequisite].NameKey]);
            }
        }

        return string.Join(", ", missing);
    }

    /// <summary>
    /// Rejstřík hledání: jméno, popis, ID a <b>co technologie odemyká</b> — hráč
    /// neví, jak se uzel jmenuje, ví, že chce pilu. Neodhalený uzel se nedá
    /// najít (prázdný text), jinak by hledání obešlo závoj stromu.
    /// </summary>
    public static string[] SearchEntries(GameContent content, Localization loc, Simulation sim)
    {
        var techs = content.Techs;
        var buildings = content.Buildings;
        var entries = new string[techs.Count];
        for (int i = 0; i < techs.Count; i++)
        {
            if (!sim.IsTechKnown(i))
            {
                entries[i] = string.Empty;
                continue;
            }

            var text = new StringBuilder();
            text.Append(loc[techs[i].NameKey]).Append(' ');
            text.Append(loc[techs[i].DescriptionKey]).Append(' ');
            text.Append(techs[i].Id);
            foreach (int building in techs[i].UnlockedBuildingIndices)
            {
                text.Append(' ').Append(loc[buildings[building].NameKey]);
                text.Append(' ').Append(buildings[building].Id);
            }

            entries[i] = text.ToString();
        }

        return entries;
    }

    /// <summary>
    /// Cedulka automatického výzkumu — běží tiše na pozadí, bez ní by hráč
    /// viděl jen samo od sebe ubývající suroviny. Prázdné, když neběží.
    /// </summary>
    public static string AutoResearchLine(Localization loc, Simulation sim) =>
        sim.AutoResearchActive
            ? loc.Format("tech.auto",
                AutoResearchSchedule.BudgetFor(sim.AutoResearchLevel),
                (AutoResearchSchedule.IntervalFor(sim.ResearchSpeed) / (double)Simulation.TicksPerSecond).ToString("0.#"))
            : string.Empty;

    /// <summary>První technologie, kterou jde vzít (střed pohledu po otevření); −1 = žádná.</summary>
    public static int NextTech(GameContent content, Simulation sim)
    {
        for (int i = 0; i < content.Techs.Count; i++)
        {
            if (!sim.IsTechMaxed(i) && sim.CanResearch(i) != PlacementResult.NotUnlocked)
            {
                return i;
            }
        }

        return -1;
    }
}
