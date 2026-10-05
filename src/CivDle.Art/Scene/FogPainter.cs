using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Mlha války (převod MonoGame <c>FogRenderer</c>): neprozkoumané čtverce
/// 8×8 dlaždic jsou tmavé, u hranice s prozkoumaným trochu prosvítají.
/// </summary>
public static class FogPainter
{
    private const int TileSize = 16;
    private const float Density = 1f;
    private const float EdgeDensity = 0.72f;

    private static readonly Rgba Night = new(6, 8, 14);

    public static void Paint(FogOfWar fog, RectI view, IQuadSink sink)
    {
        const int chunkPixels = FogOfWar.ChunkTiles * TileSize;
        int startX = FloorDiv(view.X, chunkPixels);
        int startY = FloorDiv(view.Y, chunkPixels);
        int endX = FloorDiv(view.Right, chunkPixels);
        int endY = FloorDiv(view.Bottom, chunkPixels);
        for (int cy = startY; cy <= endY; cy++)
        {
            for (int cx = startX; cx <= endX; cx++)
            {
                int tileX = cx * FogOfWar.ChunkTiles;
                int tileY = cy * FogOfWar.ChunkTiles;
                if (fog.IsExplored(tileX, tileY))
                {
                    continue;
                }

                float density = HasExploredNeighbour(fog, tileX, tileY) ? EdgeDensity : Density;
                sink.Fill(new RectI(cx * chunkPixels, cy * chunkPixels, chunkPixels, chunkPixels), Night * density);
            }
        }
    }

    private static bool HasExploredNeighbour(FogOfWar fog, int tileX, int tileY) =>
        fog.IsExplored(tileX + FogOfWar.ChunkTiles, tileY)
        || fog.IsExplored(tileX - FogOfWar.ChunkTiles, tileY)
        || fog.IsExplored(tileX, tileY + FogOfWar.ChunkTiles)
        || fog.IsExplored(tileX, tileY - FogOfWar.ChunkTiles);

    private static int FloorDiv(int value, int divisor)
    {
        int quotient = value / divisor;
        return value % divisor != 0 && (value < 0) != (divisor < 0) ? quotient - 1 : quotient;
    }
}
