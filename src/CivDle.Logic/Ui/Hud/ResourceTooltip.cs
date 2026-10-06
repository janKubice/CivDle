using System.Text;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui.Hud;

/// <summary>
/// Bublina suroviny v liště: bilance (výroba, dovoz, spotřeba po druzích,
/// čistý tok, propad) a kdo surovinu vyrábí a kdo ji spotřebovává.
/// Převod <c>ResourceTooltip</c> z MonoGame <c>GameplayScreen</c>.
///
/// <para>Bilance je nahoře schválně: hráč se dívá kvůli otázce „proč mi to
/// nepřibývá" a odpověď musí být první řádek. Seznamy budov se skládají
/// z definic, takže nová surovina v JSON má vysvětlení sama.</para>
/// </summary>
public static class ResourceTooltip
{
    /// <summary>Kolik budov se v seznamu výrobců a spotřebitelů nejvýš jmenuje.</summary>
    public const int MaxNamedBuildings = 6;

    /// <summary>Lokalizační klíče druhů spotřeby — ve stejném pořadí jako <see cref="ConsumptionKind"/>.</summary>
    private static readonly string[] ConsumptionKindKeys =
    {
        "tip.resource.use.recipes",
        "tip.resource.use.purchases",
        "tip.resource.use.people",
        "tip.resource.use.heating",
        "tip.resource.use.upkeep",
        "tip.resource.use.tools",
        "tip.resource.use.export",
    };

    /// <summary>Počet druhů spotřeby (test: každý má klíč).</summary>
    public static int ConsumptionKindCount => ConsumptionKindKeys.Length;

    /// <summary>Lokalizační klíč druhu spotřeby.</summary>
    public static string ConsumptionKey(ConsumptionKind kind) => ConsumptionKindKeys[(int)kind];

    /// <summary>Celá bublina suroviny.</summary>
    public static string Build(GameContent content, Localization loc, Simulation sim, int resourceIndex)
    {
        var text = new StringBuilder(loc[content.Resources[resourceIndex].NameKey]);

        var ledger = sim.Ledger;
        double made = ledger.ProducedPerSecond(resourceIndex);
        double imported = ledger.ImportedPerSecond(resourceIndex);
        double used = ledger.ConsumedPerSecond(resourceIndex);
        double lost = ledger.WastedPerSecond(resourceIndex);
        if (made > 0.005 || used > 0.005 || imported > 0.005)
        {
            text.Append('\n').Append(loc.Format("tip.resource.production", Flow(made)));

            // Dovoz vlastním řádkem: hráč má vidět, odkud surovina je (svety-design.md 2.5).
            if (imported > 0.005)
            {
                text.Append('\n').Append(loc.Format("tip.resource.imported", Flow(imported)));
            }

            text.Append('\n').Append(loc.Format("tip.resource.consumption", Flow(used)));
            AppendConsumptionParts(text, loc, ledger, resourceIndex);
            text.Append('\n').Append(loc.Format("tip.resource.net", Flow(made + imported - used)));
        }

        // Propad se hlásí, jen když se doopravdy děje — je to výzva postavit sklad.
        if (lost > 0.005)
        {
            text.Append('\n').Append(loc.Format("tip.resource.wasted", Flow(lost)));
        }

        var producers = new List<string>();
        var consumers = new List<string>();
        for (int i = 0; i < content.Buildings.Count; i++)
        {
            if (content.Buildings[i].Recipe is not { } recipe)
            {
                continue;
            }

            string name = loc[content.Buildings[i].NameKey];
            if (producers.Count < MaxNamedBuildings && Contains(recipe.Outputs, resourceIndex))
            {
                producers.Add(name);
            }

            if (consumers.Count < MaxNamedBuildings && Contains(recipe.Inputs, resourceIndex))
            {
                consumers.Add(name);
            }
        }

        if (producers.Count > 0)
        {
            text.Append('\n').Append(loc.Format("tip.resource.producedBy", string.Join(", ", producers)));
        }

        if (consumers.Count > 0)
        {
            text.Append('\n').Append(loc.Format("tip.resource.usedBy", string.Join(", ", consumers)));
        }

        return text.ToString();
    }

    /// <summary>
    /// Tok se znaménkem. Nula se píše jako nula, ne jako „+0" — jinak by
    /// vyrovnaná bilance vypadala jako drobný zisk.
    /// </summary>
    public static string Flow(double perSecond)
    {
        string number = Numbers.Format(Math.Abs(perSecond));
        return perSecond > 0.005 ? "+" + number
            : perSecond < -0.005 ? "-" + number
            : number;
    }

    /// <summary>
    /// Spotřeba po druzích. Druh, který tvoří celou spotřebu, se nerozepisuje
    /// (řádek by jen opakoval číslo) — připíše se k celku jako „(jen lidé)".
    /// </summary>
    private static void AppendConsumptionParts(StringBuilder text, Localization loc, ResourceLedger ledger, int resourceIndex)
    {
        double total = ledger.ConsumedPerSecond(resourceIndex);
        for (int kind = 0; kind < ConsumptionKindKeys.Length; kind++)
        {
            double part = ledger.ConsumedPerSecond(resourceIndex, (ConsumptionKind)kind);
            if (part > 0.005 && part < total - 0.005)
            {
                text.Append('\n').Append(loc.Format(
                    "tip.resource.usePart", loc[ConsumptionKindKeys[kind]], Numbers.Format(part)));
            }
            else if (part > 0.005)
            {
                text.Append(' ').Append(loc.Format("tip.resource.useOnly", loc[ConsumptionKindKeys[kind]]));
            }
        }
    }

    private static bool Contains(IReadOnlyList<ResourceAmount> amounts, int resourceIndex)
    {
        for (int i = 0; i < amounts.Count; i++)
        {
            if (amounts[i].ResourceIndex == resourceIndex)
            {
                return true;
            }
        }

        return false;
    }
}
