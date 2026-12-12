#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using UnityEngine;

namespace CivDle.World.Meshes
{
    /// <summary>Malíř jednoho čtverce dlaždic pro <see cref="ChunkMeshLayer"/>.</summary>
    public interface IChunkPainter
    {
        /// <summary>Nakreslí dlaždice [<paramref name="minTileX"/>, +<paramref name="tiles"/>) × [<paramref name="minTileY"/>, +<paramref name="tiles"/>).</summary>
        void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink);
    }

    /// <summary>
    /// Vrstva světa jako sítě po čtvercích dlaždic (silnice, porost, stromy,
    /// zpevněná zem) — obdoba <c>TerrainChunkSync</c>, jen místo textury je
    /// v každém čtverci síť z malíře (<see cref="IChunkPainter"/>).
    ///
    /// <list type="bullet">
    /// <item><description>Čtverec, který ještě nikdy nakreslený nebyl, se nakreslí
    /// hned — v obraze nesmí zůstat díra.</description></item>
    /// <item><description>Po změně revize (zástavba, silnice, éra…) nebo po
    /// uplynutí obnovovací doby se čtverce překreslují postupně, nejbližší
    /// ke středu pohledu napřed, nejvýš daný počet za snímek.</description></item>
    /// <item><description>Nad stropem se vrací do poolu čtverce, které nejsou
    /// vidět.</description></item>
    /// </list>
    ///
    /// <para>Kořen čtverce stojí v jeho jihozápadním rohu; řadí se tak od severu
    /// k jihu (Custom Axis) jako budovy.</para>
    /// </summary>
    public sealed class ChunkMeshLayer : IDisposable
    {
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int FlickerId = Shader.PropertyToID("_Flicker");

        private readonly Transform _root;
        private readonly string _sortingLayer;
        private readonly int _sortingOrder;
        private readonly int _chunkTiles;
        private readonly int _maxChunks;
        private readonly QuadBatch _batch;
        private readonly WorldMaterials _materials;
        private readonly Dictionary<long, Chunk> _chunks = new Dictionary<long, Chunk>();
        private readonly Stack<Chunk> _pool = new Stack<Chunk>();
        private readonly List<Chunk> _dirty = new List<Chunk>();
        private readonly List<Chunk> _missing = new List<Chunk>();

        /// <summary>Kolik dosud nenakreslených chunků se za snímek nakreslí vždy (malý výřez = celý hned).</summary>
        public const int MinNewPerFrame = 2;

        /// <summary>
        /// Nad <see cref="MinNewPerFrame"/> se nové chunky kreslí jen do tohoto
        /// času za snímek (ms) a zbytek v dalších snímcích, nejbližší napřed.
        /// Dřív se při rychlém oddálení kreslily všechny najednou — silnice
        /// a budovy velkého města zasekly jediný snímek na desetiny sekundy.
        /// </summary>
        public const double NewChunkMilliseconds = 3.0;
        private readonly List<long> _evict = new List<long>();
        private readonly List<Material> _scratchMaterials = new List<Material>();
        private readonly ReusableComparer<Chunk> _byDistance;
        private readonly ReusableComparer<long> _bySeen;
        private readonly bool _additive;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private float _intensity = 1f;
        private float _flicker;
        private int _frame;
        private Vector2 _viewCenter;

        /// <param name="name">Jméno kořene ve scéně.</param>
        /// <param name="chunkTiles">Strana čtverce v dlaždicích.</param>
        /// <param name="maxChunks">Strop čtverců v paměti (viditelné se nevracejí nikdy).</param>
        /// <param name="additive">Čtverce se sčítají (světla) — viz <see cref="QuadBatch"/> a <see cref="SetIntensity"/>.</param>
        public ChunkMeshLayer(
            string name, Transform parent, string sortingLayer, int sortingOrder, int chunkTiles, int maxChunks,
            QuadBatch batch, WorldMaterials materials, bool additive = false)
        {
            _additive = additive;
            _root = new GameObject(name).transform;
            _root.SetParent(parent, worldPositionStays: false);
            _sortingLayer = sortingLayer;
            _sortingOrder = sortingOrder;
            _chunkTiles = chunkTiles;
            _maxChunks = maxChunks;
            _batch = batch;
            _materials = materials;
            _byDistance = new ReusableComparer<Chunk>((a, b) => Distance(a).CompareTo(Distance(b)));
            _bySeen = new ReusableComparer<long>((a, b) => _chunks[a].SeenFrame.CompareTo(_chunks[b].SeenFrame));
        }

        /// <summary>Čtverců v paměti.</summary>
        public int ChunkCount => _chunks.Count;

        /// <summary>Kolikrát se celkem kreslilo (diagnostika, testy).</summary>
        public int PaintCount { get; private set; }

        /// <summary>Kolik obdélníků mají čtverce právě vidět (diagnostika).</summary>
        public int VisibleQuads { get; private set; }

        /// <summary>
        /// Srovná čtverce s výřezem; volat jednou za snímek.
        /// </summary>
        /// <param name="visibleTiles">Viditelné dlaždice (souřadnice hry, Y dolů).</param>
        /// <param name="revision">Otisk všeho, na čem kresba závisí — změna = překreslit.</param>
        /// <param name="budget">Kolik už nakreslených čtverců smí překreslit za snímek.</param>
        /// <param name="refreshFrames">Po kolika snímcích se čtverec překreslí i bez změny revize (0 = nikdy).</param>
        public void Present(RectInt visibleTiles, long revision, IChunkPainter painter, int budget, int refreshFrames = 0)
        {
            _frame++;
            if (!_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(true);
            }

            int minX = FloorDiv(visibleTiles.xMin, _chunkTiles);
            int minY = FloorDiv(visibleTiles.yMin, _chunkTiles);
            int maxX = FloorDiv(visibleTiles.xMax, _chunkTiles);
            int maxY = FloorDiv(visibleTiles.yMax, _chunkTiles);
            _viewCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);

            _dirty.Clear();
            _missing.Clear();
            VisibleQuads = 0;
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    long key = ((long)cx << 32) | (uint)cy;
                    if (!_chunks.TryGetValue(key, out var chunk))
                    {
                        chunk = _pool.Count > 0 ? _pool.Pop() : NewChunk();
                        chunk.Place(cx, cy, _chunkTiles);
                        chunk.Revision = long.MinValue;
                        chunk.Quads = 0;
                        _chunks[key] = chunk;
                        _missing.Add(chunk);
                    }
                    else if (chunk.Revision == long.MinValue)
                    {
                        _missing.Add(chunk); // ještě nenakreslený (nebo zneplatněný celý)
                    }
                    else if (chunk.Revision != revision || (refreshFrames > 0 && _frame - chunk.PaintedFrame >= refreshFrames))
                    {
                        _dirty.Add(chunk);
                    }

                    chunk.SeenFrame = _frame;
                    chunk.Show();
                    VisibleQuads += chunk.Quads;
                }
            }

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long limit = (long)(NewChunkMilliseconds * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            if (_missing.Count > 0)
            {
                // Nejbližší ke středu napřed; pár vždy, dál jen do časového limitu.
                if (_missing.Count > MinNewPerFrame)
                {
                    _missing.Sort(_byDistance);
                }

                for (int i = 0; i < _missing.Count; i++)
                {
                    if (i >= MinNewPerFrame && System.Diagnostics.Stopwatch.GetTimestamp() - start > limit)
                    {
                        break;
                    }

                    Paint(_missing[i], painter, revision);
                    VisibleQuads += _missing[i].Quads;
                }
            }

            if (_dirty.Count > 0)
            {
                // Přepékání zastaralých: nejvýš „budget" za snímek a jen dokud
                // zbývá čas (aspoň jeden, ať se obraz vždy posune dál).
                _dirty.Sort(_byDistance);
                for (int i = 0; i < _dirty.Count && i < budget; i++)
                {
                    if (i > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - start > limit)
                    {
                        break;
                    }

                    Paint(_dirty[i], painter, revision);
                }
            }

            HideAndEvict();
        }

        /// <summary>
        /// Síla aditivní vrstvy (shader <c>CivDle/SpriteAdditive</c>, <c>_Intensity</c>):
        /// čtverce upečené na plnou sílu se ztlumí materiálem, bez překreslení.
        /// Nastavuje se jen při změně.
        /// </summary>
        public void SetIntensity(float intensity)
        {
            if (Mathf.Approximately(intensity, _intensity))
            {
                return;
            }

            _intensity = intensity;
            ApplyProperties();
        }

        /// <summary>
        /// Mihotání upečených oken (shader <c>CivDle/SpriteAdditive</c>,
        /// <c>_Flicker</c>, fáze ve vrcholech — viz <c>IFlickerSink</c>):
        /// 1 = mihotají, 0 = stálý jas. Nastavuje se jen při změně.
        /// </summary>
        public void SetFlicker(float amount)
        {
            if (Mathf.Approximately(amount, _flicker))
            {
                return;
            }

            _flicker = amount;
            ApplyProperties();
        }

        /// <summary>Vrstva se teď nekreslí (jiné přiblížení) — čtverce zůstanou v paměti.</summary>
        public void Hide()
        {
            if (_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(false);
            }
        }

        /// <summary>Zahodí kresbu všech čtverců (příští zobrazení je nakreslí znovu).</summary>
        public void Invalidate()
        {
            foreach (var chunk in _chunks.Values)
            {
                chunk.Revision = long.MinValue;
            }
        }

        public void Dispose()
        {
            foreach (var chunk in _chunks.Values)
            {
                chunk.Destroy();
            }

            while (_pool.Count > 0)
            {
                _pool.Pop().Destroy();
            }

            _chunks.Clear();
            UnityObjects.Release(_root.gameObject);
        }

        private void Paint(Chunk chunk, IChunkPainter painter, long revision)
        {
            int minTileX = chunk.X * _chunkTiles;
            int minTileY = chunk.Y * _chunkTiles;
            _batch.Begin(new Vector2(minTileX, -(minTileY + _chunkTiles)), _additive);
            painter.Paint(minTileX, minTileY, _chunkTiles, _batch);
            chunk.Quads = _batch.QuadCount;
            _batch.WriteTo(chunk.Mesh, _materials, _scratchMaterials);
            chunk.SetMaterials(_scratchMaterials);
            chunk.Revision = revision;
            chunk.PaintedFrame = _frame;
            PaintCount++;
        }

        /// <summary>Schová čtverce mimo výřez; nad stropem vrátí do poolu ty nejdéle neviděné.</summary>
        private void HideAndEvict()
        {
            _evict.Clear();
            foreach (var pair in _chunks)
            {
                if (pair.Value.SeenFrame != _frame)
                {
                    pair.Value.Hide();
                    _evict.Add(pair.Key);
                }
            }

            int excess = _chunks.Count - _maxChunks;
            if (excess <= 0)
            {
                return;
            }

            _evict.Sort(_bySeen);
            for (int i = 0; i < _evict.Count && i < excess; i++)
            {
                var chunk = _chunks[_evict[i]];
                _chunks.Remove(_evict[i]);
                chunk.Mesh.Clear();
                _pool.Push(chunk);
            }
        }

        private Chunk NewChunk()
        {
            var chunk = new Chunk(_root, _sortingLayer, _sortingOrder);
            if (_additive)
            {
                FillBlock();
                chunk.SetProperties(_block);
            }

            return chunk;
        }

        private void FillBlock()
        {
            _block.SetFloat(IntensityId, _intensity);
            _block.SetFloat(FlickerId, _flicker);
        }

        private void ApplyProperties()
        {
            FillBlock();
            foreach (var chunk in _chunks.Values)
            {
                chunk.SetProperties(_block);
            }

            foreach (var chunk in _pool)
            {
                chunk.SetProperties(_block);
            }
        }

        private float Distance(Chunk chunk) => (new Vector2(chunk.X, chunk.Y) - _viewCenter).sqrMagnitude;

        private static int FloorDiv(int value, int divisor) =>
            value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

        private sealed class Chunk
        {
            private readonly GameObject _gameObject;
            private readonly MeshRenderer _renderer;
            private readonly List<Material> _current = new List<Material>();

            public Chunk(Transform root, string sortingLayer, int sortingOrder)
            {
                _gameObject = new GameObject("Chunk");
                _gameObject.transform.SetParent(root, worldPositionStays: false);
                Mesh = new Mesh { name = "CivDle chunk", hideFlags = HideFlags.DontSave };
                Mesh.MarkDynamic();
                _gameObject.AddComponent<MeshFilter>().sharedMesh = Mesh;
                _renderer = _gameObject.AddComponent<MeshRenderer>();
                _renderer.sortingLayerName = sortingLayer;
                _renderer.sortingOrder = sortingOrder;
                _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
            }

            public Mesh Mesh { get; }

            public void SetProperties(MaterialPropertyBlock block) => _renderer.SetPropertyBlock(block);

            public int X { get; private set; }

            public int Y { get; private set; }

            public long Revision { get; set; } = long.MinValue;

            public int PaintedFrame { get; set; }

            public int SeenFrame { get; set; }

            public int Quads { get; set; }

            public void Place(int x, int y, int tiles)
            {
                X = x;
                Y = y;
                Revision = long.MinValue;
                _gameObject.name = $"Chunk {x},{y}";
                _gameObject.transform.localPosition = new Vector3(x * tiles, -(y + 1) * tiles, 0f);
            }

            /// <summary>Materiály podsítí — přepisují se jen při změně (přiřazení pole alokuje).</summary>
            public void SetMaterials(List<Material> materials)
            {
                bool same = materials.Count == _current.Count;
                for (int i = 0; same && i < materials.Count; i++)
                {
                    same = materials[i] == _current[i];
                }

                if (same)
                {
                    return;
                }

                _current.Clear();
                _current.AddRange(materials);
                _renderer.sharedMaterials = materials.ToArray();
            }

            public void Show()
            {
                if (!_gameObject.activeSelf)
                {
                    _gameObject.SetActive(true);
                }
            }

            public void Hide()
            {
                if (_gameObject.activeSelf)
                {
                    _gameObject.SetActive(false);
                }
            }

            public void Destroy()
            {
                UnityObjects.Release(Mesh);
                UnityObjects.Release(_gameObject);
            }
        }
    }
}
