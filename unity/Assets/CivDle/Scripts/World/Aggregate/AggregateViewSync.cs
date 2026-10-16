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

namespace CivDle.World.Aggregate
{
    /// <summary>
    /// Pohled z výšky (převod kreslicí části MonoGame <c>DensityMap</c>,
    /// game-feel-wow.md „koukni, jak to vyrostlo"): místo jednotlivých budov
    /// upečená hustota zástavby po čtvercích 64×64 buněk (384×384 dlaždic).
    ///
    /// <list type="bullet">
    /// <item><description><b>Den:</b> barva hustoty (čtvrti barvou, tahy) a nad
    /// ní reliéf (stín husté zástavby), krytí (1 − noc).</description></item>
    /// <item><description><b>Noc:</b> záře aditivně — rozmazaná (bilineární
    /// textura o půl buňky přes okraj) a ostrá jádra; město jako
    /// souhvězdí.</description></item>
    /// </list>
    ///
    /// <para>Peče <see cref="DensityBaker"/> + <see cref="DensityExtras"/>, jen
    /// když se změní zástavba, styly čtvrtí nebo síť silnic (ta se přepočítává
    /// nejvýš jednou za <see cref="RoadRefreshFrames"/> snímků).</para>
    /// </summary>
    public sealed class AggregateViewSync : IDisposable
    {
        /// <summary>Řazení ve vrstvě <c>Roads</c> — nad silniční sítí z výšky (40).</summary>
        public const int SortingOrder = 60;

        private const int Cells = DensityBaker.ChunkCells;
        private const int ChunkTiles = Cells * DensityBaker.CellTiles;
        private const int MaxChunks = 96;
        private const int RebakeBudget = 4;
        private const int RoadRefreshFrames = 90;

        private static readonly Rgba NightGlow = new(255, 196, 118);

        private readonly Transform _root;
        private readonly WorldMaterials _materials;
        private readonly DensityExtras _extras;
        private readonly Dictionary<long, Chunk> _chunks = new Dictionary<long, Chunk>();
        private readonly Stack<Chunk> _pool = new Stack<Chunk>();
        private readonly List<long> _evict = new List<long>();
        private readonly List<int> _scratch = new List<int>();
        private readonly int[] _counts = new int[Cells * Cells];
        private readonly Rgba[] _day = new Rgba[Cells * Cells];
        private readonly Rgba[] _night = new Rgba[Cells * Cells];
        private readonly Color32[] _upload = new Color32[Cells * Cells];
        private readonly ReusableComparer<long> _bySeen;
        private int _frame;
        private int _roadsSeen = -1;
        private int _roadsRefreshedFrame = int.MinValue / 2;

        public AggregateViewSync(GameContent content, Transform parent, WorldMaterials materials)
        {
            _root = new GameObject("Aggregate view").transform;
            _root.SetParent(parent, worldPositionStays: false);
            _materials = materials;
            _extras = new DensityExtras(content.Districts);
            _bySeen = new ReusableComparer<long>((a, b) => _chunks[a].SeenFrame.CompareTo(_chunks[b].SeenFrame));
        }

        /// <summary>Čtverců v paměti (diagnostika, testy).</summary>
        public int ChunkCount => _chunks.Count;

        /// <summary>Kolikrát se celkem peklo (diagnostika, testy).</summary>
        public int BakeCount { get; private set; }

        /// <summary>Srovná čtverce s výřezem; <paramref name="nightFactor"/> 0 = den, 1 = noc.</summary>
        public void Present(Simulation simulation, Camera2D camera, float nightFactor)
        {
            _frame++;
            if (!_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(true);
            }

            RefreshRoads(simulation);
            long revision = unchecked(simulation.BuildingRevision * 1_000_003L + simulation.StyleRevision * 7_919L + _extras.RoadVersion);
            float night = Mathf.Clamp01(nightFactor);

            var tiles = CameraRig.VisibleTiles(camera);
            int minX = FloorDiv(tiles.xMin, ChunkTiles);
            int minY = FloorDiv(tiles.yMin, ChunkTiles);
            int maxX = FloorDiv(tiles.xMax, ChunkTiles);
            int maxY = FloorDiv(tiles.yMax, ChunkTiles);
            int budget = RebakeBudget;
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    long key = ((long)cx << 32) | (uint)cy;
                    _chunks.TryGetValue(key, out var chunk);
                    bool fresh = chunk == null || chunk.Revision == long.MinValue;
                    if (chunk == null || (chunk.Revision != revision && (fresh || budget-- > 0)))
                    {
                        if (!DensityBaker.BakeInto(simulation, cx, cy, _counts, _day, _night, _scratch, _extras))
                        {
                            if (chunk != null)
                            {
                                _chunks.Remove(key);
                                chunk.Hide();
                                _pool.Push(chunk);
                            }

                            continue;
                        }

                        if (chunk == null)
                        {
                            chunk = _pool.Count > 0 ? _pool.Pop() : new Chunk(_root, _materials);
                            _chunks[key] = chunk;
                        }

                        chunk.Upload(cx, cy, _day, _night, _extras.Relief, _upload);
                        chunk.Revision = revision;
                        BakeCount++;
                    }

                    chunk.SeenFrame = _frame;
                    chunk.Show(night);
                }
            }

