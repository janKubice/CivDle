using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Capture;

/// <summary>
/// Rozvržení stránky kroniky jako obrázku (převod MonoGame <c>ChroniclePage</c>):
/// půdorys města z časosběru nahoře, pod ním věty kroniky — jeden obrázek,
/// který se dá ukázat i tomu, kdo hru nehraje. Hráč po hodinách stavění
/// Vzestupem všechno smaže; stránka je to, co z dlouhé tiché práce zbude.
///
/// <para>Kreslí se z <see cref="CityHistory"/>, ne ze scény — stránka
/// nezávisí na tom, kam se hráč dívá, ani na velikosti okna.</para>
/// </summary>
public static class ChroniclePageLayout
{
    /// <summary>Šířka stránky v pixelech — pevná, aby obrázek vypadal vždycky stejně.</summary>
    public const int Width = 1200;

    /// <summary>Výška stránky v pixelech.</summary>
    public const int Height = 1500;

    /// <summary>Kolik místa nahoře zabere plán města.</summary>
    public const int PlanHeight = 760;

    /// <summary>Horní hrana plánu.</summary>
    public const int PlanTop = 160;

    /// <summary>Okraj stránky.</summary>
    public const int Padding = 64;

    /// <summary>Kolik vět se na stránku vejde (pod plán, nad podpis).</summary>
    public const int MaxLines = (Height - 110 - (PlanTop + PlanHeight + 56)) / 54 + 1;

    public static readonly Rgba Paper = new(28, 26, 22);
    public static readonly Rgba Ink = new(228, 222, 206);
    public static readonly Rgba InkDim = new(168, 162, 148);
    public static readonly Rgba Gold = new(255, 226, 150);
    public static readonly Rgba PlanBackground = new(18, 20, 24);

    /// <summary>Okraj kolem zástavby, ať město nesedí těsně u rámu (buňky).</summary>
    public const int PlanMargin = 2;

    /// <summary>
    /// Nejmenší výřez mřížky časosběru, ve kterém leží celá zástavba (s okrajem).
    /// Celá mřížka je čtverec o 256 buňkách a město bývá v rohu — bez oříznutí
    /// by na stránce byla čtvrtina baráků a tři čtvrtiny prázdna.
    /// </summary>
    /// <returns><c>false</c> = prázdný snímek.</returns>
    public static bool TryBounds(ReadOnlySpan<byte> cells, out int x, out int y, out int width, out int height)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        const int size = CityHistory.GridSize;
        for (int cy = 0; cy < size; cy++)
        {
            for (int cx = 0; cx < size; cx++)
            {
                if (cells[cy * size + cx] == 0)
                {
                    continue;
                }

                minX = Math.Min(minX, cx);
                minY = Math.Min(minY, cy);
                maxX = Math.Max(maxX, cx);
                maxY = Math.Max(maxY, cy);
            }
        }

        if (minX > maxX)
        {
            x = y = width = height = 0;
            return false;
        }

        minX = Math.Max(0, minX - PlanMargin);
        minY = Math.Max(0, minY - PlanMargin);
        maxX = Math.Min(size - 1, maxX + PlanMargin);
        maxY = Math.Min(size - 1, maxY + PlanMargin);
        (x, y, width, height) = (minX, minY, maxX - minX + 1, maxY - minY + 1);
        return true;
    }

    /// <summary>
    /// Celočíselné zvětšení výřezu do plochy plánu — půlpixelové buňky by
    /// z rovných ulic udělaly roztřepenou kaši.
    /// </summary>
    public static int PlanScale(int boundsWidth, int boundsHeight) =>
        Math.Max(1, Math.Min((Width - 2 * Padding) / Math.Max(1, boundsWidth), PlanHeight / Math.Max(1, boundsHeight)));

    /// <summary>Jméno souboru stránky (čas pořízení).</summary>
    public static string FileName(DateTime now) => $"civdle-kronika-{now:yyyyMMdd-HHmmss}.png";
}
