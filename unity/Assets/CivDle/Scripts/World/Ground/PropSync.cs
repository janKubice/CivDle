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
    /// Věci, které stojí na zemi a nejsou budovy: těžitelné uzly (stromy,
    /// kameny), landmarky, nálezy a zvláštní místa pro výpravy.
    ///
    /// <list type="bullet">
    /// <item><description><b>Stromy a kameny</b> — síť po čtvercích ve vrstvě
    /// <c>Roads</c> pod silnicí (MonoGame je kreslil před silnicemi); jejich
    /// velikost závisí na vytěžení, takže se čtverce obnovují i bez změny
    /// zástavby. Naklikané stromy (padají, dorůstají) jdou zvlášť každý
    /// snímek.</description></item>
    /// <item><description><b>Landmarky</b> — síť po čtvercích ve vrstvě
    /// <c>GroundOverlay</c> (sebrané zmizí, proto obnovování).</description></item>
    /// <item><description><b>Nálezy a zvláštní místa</b> — pulzují a pohupují
    /// se, kreslí se každý snímek.</description></item>
    /// </list>
    ///
    /// <para>Nic z toho se nekreslí v pohledu z výšky.</para>
    /// </summary>
    public sealed class PropSync : IDisposable
    {
        /// <summary>Řazení stromů ve vrstvě <c>Roads</c> (silnice mají 40).</summary>
        public const int HarvestableOrder = 10;

        /// <summary>Řazení nálezů ve vrstvě <c>Roads</c>.</summary>
        public const int DiscoveryOrder = 20;

        /// <summary>Řazení zvláštních míst ve vrstvě <c>Roads</c>.</summary>
        public const int PoiOrder = 30;

        /// <summary>Řazení landmarků ve vrstvě <c>GroundOverlay</c> (nad překryvy na zemi).</summary>
        public const int LandmarkOrder = 40;

        private const int ChunkTiles = 32;
        private const int HarvestRefreshFrames = 30;
        private const int LandmarkRefreshFrames = 60;

        private readonly HarvestablePainter _harvestables;
        private readonly LandmarkPainter _landmarks;
        private readonly MarkerPainter _markers;
        private readonly ChunkMeshLayer _harvestLayer;
        private readonly ImmediateLayer _choppedLayer;
        private readonly ChunkMeshLayer _landmarkLayer;
        private readonly ImmediateLayer _discoveryLayer;
        private readonly ImmediateLayer _poiLayer;
        private readonly HarvestChunks _harvestChunks;
        private readonly LandmarkChunks _landmarkChunks;

        public PropSync(GameContent content, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _harvestables = new HarvestablePainter(content, sprites);
            _landmarks = new LandmarkPainter(content, sprites);
            _markers = new MarkerPainter(content, sprites);
            Chops = new HarvestChops();
            _harvestChunks = new HarvestChunks(_harvestables, Chops);
            _landmarkChunks = new LandmarkChunks(_landmarks);
            _harvestLayer = new ChunkMeshLayer("Harvestables", parent, SortingLayers.Roads, HarvestableOrder, ChunkTiles, 160, batch, materials);
            _choppedLayer = new ImmediateLayer("Chopped", parent, SortingLayers.Roads, HarvestableOrder + 1, batch, materials);
            _landmarkLayer = new ChunkMeshLayer("Landmarks", parent, SortingLayers.GroundOverlay, LandmarkOrder, ChunkTiles, 160, batch, materials);
            _discoveryLayer = new ImmediateLayer("Discoveries", parent, SortingLayers.Roads, DiscoveryOrder, batch, materials);
            _poiLayer = new ImmediateLayer("Points of interest", parent, SortingLayers.Roads, PoiOrder, batch, materials);
        }

        /// <summary>Naklikané stromy (kácení kliknutím — zapisuje interakce ve F3).</summary>
        public HarvestChops Chops { get; }

        /// <summary>Vrstva stromů a kamenů (testy, diagnostika).</summary>
        public ChunkMeshLayer Harvestables => _harvestLayer;

        /// <summary>Vrstva landmarků (testy, diagnostika).</summary>
        public ChunkMeshLayer Landmarks => _landmarkLayer;

        public void Present(Simulation simulation, Camera2D camera, float time, float deltaTime)
        {
            Chops.Update(deltaTime);
            var visible = CameraRig.VisibleTiles(camera);
            var center = new Vector2Int(visible.xMin + visible.width / 2, visible.yMin + visible.height / 2);
            bool individuals = WorldLod.ShowsIndividuals(camera.Zoom);

            // Landmarky: z výšky jsou pod rozlišením a dotaz na desítky tisíc
            // dlaždic by žral snímky.
            if (_landmarks.HasAny && camera.Zoom >= DetailLevel.Scale(LandmarkPainter.MinZoom))
            {
                _landmarkChunks.Prepare(simulation);
                _landmarkLayer.Present(visible, 0, _landmarkChunks, budget: 2, LandmarkRefreshFrames);
            }
            else
            {
                _landmarkLayer.Hide();
            }

            if (individuals && HarvestablePainter.IsVisible(camera.Zoom)
                && DetailLevel.FitsBudget(visible.xMin, visible.yMin, visible.xMax, visible.yMax))
            {
                _harvestChunks.Prepare(simulation);
                long revision = GroundSync.OccupancyRevision(simulation) * 31 + Chops.Revision;
                _harvestLayer.Present(visible, revision, _harvestChunks, budget: 3, HarvestRefreshFrames);

                if (Chops.Count > 0)
                {
                    var sink = _choppedLayer.Begin(center);
                    _harvestables.PaintChopped(simulation, Chops, visible.xMin, visible.yMin, visible.xMax, visible.yMax, sink);
                    _choppedLayer.End();
                }
                else
                {
                    _choppedLayer.Hide();
                }
            }
            else
            {
                _harvestLayer.Hide();
                _choppedLayer.Hide();
            }

            if (individuals && MarkerPainter.ShowsDiscoveries(camera.Zoom))
            {
                var sink = _discoveryLayer.Begin(center);
                _markers.PaintDiscoveries(simulation, visible.xMin, visible.yMin, visible.xMax, visible.yMax, time, sink);
                _discoveryLayer.End();
            }
            else
            {
                _discoveryLayer.Hide();
            }

            if (individuals)
            {
                var sink = _poiLayer.Begin(center);
                _markers.PaintPointsOfInterest(simulation, visible.xMin, visible.yMin, visible.xMax, visible.yMax, time, sink);
                _poiLayer.End();
            }
            else
            {
                _poiLayer.Hide();
            }
        }

        public void Dispose()
        {
            _harvestLayer.Dispose();
            _choppedLayer.Dispose();
            _landmarkLayer.Dispose();
            _discoveryLayer.Dispose();
            _poiLayer.Dispose();
        }

        private sealed class HarvestChunks : IChunkPainter
        {
            private readonly HarvestablePainter _painter;
            private readonly HarvestChops _chops;
            private Simulation? _simulation;

            public HarvestChunks(HarvestablePainter painter, HarvestChops chops)
            {
                _painter = painter;
                _chops = chops;
            }

            public void Prepare(Simulation simulation) => _simulation = simulation;

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink) =>
                _painter.Paint(_simulation!, minTileX, minTileY, tiles, _chops, sink);
        }

        private sealed class LandmarkChunks : IChunkPainter
        {
            private readonly LandmarkPainter _painter;
            private Simulation? _simulation;

            public LandmarkChunks(LandmarkPainter painter) => _painter = painter;

            public void Prepare(Simulation simulation) => _simulation = simulation;

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink) =>
                _painter.Paint(_simulation!, minTileX, minTileY, tiles, sink);
        }
    }
}
