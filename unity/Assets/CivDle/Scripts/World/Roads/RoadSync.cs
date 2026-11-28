#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Roads
{
    /// <summary>
    /// Silnice ve scéně (převod MonoGame <c>RoadRenderer.Draw</c>).
    ///
    /// <para>Kreslí <see cref="RoadPainter"/> (čistá kresba v <c>CivDle.Art</c>)
    /// do sítí po čtvercích 32×32 dlaždic. Oproti návrhu (Tilemap s dlaždicí
    /// podle sousedů) se to ukázalo jako lepší cesta: dlažba má vzorek podle
    /// hashe každé dlaždice, takže by z ní byly tisíce různých dlaždic,
    /// a síť nakreslí pixel po pixelu totéž co MonoGame jedním vykreslením
    /// na čtverec.</para>
    ///
    /// <list type="bullet">
    /// <item><description><b>Zblízka</b> (od <see cref="RoadPainter.DetailZoom"/>):
    /// obrubník, povrch podle éry, hřeben, křižovatky, značení.</description></item>
    /// <item><description><b>Z dálky</b>: jen tvar vozovky.</description></item>
    /// <item><description><b>Z výšky</b> (pod <see cref="RoadPainter.NetworkZoom"/>):
    /// plné dlaždice sítě po čtvercích 128×128, rozřazené ze seznamu silnic
    /// — dotaz na každou dlaždici by z výšky stál stovky tisíc dotazů.</description></item>
    /// </list>
    ///
    /// <para>Překresluje se, když se změní zástavba (ramena vedou i k budovám),
    /// počet silnic, terén (mosty) nebo éra (povrch); jednou za čas i bez
    /// změny — odebrání a přidání silnice v jednom snímku počet nezmění.</para>
    /// </summary>
    public sealed class RoadSync : IDisposable
    {
        /// <summary>Řazení uvnitř vrstvy <c>Roads</c> (pod silnicí jsou stromy, značky a stezky).</summary>
        public const int SortingOrder = 40;

        private const int ChunkTiles = 32;
        private const int NetworkChunkTiles = 128;
        private const int RebuildBudget = 4;
        private const int RefreshFrames = 240;
        private const int NetworkRefreshFrames = 90;

        private readonly ChunkMeshLayer _tiles;
        private readonly ChunkMeshLayer _network;
        private readonly TilePainter _tilePainter;
        private readonly NetworkPainter _networkPainter;

        public RoadSync(GameContent content, Transform parent, string sortingLayer, QuadBatch batch, WorldMaterials materials)
        {
            var painter = new RoadPainter(content);
            _tilePainter = new TilePainter(painter);
            _networkPainter = new NetworkPainter(painter);
            _tiles = new ChunkMeshLayer("Roads", parent, sortingLayer, SortingOrder, ChunkTiles, maxChunks: 160, batch, materials);
            _network = new ChunkMeshLayer("Road network", parent, sortingLayer, SortingOrder, NetworkChunkTiles, maxChunks: 96, batch, materials);
        }

        /// <summary>Vrstva zblízka (testy, diagnostika).</summary>
        public ChunkMeshLayer Tiles => _tiles;

        /// <summary>Vrstva z výšky (testy, diagnostika).</summary>
        public ChunkMeshLayer Network => _network;

        /// <summary>Srovná silnice s kamerou; volat jednou za snímek.</summary>
        public void Present(Simulation simulation, Camera2D camera)
        {
            var visible = CameraRig.VisibleTiles(camera);
            if (camera.Zoom < RoadPainter.NetworkZoom)
            {
                _tiles.Hide();
                _networkPainter.Prepare(simulation, NetworkChunkTiles, NetworkRefreshFrames);
                _network.Present(visible, _networkPainter.Version, _networkPainter, RebuildBudget);
                return;
            }

            _network.Hide();
            bool detailed = RoadPainter.IsDetailed(camera.Zoom);
            _tilePainter.Prepare(simulation, detailed);
            _tiles.Present(visible, Revision(simulation, detailed), _tilePainter, RebuildBudget, RefreshFrames);
        }

        public void Dispose()
        {
            _tiles.Dispose();
            _network.Dispose();
        }

        /// <summary>Otisk všeho, na čem kresba silnic zblízka závisí.</summary>
        private static long Revision(Simulation simulation, bool detailed)
        {
            unchecked
            {
                long hash = simulation.BuildingRevision;
                hash = hash * 31 + simulation.RoadTiles.Count;
                hash = hash * 31 + simulation.NpcRoadTiles.Count;
                hash = hash * 31 + simulation.NpcBuildings.Length;
                hash = hash * 31 + simulation.TerrainRevision;
                hash = hash * 31 + simulation.CurrentEraIndex;
                return hash * 2 + (detailed ? 1 : 0);
            }
        }

        /// <summary>Kresba čtverce zblízka.</summary>
        private sealed class TilePainter : IChunkPainter
        {
            private readonly RoadPainter _painter;
            private Simulation? _simulation;
            private bool _detailed;

            public TilePainter(RoadPainter painter) => _painter = painter;

            public void Prepare(Simulation simulation, bool detailed)
            {
                _simulation = simulation;
                _detailed = detailed;
            }

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink) =>
                _painter.Paint(_simulation!, minTileX, minTileY, tiles, _detailed, sink);
        }

        /// <summary>
        /// Kresba z výšky: silnice ze seznamů rozřazené po čtvercích. Rozřazení
        /// se obnoví, jen když se změní počet silnic, a nejvýš jednou za
        /// <c>refreshFrames</c> snímků (jako upečená mapa hustoty v MonoGame).
        /// </summary>
        private sealed class NetworkPainter : IChunkPainter
        {
            private readonly RoadPainter _painter;
            private readonly Dictionary<long, List<long>> _buckets = new Dictionary<long, List<long>>();
            private readonly Stack<List<long>> _spare = new Stack<List<long>>();
            private int _roadsSeen = -1;
            private int _npcRoadsSeen = -1;
            private int _frame;
            private int _builtFrame = int.MinValue / 2;
            private int _chunkTiles;
            private Rgba _color;

            public NetworkPainter(RoadPainter painter) => _painter = painter;

            /// <summary>Zvedne se s každým novým rozřazením.</summary>
            public long Version { get; private set; }

            public void Prepare(Simulation simulation, int chunkTiles, int refreshFrames)
            {
                _frame++;
                _chunkTiles = chunkTiles;
                _color = _painter.NetworkColorFor(simulation);
                bool changed = simulation.RoadTiles.Count != _roadsSeen || simulation.NpcRoadTiles.Count != _npcRoadsSeen;
                if (!changed || _frame - _builtFrame < refreshFrames)
                {
                    return;
                }

                _roadsSeen = simulation.RoadTiles.Count;
                _npcRoadsSeen = simulation.NpcRoadTiles.Count;
                _builtFrame = _frame;
                foreach (var list in _buckets.Values)
                {
                    list.Clear();
                    _spare.Push(list);
                }

                _buckets.Clear();
                Sort(simulation.RoadTiles);
                Sort(simulation.NpcRoadTiles);
                Version++;
            }

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink)
            {
                if (!_buckets.TryGetValue(Key(FloorDiv(minTileX, tiles), FloorDiv(minTileY, tiles)), out var bucket))
                {
                    return;
                }

                for (int i = 0; i < bucket.Count; i++)
                {
                    RoadPainter.PaintNetworkTile((int)(bucket[i] >> 32), (int)bucket[i], _color, sink);
                }
            }

            private void Sort(IReadOnlyList<RoadTile> roads)
            {
                for (int i = 0; i < roads.Count; i++)
                {
                    long key = Key(FloorDiv(roads[i].X, _chunkTiles), FloorDiv(roads[i].Y, _chunkTiles));
                    if (!_buckets.TryGetValue(key, out var bucket))
                    {
                        bucket = _spare.Count > 0 ? _spare.Pop() : new List<long>();
                        _buckets[key] = bucket;
                    }

                    bucket.Add(Key(roads[i].X, roads[i].Y));
                }
            }

            private static long Key(int x, int y) => ((long)x << 32) | (uint)y;

            private static int FloorDiv(int value, int divisor) =>
                value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
        }
    }
}