            HideAndEvict();
        }

        /// <summary>Zblízka se pohled z výšky nekreslí; čtverce zůstanou v paměti.</summary>
        public void Hide()
        {
            if (_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(false);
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

        private void RefreshRoads(Simulation simulation)
        {
            var roads = simulation.RoadTiles;
            if (roads.Count == _roadsSeen || _frame - _roadsRefreshedFrame < RoadRefreshFrames)
            {
                return;
            }

            _roadsSeen = roads.Count;
            _roadsRefreshedFrame = _frame;
            _extras.RefreshRoads(roads);
        }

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

            int excess = _chunks.Count - MaxChunks;
            if (excess <= 0)
            {
                return;
            }

            _evict.Sort(_bySeen);
            for (int i = 0; i < _evict.Count && i < excess; i++)
            {
                var chunk = _chunks[_evict[i]];
                _chunks.Remove(_evict[i]);
                chunk.Revision = long.MinValue;
                _pool.Push(chunk);
            }
        }

        private static int FloorDiv(int value, int divisor) =>
            value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

        /// <summary>Jeden upečený čtverec: čtyři textury 64×64 a čtyři obdélníky.</summary>
        private sealed class Chunk
        {
            private readonly GameObject _gameObject;
            private readonly Texture2D _dayTexture;
            private readonly Texture2D _reliefTexture;
            private readonly Texture2D _nightTexture;
            private readonly Texture2D _glowTexture;
            private readonly TexturedQuad _dayQuad;
            private readonly TexturedQuad _reliefQuad;
            private readonly TexturedQuad _glowQuad;
            private readonly TexturedQuad _nightQuad;

            public Chunk(Transform root, WorldMaterials materials)
            {
                _gameObject = new GameObject("Density");
                _gameObject.transform.SetParent(root, worldPositionStays: false);
                _dayTexture = RuntimeTextures.Create(Cells, Cells, "CivDle density day");
                _reliefTexture = RuntimeTextures.Create(Cells, Cells, "CivDle density relief");
                _nightTexture = RuntimeTextures.Create(Cells, Cells, "CivDle density night");
                _glowTexture = RuntimeTextures.Create(Cells, Cells, "CivDle density glow");
                _glowTexture.filterMode = FilterMode.Bilinear;

                var transform = _gameObject.transform;
                _dayQuad = new TexturedQuad(transform, "Day", materials.Sprite, SortingLayers.Roads, SortingOrder);
                _reliefQuad = new TexturedQuad(transform, "Relief", materials.Sprite, SortingLayers.Roads, SortingOrder + 1);
                _glowQuad = new TexturedQuad(transform, "Glow", materials.Additive, SortingLayers.Roads, SortingOrder + 2);
                _nightQuad = new TexturedQuad(transform, "Night", materials.Additive, SortingLayers.Roads, SortingOrder + 3);
                _dayQuad.SetTexture(_dayTexture);
                _reliefQuad.SetTexture(_reliefTexture);
                _glowQuad.SetTexture(_glowTexture);
                _nightQuad.SetTexture(_nightTexture);

                // Záře přetéká o půl buňky přes okraj, aby se sousední čtverce slily.
                const float bleed = DensityBaker.CellTiles * 0.5f;
                var full = new Vector2(ChunkTiles, ChunkTiles);
                _dayQuad.Place(Vector2.zero, full);
                _reliefQuad.Place(Vector2.zero, full);
                _nightQuad.Place(Vector2.zero, full);
                _glowQuad.Place(new Vector2(-bleed, -bleed), full + new Vector2(2f * bleed, 2f * bleed));
            }

            public long Revision { get; set; } = long.MinValue;

            public int SeenFrame { get; set; }

            public void Upload(int cx, int cy, Rgba[] day, Rgba[] night, Rgba[] relief, Color32[] scratch)
            {
                _gameObject.name = $"Density {cx},{cy}";
                _gameObject.transform.localPosition = new Vector3(cx * ChunkTiles, -(cy + 1) * ChunkTiles, 0f);
                RuntimeTextures.Upload(_dayTexture, day, Cells, Cells, scratch);
                RuntimeTextures.Upload(_reliefTexture, relief, Cells, Cells, scratch);
                RuntimeTextures.Upload(_nightTexture, night, Cells, Cells, scratch, premultiplied: true);
                RuntimeTextures.Upload(_glowTexture, night, Cells, Cells, scratch, premultiplied: true);
            }

            /// <summary>Den (1 − noc) přes alfu, noc aditivně předvynásobenou barvou jako MonoGame.</summary>
            public void Show(float night)
            {
                if (!_gameObject.activeSelf)
                {
                    _gameObject.SetActive(true);
                }

                var day = WorldDraw.Faded(Rgba.White, 1f - night);
                _dayQuad.SetColor(day);
                _reliefQuad.SetColor(day);
                bool lit = night > 0.02f;
                _glowQuad.SetVisible(lit);
                _nightQuad.SetVisible(lit);
                if (lit)
                {
                    _glowQuad.SetColor(Premultiplied(NightGlow * (0.45f * night)));
                    _nightQuad.SetColor(Premultiplied(Rgba.White * (0.7f * night)));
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
                _dayQuad.Destroy();
                _reliefQuad.Destroy();
                _glowQuad.Destroy();
                _nightQuad.Destroy();
                UnityObjects.Release(_dayTexture);
                UnityObjects.Release(_reliefTexture);
                UnityObjects.Release(_nightTexture);
                UnityObjects.Release(_glowTexture);
                UnityObjects.Release(_gameObject);
            }

            private static Color32 Premultiplied(Rgba color) => new Color32(color.R, color.G, color.B, color.A);
        }
    }
}
