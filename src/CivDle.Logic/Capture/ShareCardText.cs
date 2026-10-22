using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;

namespace CivDle.Logic.Capture;

/// <summary>
/// Texty proužku sdílecí karty (převod <c>ShareCard.DrawStrip</c> z MonoGame):
/// jméno města, obyvatelé, budovy, měřítko a doba běhu. Tohle je ta půlka,
/// kvůli které obrázek dává smysl i cizímu člověku.
/// </summary>
public static class ShareCardText
{
    /// <summary>Podpis vpravo, ať je z obrázku poznat, odkud je.</summary>
    public const string Brand = "CivDle";

    /// <summary>Jméno největšího sídla; bez sídel „bezejmenné město".</summary>
    public static string Headline(Simulation simulation, Localization loc)
    {
        var names = simulation.Content.SettlementNames;
        return simulation.Settlements.Count > 0
            ? names[simulation.Settlements[0].NameIndex]
            : loc["share.unnamed"];
    }

    /// <summary>Řádek čísel: obyvatelé, budovy, měřítko, odehraný čas.</summary>
    public static string Numbers(Simulation simulation, Localization loc) =>
        loc.Format(
            "share.numbers",
            Core.Numbers.Format(simulation.Population),
            simulation.Buildings.Length,
            simulation.AscensionLevel,
            DurationFormat.Human(simulation.TickCount / (double)Simulation.TicksPerSecond));

    /// <summary>Jméno souboru karty (čas pořízení — dvě karty za sebou se nepřepíšou).</summary>
    public static string FileName(DateTime now) => $"civdle-{now:yyyyMMdd-HHmmss}.png";
}
