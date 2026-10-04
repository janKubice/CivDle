using UnityEngine;

namespace CivDle.World
{
    /// <summary>
    /// Jediné místo, kde se převádí souřadnice hry na souřadnice Unity
    /// (docs/unity/02-architektura.md §7.1).
    ///
    /// <list type="bullet">
    /// <item><description><b>Hra</b> (jádro, logika, kresba): dlaždice (x, y),
    /// „world pixely" = dlaždice × 16, <b>Y roste dolů</b>; obrazovka má počátek
    /// vlevo nahoře.</description></item>
    /// <item><description><b>Unity:</b> 1 jednotka = 1 dlaždice, <b>Y roste
    /// nahoru</b>; obrazovka (Input System) má počátek vlevo dole.</description></item>
    /// </list>
    ///
    /// <para>Dlaždice (x, y) zabírá v Unity čtverec [x, x+1] × [−y−1, −y].</para>
    /// </summary>
    public static class TileSpace
    {
        /// <summary>World pixely na dlaždici (MonoGame <c>TerrainRenderer.TileSize</c>).</summary>
        public const float PixelsPerTile = 16f;

        /// <summary>Levý horní roh dlaždice v Unity.</summary>
        public static Vector3 TileCorner(int x, int y) => new Vector3(x, -y, 0f);

        /// <summary>Střed dlaždice v Unity.</summary>
        public static Vector3 TileCenter(int x, int y) => new Vector3(x + 0.5f, -y - 0.5f, 0f);

        /// <summary>Bod ve world pixelech hry → Unity.</summary>
        public static Vector3 FromWorldPixels(System.Numerics.Vector2 point) =>
            new Vector3(point.X / PixelsPerTile, -point.Y / PixelsPerTile, 0f);

        /// <summary>Bod v Unity → world pixely hry.</summary>
        public static System.Numerics.Vector2 ToWorldPixels(Vector3 point) =>
            new System.Numerics.Vector2(point.x * PixelsPerTile, -point.y * PixelsPerTile);

        /// <summary>Bod obrazovky z Unity (počátek vlevo dole) → obrazovka hry (vlevo nahoře).</summary>
        public static System.Numerics.Vector2 FromUnityScreen(Vector2 screen, int screenHeight) =>
            new System.Numerics.Vector2(screen.x, screenHeight - screen.y);

        /// <summary>Dlaždice pod bodem ve world pixelech hry.</summary>
        public static Vector2Int TileAtWorldPixels(System.Numerics.Vector2 point) =>
            new Vector2Int(Mathf.FloorToInt(point.X / PixelsPerTile), Mathf.FloorToInt(point.Y / PixelsPerTile));
    }
}
