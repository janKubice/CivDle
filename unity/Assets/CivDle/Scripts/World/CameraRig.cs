using CivDle.Logic.Scene;
using UnityEngine;

namespace CivDle.World
{
    /// <summary>
    /// Promítne logickou kameru hry (<see cref="Camera2D"/>) do kamery Unity.
    ///
    /// <para><see cref="Camera2D"/> zůstává zdrojem pravdy — pozice, zoom ke
    /// kurzoru, otřes i převody obrazovka ↔ svět počítá stejně jako v MonoGame
    /// verzi (stejné prahy detailu, stejný pocit z ovládání). Unity kamera jen
    /// kopíruje: <c>orthographicSize = výška okna / (2 · zoom · 16)</c>.</para>
    /// </summary>
    public static class CameraRig
    {
        /// <summary>Jak daleko před scénou kamera stojí (2D — jen aby viděla na z = 0).</summary>
        private const float CameraDepth = -10f;

        /// <summary>Nastaví Unity kameru podle logické; volat v <c>LateUpdate</c>.</summary>
        public static void Apply(Camera2D logic, Camera camera)
        {
            var position = TileSpace.FromWorldPixels(logic.ShakenPosition);
            camera.transform.position = new Vector3(position.x, position.y, CameraDepth);
            camera.orthographic = true;
            camera.orthographicSize = logic.ViewportHeight / (2f * logic.Zoom * TileSpace.PixelsPerTile);
        }

        /// <summary>
        /// Dlaždice pod bodem obrazovky Unity (Y nahoru, např. pozice myši) —
        /// pro výběr budovy a nástroje (výběr samotný: <c>BuildingGeometry.TryPick</c>).
        /// </summary>
        public static Vector2Int TileUnderScreen(Camera2D logic, Vector2 unityScreen)
        {
            var screen = TileSpace.FromUnityScreen(unityScreen, logic.ViewportHeight);
            return TileSpace.TileAtWorldPixels(logic.ScreenToWorld(screen));
        }

        /// <summary>Viditelné dlaždice (včetně okrajových) — pro synchronizaci pohledů jen u kamery.</summary>
        public static RectInt VisibleTiles(Camera2D logic)
        {
            var (min, max) = logic.VisibleWorldBounds();
            int minX = Mathf.FloorToInt(min.X / TileSpace.PixelsPerTile);
            int minY = Mathf.FloorToInt(min.Y / TileSpace.PixelsPerTile);
            int maxX = Mathf.CeilToInt(max.X / TileSpace.PixelsPerTile);
            int maxY = Mathf.CeilToInt(max.Y / TileSpace.PixelsPerTile);
            return new RectInt(minX, minY, maxX - minX, maxY - minY);
        }
    }
}
