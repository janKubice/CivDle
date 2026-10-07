#nullable enable
using System;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Life
{
    /// <summary>
    /// Ambientní život města (docs/unity/04-roadmapa.md, F4 bod 6) — co se
    /// hýbe, i když hráč nic nedělá. Zatím kouř z komínů, chvění nad hutěmi
    /// a hejna ptáků (<see cref="AmbientLifePainter"/>): bez stavu, z času
    /// a polohy, ve vrstvě vzduchu nad střechami.
    ///
    /// <para>Čas běží herní rychlostí — v pauze město stojí (MonoGame
    /// <c>worldDt</c>). Simulaci jen čte.</para>
    /// </summary>
    public sealed class LifeSync : IDisposable
    {
        /// <summary>Řazení kouře a ptáků ve vrstvě vzduchu — nad střechami, pod třískami.</summary>
        public const int AmbientOrder = 10;

        private readonly AmbientLifePainter _ambient;
        private readonly ImmediateLayer _ambientLayer;
        private float _time;

        public LifeSync(GameContent content, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _ambient = new AmbientLifePainter(content);
            _ambientLayer = new ImmediateLayer("Smoke and birds", parent, SortingLayers.Air, AmbientOrder, batch, materials);
        }

        /// <summary>Obdélníků kouře a ptáků v posledním snímku (testy).</summary>
        public int AmbientQuads => _ambientLayer.QuadCount;

        /// <param name="worldDeltaTime">Herní čas od minula (0 při pauze).</param>
        public void Present(Simulation simulation, Camera2D camera, float worldDeltaTime)
        {
            _time += worldDeltaTime;
            if (!AmbientLifePainter.IsVisible(camera.Zoom))
            {
                _ambientLayer.Hide();
                return;
            }

            var (min, max) = camera.VisibleWorldBounds();
            var view = new RectI(
                (int)Math.Floor(min.X), (int)Math.Floor(min.Y),
                (int)Math.Ceiling(max.X - min.X), (int)Math.Ceiling(max.Y - min.Y));
            var tiles = CameraRig.VisibleTiles(camera);
            var sink = _ambientLayer.Begin(new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2));
            _ambient.Paint(simulation, view, camera.Zoom, _time, sink);
            _ambientLayer.End();
            if (_ambientLayer.QuadCount == 0)
            {
                _ambientLayer.Hide();
            }
        }

        public void Dispose() => _ambientLayer.Dispose();
    }
}
