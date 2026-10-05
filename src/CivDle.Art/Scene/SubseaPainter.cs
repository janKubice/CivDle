using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Dosah podmořské sítě: světle tyrkysová plocha s okrajem tam, kde síť končí
/// (převod MonoGame <c>SubseaRenderer</c>). Informace o ploše — nad vodou,
/// pod vším ostatním; objevuje se a mizí plynule (<c>fade</c>).
/// </summary>
public static class SubseaPainter
{
    private const int TileSize = 16;
    private const float FillAlpha = 0.16f;
    private const float EdgeAlpha = 0.55f;
    private const int EdgeThickness = 2;

    private static readonly Rgba Fill = new(120, 220, 235);

    /// <summary>Je co kreslit?</summary>
    public static bool HasAny(Simulation simulation, float fade) =>
        fade > 0.01f && simulation.Subsea.IsEnabled && simulation.Subsea.CoveredTiles > 0;

    public static void Paint(Simulation simulation, int fromX, int fromY, int toX, int toY, float fade, IQuadSink sink)
    {
        var network = simulation.Subsea;
        for (int y = fromY; y <= toY; y++)
        {
            for (int x = fromX; x <= toX; x++)
            {
                if (!network.Covers(x, y))
                {
                    continue;
                }

                int px = x * TileSize;
                int py = y * TileSize;
                sink.Fill(new RectI(px, py, TileSize, TileSize), Fill * (FillAlpha * fade));
                var edge = Fill * (EdgeAlpha * fade);
                if (!network.Covers(x, y - 1))
                {
                    sink.Fill(new RectI(px, py, TileSize, EdgeThickness), edge);
                }

                if (!network.Covers(x, y + 1))
                {
                    sink.Fill(new RectI(px, py + TileSize - EdgeThickness, TileSize, EdgeThickness), edge);
                }

                if (!network.Covers(x - 1, y))
                {
                    sink.Fill(new RectI(px, py, EdgeThickness, TileSize), edge);
                }

                if (!network.Covers(x + 1, y))
                {
                    sink.Fill(new RectI(px + TileSize - EdgeThickness, py, EdgeThickness, TileSize), edge);
                }
            }
        }
    }
}
