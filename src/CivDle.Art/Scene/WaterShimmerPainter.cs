using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Třpyt na hladině (převod MonoGame <c>WaterRenderer</c>) — jediná část
/// vody, která se nedá upéct do čtverce terénu: hloubka a pěna u břehu jsou
/// vlastnost místa (pečou se s terénem), odlesk je <b>pohyb</b>. A právě on
/// z modré plochy udělá vodu — statická voda vypadá jako podlaha.
///
/// <para>Kreslí se jen tam, kde odlesk zrovna je: vlnová funkce se
/// vyhodnotí pro dlaždici a většina neprojde prahem, takže se kreslí nižší
/// desítky šupinek a biom se zjišťuje jen u nich. Aditivně — odlesk je
/// světlo.</para>
/// </summary>
public static class WaterShimmerPainter
{
    /// <summary>Pod tímhle přiblížením se třpyt nekreslí — byl by to jen šum.</summary>
    public const float MinZoom = 0.5f;

    /// <summary>Nad tímhle prahem vlny se dlaždice zatřpytí.</summary>
    public const float SparkleThreshold = 0.72f;

    /// <summary>Barva odlesku.</summary>
    public static readonly Rgba Sparkle = new(226, 244, 255);

    private const int TileSize = BuildingGeometry.TileSize;

    /// <summary>
    /// Síla odlesku na dané dlaždici v daném čase (0–1). Dvě vlny s různým
    /// směrem a rychlostí se navzájem rozbíjejí na nepravidelné šupinky — jedna
    /// by po hladině táhla viditelné pruhy.
    /// </summary>
    public static float Shimmer(int tileX, int tileY, float time)
    {
        float a = MathF.Sin(tileX * 0.55f + tileY * 0.31f - time * 1.15f);
        float b = MathF.Sin(tileX * -0.23f + tileY * 0.71f + time * 0.73f);
        return Math.Clamp((a + b) * 0.25f + 0.5f, 0f, 1f);
    }

    /// <summary>Kreslí se třpyt při daném přiblížení?</summary>
    public static bool IsVisible(float zoom) => zoom >= DetailLevel.Scale(MinZoom);

    /// <summary>Odlesky na viditelné vodě.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <returns>Kolik šupinek se nakreslilo.</returns>
    public static int Paint(Simulation simulation, RectI view, float zoom, float time, IQuadSink sink)
    {
        if (!IsVisible(zoom))
        {
            return 0;
        }

        int startX = FloorDiv(view.Left, TileSize);
        int startY = FloorDiv(view.Top, TileSize);
        int endX = CeilDiv(view.Right, TileSize);
        int endY = CeilDiv(view.Bottom, TileSize);

        // Pojistka pro nezvyklá rozlišení: po dlaždicích jen do určitého počtu.
        if (!DetailLevel.FitsBudget(startX, startY, endX, endY))
        {
            return 0;
        }

        int painted = 0;
        for (int y = startY; y <= endY; y++)
        {
            for (int x = startX; x <= endX; x++)
            {
                float wave = Shimmer(x, y, time);
                if (wave < SparkleThreshold || !simulation.IsWaterAt(x, y))
                {
                    continue;
                }

                // Síla roste od prahu — šupinky se rozsvěcují plynule, neblikají.
                float alpha = (wave - SparkleThreshold) / (1f - SparkleThreshold) * 0.5f;
                sink.Fill(new RectI(x * TileSize + 4, y * TileSize + 6, 8, 2), Sparkle * alpha);
                painted++;
            }
        }

        return painted;
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

    private static int CeilDiv(int value, int divisor) => -FloorDiv(-value, divisor);
}
