#nullable enable
using System;
using CivDle.Art;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Ground
{
    /// <summary>
    /// Co leží na zemi pod vším ostatním: biomové dekorace (kvítí, keře) a
    /// zpevněná zem pod městem — obojí jako sítě po čtvercích ve vrstvě
    /// <c>Ground</c> nad terénem.
    ///
    /// <para>Pořadí jako v MonoGame: terén → dekorace → zpevněná zem (dlažba
    /// dekorace ve městě přikryje, zeleň zbude v parcích).</para>
    /// </summary>
    public sealed class GroundSync : IDisposable
    {
        /// <summary>Řazení dekorací ve vrstvě <c>Ground</c> (terén je 0).</summary>
        public const int DecorationOrder = 10;

        /// <summary>Řazení zpevněné země ve vrstvě <c>Ground</c>.</summary>
        public const int UrbanGroundOrder = 20;

        private const int ChunkTiles = 32;

        private readonly DecorationPainter _decorations;
        private readonly UrbanGroundPainter _urban;
        private readonly ChunkMeshLayer _decorationLayer;
        private readonly ChunkMeshLayer _urbanLayer;
        private readonly DecorationChunks _decorationChunks;
        private readonly UrbanChunks _urbanChunks;

        public GroundSync(GameContent content, long seed, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _decorations = new DecorationPainter(content, seed, sprites);
            _urban = new UrbanGroundPainter(content);
            _decorationChunks = new DecorationChunks(_decorations);
            _urbanChunks = new UrbanChunks(_urban);
            _decorationLayer = new ChunkMeshLayer("Decorations", parent, SortingLayers.Ground, DecorationOrder, ChunkTiles, 160, batch, materials);
            _urbanLayer = new ChunkMeshLayer("Urban ground", parent, SortingLayers.Ground, UrbanGroundOrder, ChunkTiles, 160, batch, materials);
        }

        /// <summary>Vrstva dekorací (testy, diagnostika).</summary>
        public ChunkMeshLayer Decorations => _decorationLayer;

        /// <summary>Vrstva zpevněné země (testy, diagnostika).</summary>
        public ChunkMeshLayer UrbanGround => _urbanLayer;

        public void Present(Simulation simulation, Camera2D camera, float deltaTime)
        {
            var visible = CameraRig.VisibleTiles(camera);

            // Dekorace jen zblízka a jen do rozpočtu práce za snímek (nastavení kvality).
            if (_decorations.IsVisible(camera.Zoom)
                && DetailLevel.FitsBudget(visible.xMin, visible.yMin, visible.xMax, visible.yMax))
            {
                _decorationChunks.Prepare(simulation);
                _decorationLayer.Present(visible, OccupancyRevision(simulation), _decorationChunks, budget: 4);
            }
            else
            {
                _decorationLayer.Hide();
            }

            _urban.Update(deltaTime, simulation);
            if (_urban.IsEmpty)
            {
                _urbanLayer.Hide();
            }
            else
            {
                _urbanLayer.Present(visible, _urban.Version, _urbanChunks, budget: 4);
            }
        }

        public void Dispose()
        {
            _decorationLayer.Dispose();
            _urbanLayer.Dispose();
        }

        /// <summary>Otisk zástavby, na které záleží, kde nic neroste.</summary>
        internal static long OccupancyRevision(Simulation simulation)
        {
            unchecked
            {
                long hash = simulation.BuildingRevision;
                hash = hash * 31 + simulation.RoadTiles.Count;
                hash = hash * 31 + simulation.NpcRoadTiles.Count;
                hash = hash * 31 + simulation.NpcBuildings.Length;
                return hash * 31 + simulation.TerrainRevision;
            }
        }

        private sealed class DecorationChunks : IChunkPainter
        {
            private readonly DecorationPainter _painter;
            private Simulation? _simulation;

            public DecorationChunks(DecorationPainter painter) => _painter = painter;

            public void Prepare(Simulation simulation) => _simulation = simulation;

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink) =>
                _painter.Paint(_simulation!.Terrain, _simulation, minTileX, minTileY, tiles, sink);
        }

        private sealed class UrbanChunks : IChunkPainter
        {
            private readonly UrbanGroundPainter _painter;

            public UrbanChunks(UrbanGroundPainter painter) => _painter = painter;

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink) =>
                _painter.Paint(minTileX, minTileY, tiles, sink);
        }
    }
}
