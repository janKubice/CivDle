using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui;

/// <summary>
/// Text jednoho bodu plánu guvernéra („Dochází jídlo → pole, rybárny").
///
/// <para>Oddělené od obrazovky, aby se dalo otestovat bez grafiky, že každá
/// potřeba má svůj text a že se do něj dosadí správná surovina — chybějící
/// klíč by se ukázal jako holé „governor.need.power".</para>
/// </summary>
public static class GovernorPlanText
{
    /// <summary>Klíč textu potřeby.</summary>
    public static string KeyFor(CityNeed need) => $"governor.need.{need.ToString().ToLowerInvariant()}";

    /// <summary>Hotová věta pro jednu položku plánu.</summary>
    public static string Line(GameContent content, Localization loc, GovernorAgendaItem item)
    {
        // U sítě nese položka index sítě, ne suroviny („budovy bez vody").
        if (item.Need == CityNeed.Network)
        {
            string network = item.ResourceIndex > 0 && item.ResourceIndex < content.Networks.Count
                ? loc[content.Networks[item.ResourceIndex].NameKey]
                : string.Empty;
            return loc.Format(KeyFor(item.Need), network);
        }

        string resource = item.ResourceIndex >= 0 && item.ResourceIndex < content.Resources.Count
            ? loc[content.Resources[item.ResourceIndex].NameKey]
            : string.Empty;
        return loc.Format(KeyFor(item.Need), resource);
    }
}
