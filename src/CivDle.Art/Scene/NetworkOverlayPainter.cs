using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Překryv sítě (proud, voda, teplo, vztlak) po buňkách 8×8 dlaždic: barva
/// podle pokrytí, okraj na severu a západě (převod MonoGame
/// <c>PowerOverlayRenderer</c>). Buňky s plným pokrytím a bez zdroje se
/// nekreslí — překryv má ukazovat, kde je problém.
/// </summary>
public static class NetworkOverlayPainter
{
    private const int TileSize = 16;
    private const int CellSize = NetworkSystem.CellSize;
    private const float FillAlpha = 0.30f;
    private const int Border = 2;

    /// <summary>Legenda překryvu: klíč lokalizace a barva (HUD).</summary>
    public static IReadOnlyList<(string LocKey, Rgba Color)> Legend { get; } = new[]
    {
        ("power.legend.full", ColorFor(1.0)),
        ("power.legend.short", ColorFor(0.8)),
        ("power.legend.scarce", ColorFor(0.3)),
        ("power.legend.dark", ColorFor(0.0)),
    };

    /// <summary>Barva podle pokrytí: plno, šetří se, málo, tma.</summary>
    public static Rgba ColorFor(double coverage)
    {
        if (coverage >= 0.999)
        {
            return new Rgba(110, 210, 130);
        }

        if (coverage >= 0.6)
        {
            return new Rgba(226, 202, 88);
        }

        return coverage > 0.001 ? new Rgba(224, 132, 62) : new Rgba(214, 78, 70);
    }

    /// <summary>Řádek legendy, do kterého pokrytí patří.</summary>
    public static int LegendSlot(double coverage)
    {
        var color = ColorFor(coverage);
        for (int i = 0; i < Legend.Count; i++)
        {
            if (Legend[i].Color == color)
            {
                return i;
            }
        }

        return Legend.Count - 1;
    }

    /// <summary>Buňky sítě <paramref name="network"/> v dlaždicovém výřezu.</summary>
    public static void Paint(Simulation simulation, int network, int fromTileX, int fromTileY, int toTileX, int toTileY, float fade, IQuadSink sink)
    {
        if (fade <= 0.01f)
        {
            return;
        }

        int fromX = fromTileX >> NetworkSystem.CellShift;
        int toX = toTileX >> NetworkSystem.CellShift;
        int fromY = fromTileY >> NetworkSystem.CellShift;
        int toY = toTileY >> NetworkSystem.CellShift;
        for (int cellY = fromY; cellY <= toY; cellY++)
        {
            for (int cellX = fromX; cellX <= toX; cellX++)
            {
                int tileX = cellX * CellSize;
                int tileY = cellY * CellSize;
                double coverage = simulation.NetworkCoverageAt(network, tileX, tileY);
                if (simulation.NetworkSupplyAt(network, tileX, tileY) <= 0 && coverage >= 0.999)
                {
                    continue;
                }

                var color = ColorFor(coverage);
                var rect = new RectI(tileX * TileSize, tileY * TileSize, CellSize * TileSize, CellSize * TileSize);
                sink.Fill(rect, color * (FillAlpha * fade));
                sink.Fill(new RectI(rect.X, rect.Y, rect.Width, Border), color * (0.7f * fade));
                sink.Fill(new RectI(rect.X, rect.Y, Border, rect.Height), color * (0.7f * fade));
            }
        }
    }
}
