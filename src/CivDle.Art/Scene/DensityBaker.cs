using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Pečení hustoty zástavby pro pohled z výšky (převod pečicí části MonoGame
/// <c>DensityMap</c>): čtverec <see cref="ChunkCells"/>² buněk po
/// <see cref="CellTiles"/>² dlaždicích, v každé buňce počet budov → barva
/// dne (studená řídká → teplá hustá) a záře noci.
///
/// <para>Peče se jen při změně zástavby, stylu čtvrtí nebo sítě silnic —
/// nikdy za snímek. Doplňky (čtvrti barvou, reliéf, tahy, zář center) dělá
/// <see cref="DensityExtras"/>; bez nich je výsledek bajt po bajtu stejný
/// jako dřívější jednotónové pečení.</para>
/// </summary>
public static class DensityBaker
{
    /// <summary>Strana buňky v dlaždicích.</summary>
    public const int CellTiles = 6;

    /// <summary>Strana čtverce v buňkách (textura <c>ChunkCells</c>²).</summary>
    public const int ChunkCells = 64;

    /// <summary>Kolik budov v buňce je „plně husto".</summary>
    internal const int DenseCount = 10;

    private static readonly Rgba Dim = new(70, 90, 120);
    private static readonly Rgba Hot = new(255, 210, 120);

    /// <summary>
    /// Upeče čtverec <paramref name="chunkX"/>, <paramref name="chunkY"/>.
    /// Vrací <c>false</c>, když v něm nic není (žádná budova ani tah) — pak
    /// se textura nepotřebuje.
    /// </summary>
    public static bool BakeInto(
        Simulation simulation, int chunkX, int chunkY,
        int[] counts, Rgba[] dayPixels, Rgba[] nightPixels, List<int> scratch, DensityExtras? extras = null)
    {
        Array.Clear(counts, 0, counts.Length);
        extras?.Begin(simulation);
        int originCellX = chunkX * ChunkCells;
        int originCellY = chunkY * ChunkCells;
        int minTileX = originCellX * CellTiles;
        int minTileY = originCellY * CellTiles;
        int maxTileX = minTileX + (ChunkCells * CellTiles) - 1;
        int maxTileY = minTileY + (ChunkCells * CellTiles) - 1;

        simulation.BuildingsIn(minTileX, minTileY, maxTileX, maxTileY, scratch);
        var buildings = simulation.Buildings;
        bool any = false;
        for (int i = 0; i < scratch.Count; i++)
        {
            int index = scratch[i];
            if (index >= buildings.Length)
            {
                continue;
            }

            int cellX = FloorDiv(buildings[index].X, CellTiles) - originCellX;
            int cellY = FloorDiv(buildings[index].Y, CellTiles) - originCellY;
            if (cellX < 0 || cellY < 0 || cellX >= ChunkCells || cellY >= ChunkCells)
            {
                continue; // budova přesahující do sousedního čtverce — ten si ji spočte sám
            }

            counts[(cellY * ChunkCells) + cellX]++;
            extras?.Vote((cellY * ChunkCells) + cellX, buildings[index].DistrictIndex);
            any = true;
        }

        if (extras is not null)
        {
            any |= extras.HasRoadsIn(originCellX, originCellY);
        }

        if (!any)
        {
            return false;
        }

        for (int i = 0; i < counts.Length; i++)
        {
            dayPixels[i] = DayColorFor(counts[i]);
            nightPixels[i] = NightColorFor(counts[i]);
        }

        extras?.Finish(simulation, originCellX, originCellY, counts, dayPixels, nightPixels);
        return true;
    }

    /// <summary>Barva buňky ve dne: studená řídká zástavba → teplá hustá (předvynásobená).</summary>
    public static Rgba DayColorFor(int count)
    {
        if (count <= 0)
        {
            return Rgba.Transparent;
        }

        float t = MathF.Min(1f, count / (float)DenseCount);
        return Rgba.Lerp(Dim, Hot, t) * (0.55f + (0.35f * t));
    }

    /// <summary>Síla noční záře buňky (bílá, předvynásobená; barvu dá kreslení).</summary>
    public static Rgba NightColorFor(int count)
    {
        if (count <= 0)
        {
            return Rgba.Transparent;
        }

        float t = MathF.Min(1f, count / (float)DenseCount);
        return Rgba.White * (0.18f + (0.52f * t));
    }

    /// <summary>Dělení zaokrouhlené dolů i pro záporná čísla (nekonečná mapa).</summary>
    public static int FloorDiv(int value, int divisor)
    {
        int quotient = value / divisor;
        return value % divisor != 0 && (value < 0) != (divisor < 0) ? quotient - 1 : quotient;
    }
}
