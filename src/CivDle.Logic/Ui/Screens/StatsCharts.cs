using System.Numerics;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Screens;

/// <summary>Jedna řada grafu statistik: klíč titulku, barva a čísla z časosběru.</summary>
public sealed record StatsSeries(string TitleKey, Rgba Color, IReadOnlyList<double> Values);

/// <summary>
/// Data a geometrie obrazovky statistik (převod MonoGame <c>StatsScreen</c>
/// a <c>LineChart</c>): řady z časosběru, rozsah osy, poloha bodu a trend.
///
/// <para>Graf je čistá geometrie z pole <c>double</c> — engine jen kreslí.
/// Měřítko a mapování bodů jsou obyčejné funkce, takže se dají ověřit
/// testem; na obrazovce by chyba vypadala jako nesmysl (graf vzhůru nohama,
/// dramatický propad z malého kolísání).</para>
/// </summary>
public static class StatsCharts
{
    /// <summary>
    /// Řady k vykreslení — obyvatelé, zástavba, bydlení, spokojenost,
    /// zamoření, sídla. Vytahují se jednou při otevření: snímků jsou stovky
    /// a přepočítávat je každý snímek by bylo plýtvání.
    /// </summary>
    public static List<StatsSeries> Collect(CityHistory history)
    {
        var population = new List<double>(history.Count);
        var buildings = new List<double>(history.Count);
        var housing = new List<double>(history.Count);
        var happiness = new List<double>(history.Count);
        var pollution = new List<double>(history.Count);
        var settlements = new List<double>(history.Count);
        for (int i = 0; i < history.Count; i++)
        {
            var frame = history.FrameAt(i);
            population.Add(frame.Population);
            buildings.Add(frame.Buildings);
            housing.Add(frame.HousingCapacity);
            happiness.Add(frame.Happiness);
            pollution.Add(frame.Pollution);
            settlements.Add(frame.Settlements);
        }

        return new List<StatsSeries>
        {
            new("stats.population", UiPalette.Accent, population),
            new("stats.buildings", UiPalette.TextBright, buildings),
            new("stats.housing", UiPalette.Accent, housing),
            new("stats.happiness", UiPalette.Good, happiness),
            new("stats.pollution", UiPalette.Bad, pollution),
            new("stats.settlements", UiPalette.Accent, settlements),
        };
    }

    /// <summary>Hodnota řady čitelně: podíly v procentech, počty velkými čísly.</summary>
    public static string Format(string titleKey, double value) => titleKey switch
    {
        "stats.happiness" => $"{value * 100:F0} %",
        _ => CivDle.Core.Numbers.Format(value),
    };

    /// <summary>
    /// Rozsah osy Y. Vždycky začíná na nule (jinak by malé kolísání vypadalo
    /// jako dramatický propad) a nikdy není nulově vysoký, aby se nedělilo
    /// nulou u konstantní řady.
    /// </summary>
    public static (double Min, double Max) RangeOf(IReadOnlyList<double> values)
    {
        double max = 0;
        for (int i = 0; i < values.Count; i++)
        {
            max = Math.Max(max, values[i]);
        }

        return (0, max <= 0 ? 1 : max);
    }

    /// <summary>Kde v rámečku (Y roste dolů) leží bod řady.</summary>
    public static Vector2 PointAt(
        IReadOnlyList<double> values, int index, float left, float top, float width, float height, double min, double max)
    {
        float x = values.Count <= 1 ? left : left + width * index / (values.Count - 1);
        double span = max - min;
        float normalized = span <= 0 ? 0f : (float)((values[index] - min) / span);
        return new Vector2(x, top + height - height * Math.Clamp(normalized, 0f, 1f));
    }

    /// <summary>
    /// Trend od poloviny sledovaného období: šipka a procento, zelená nahoru,
    /// červená dolů, šedá beze změny. Samotné poslední číslo neřekne, jestli
    /// město roste, nebo se propadá — a přesně to hráč ve statistikách hledá.
    /// </summary>
    /// <returns><c>false</c>, když se trend číst nedá (pár bodů, nulový začátek).</returns>
    public static bool TryTrend(IReadOnlyList<double> values, out string text, out Rgba color)
    {
        text = string.Empty;
        color = UiPalette.TextDim;
        if (values.Count < 4)
        {
            return false;
        }

        double past = values[values.Count / 2];
        double now = values[values.Count - 1];
        if (past <= 0)
        {
            return false;
        }

        double change = (now - past) / past * 100.0;
        color = change > 1 ? UiPalette.Good : change < -1 ? UiPalette.Bad : UiPalette.TextDim;
        string arrow = change > 1 ? "^" : change < -1 ? "v" : "-";
        text = $"{arrow} {Math.Abs(change):0}%";
        return true;
    }
}
