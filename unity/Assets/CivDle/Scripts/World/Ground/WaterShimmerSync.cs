#nullable enable
using System;
using CivDle.Art.Scene;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Ground
{
    /// <summary>
    /// Třpyt na hladině (<see cref="WaterShimmerPainter"/>) — aditivní okamžitá
    /// vrstva hned nad terénem: odlesk patří na hladinu, ne přes to, co na ní
    /// pluje. Hloubka a pěna u břehu se pečou s terénem; tady je jen pohyb.
    /// Vlny běží herním časem (při pauze stojí).
    /// </summary>
    public sealed class WaterShimmerSync : IDisposable
    {
        /// <summary>Řazení ve vrstvě země — nad terénem (0), pod papírem a porostem.</summary>
        public const int SortingOrder = 2;

        private readonly ImmediateLayer _layer;
        private float _time;

        public WaterShimmerSync(Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _layer = new ImmediateLayer("Water shimmer", parent, SortingLayers.Ground, SortingOrder, batch, materials, additive: true);
        }

        /// <summary>Šupinek v posledním snímku (testy).</summary>
        public int Sparkles { get; private set; }

        /// <param name="worldDeltaTime">Herní čas od minula (0 při pauze).</param>
        public void Present(Simulation simulation, Camera2D camera, float worldDeltaTime)
        {
            _time += worldDeltaTime;
            if (!WaterShimmerPainter.IsVisible(camera.Zoom))
            {
                Sparkles = 0;
                _layer.Hide();
                return;
            }

            var (min, max) = camera.VisibleWorldBounds();
            var view = new RectI(
                (int)Math.Floor(min.X), (int)Math.Floor(min.Y),
                (int)Math.Ceiling(max.X - min.X), (int)Math.Ceiling(max.Y - min.Y));
            var tiles = CameraRig.VisibleTiles(camera);
            var sink = _layer.Begin(new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2));
            Sparkles = WaterShimmerPainter.Paint(simulation, view, camera.Zoom, _time, sink);
            _layer.End();
            if (Sparkles == 0)
            {
                _layer.Hide();
            }
        }

        public void Dispose() => _layer.Dispose();
    }
}
