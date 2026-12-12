#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using UnityEngine;

namespace CivDle.World.Terrain
{
    /// <summary>
    /// Nekonečný terén jako chunky 32×32 dlaždic (docs/unity/02-architektura.md §7.2).
    ///
    /// <para>Každý chunk je GameObject se <see cref="SpriteRenderer"/> a vlastní
    /// texturou 32×32 (1 texel = 1 dlaždice, bodové vzorkování — stejně jako
    /// MonoGame verze). Pixely peče <see cref="TerrainChunkBaker"/> z knihovny
    /// kresby; tahle třída řeší jen to, co je Unity: které chunky jsou u kamery,
    /// pool objektů a textur, a kdy přepéct.</para>
    ///
    /// <list type="bullet">
    /// <item><description>Chunk, který ještě nikdy upečený nebyl, se upeče hned —
    /// v obraze nesmí zůstat díra. Prvních <see cref="FullBakesPerFrame"/>
    /// naplno, další jen hrubě (<see cref="TerrainChunkBaker.BakeCoarsePadded"/>)
    /// a naplno se dopečou postupně; dřív se při rychlém oddálení peklo
    /// i pět set chunků v jednom snímku a hra sekala.</description></item>
    /// <item><description>Po změně období nebo terraformaci (revize terénu) se
    /// chunky přepékají postupně, nejbližší ke středu pohledu napřed, nejvýš
    /// <see cref="RebakesPerFrame"/> za snímek — přechod podzim → zima tak
    /// neškubne.</description></item>
    /// <item><description>Nad <see cref="MaxChunks"/> se vrací do poolu chunky,
    /// které nejsou vidět (nekonečná mapa ≠ nekonečně textur).</description></item>
    /// </list>
    /// </summary>
    public sealed class TerrainChunkSync : IDisposable
    {
        /// <summary>Strop chunků v paměti (stejný jako MonoGame <c>MaxCachedChunks</c>).</summary>
        public const int MaxChunks = 400;

        /// <summary>Kolik už upečených chunků se smí přepéct za jeden snímek.</summary>
        public const int RebakesPerFrame = 6;

        /// <summary>Kolik nových chunků se za snímek upeče rovnou naplno (zbytek hrubě).</summary>
        public const int FullBakesPerFrame = 4;

        private int _fullBakesLeft;

        private const int Size = TerrainChunkBaker.ChunkTiles;

        /// <summary>Strana textury: chunk a prstenec sousedů, na které se dívá shader terénu.</summary>
        private const int TextureSize = TerrainChunkBaker.PaddedChunkTiles;

        private readonly TerrainChunkBaker _baker;
        private readonly Transform _root;
        private readonly string _sortingLayer;
        private readonly Rgba[] _pixels = new Rgba[TextureSize * TextureSize];
        private readonly Color32[] _scratch = new Color32[TextureSize * TextureSize];
        private readonly Dictionary<long, Chunk> _chunks = new Dictionary<long, Chunk>();
        private readonly Stack<Chunk> _pool = new Stack<Chunk>();
        private readonly List<Chunk> _dirtyVisible = new List<Chunk>();
        private readonly Meshes.ReusableComparer<Chunk> _byDistance;
        private float _sortCenterX;
        private float _sortCenterY;
        private readonly List<long> _evict = new List<long>();

        private int _frame;
        private int _bakedRevision = int.MinValue;
        private int _bakedSeason = int.MinValue;
        private SeasonGround _season = SeasonGround.None;

        /// <param name="root">Rodič chunků ve scéně.</param>
        /// <param name="sortingLayer">Vrstva řazení terénu (nejspodnější).</param>
        public TerrainChunkSync(BiomeRegistry biomes, long seed, Transform root, string sortingLayer)
        {
            _byDistance = new Meshes.ReusableComparer<Chunk>(CompareByDistance);
            _baker = new TerrainChunkBaker(biomes, seed);
            _root = root;
            _sortingLayer = sortingLayer;
        }

        /// <summary>Počet chunků v paměti (vidět i v poolu ne).</summary>
        public int ChunkCount => _chunks.Count;

        /// <summary>Kolik chunků se celkem upeklo (diagnostika, testy).</summary>
        public int BakeCount { get; private set; }

        /// <summary>Kolik chunků dostalo jen hrubý náhled (diagnostika, testy).</summary>
        public int CoarseBakeCount { get; private set; }

        /// <summary>Srovná chunky s výřezem kamery; volat jednou za snímek.</summary>
        /// <param name="visibleTiles">Viditelné dlaždice (souřadnice hry, Y dolů).</param>
        public void Present(
            ITerrain terrain,
            IReadOnlyDictionary<long, byte>? overrides,
            int revision,
            SeasonGround season,
            RectInt visibleTiles)
        {
            if (revision != _bakedRevision || season.CacheKey != _bakedSeason)
            {
                _bakedRevision = revision;
                _bakedSeason = season.CacheKey;
                _season = season;
                foreach (var chunk in _chunks.Values)
                {
                    chunk.Dirty = true;
                }
            }

            _frame++;
            _fullBakesLeft = FullBakesPerFrame;
            int startX = FloorDiv(visibleTiles.xMin, Size);
            int startY = FloorDiv(visibleTiles.yMin, Size);
            int endX = FloorDiv(visibleTiles.xMax, Size);
            int endY = FloorDiv(visibleTiles.yMax, Size);

            _dirtyVisible.Clear();
            for (int cy = startY; cy <= endY; cy++)
            {
                for (int cx = startX; cx <= endX; cx++)
                {
                    long key = TileKey.Pack(cx, cy);
                    if (!_chunks.TryGetValue(key, out var chunk))
                    {
                        chunk = Rent(cx, cy);
                        _chunks[key] = chunk;
                        if (_fullBakesLeft > 0)
                        {
                            _fullBakesLeft--;
                            Bake(chunk, terrain, overrides);
                        }
                        else
                        {
                            BakeCoarse(chunk, terrain, overrides);
                        }
                    }
                    else if (chunk.Dirty)
                    {
                        _dirtyVisible.Add(chunk);
                    }

                    chunk.LastFrame = _frame;
                }
            }

            RebakeNearest(terrain, overrides, (startX + endX) * 0.5f, (startY + endY) * 0.5f);
            EvictHidden();
        }

        public void Dispose()
        {
            foreach (var chunk in _chunks.Values)
            {
                chunk.Destroy();
            }

            foreach (var chunk in _pool)
            {
                chunk.Destroy();
            }

            _chunks.Clear();
            _pool.Clear();
        }

        private void RebakeNearest(ITerrain terrain, IReadOnlyDictionary<long, byte>? overrides, float centerX, float centerY)
        {
            if (_dirtyVisible.Count == 0)
            {
                return;
            }

            // Střed do pole a porovnávač vytvořený jednou — lambda se zachyceným
            // středem by alokovala při každém přepékání.
            _sortCenterX = centerX;
            _sortCenterY = centerY;
            _dirtyVisible.Sort(_byDistance);
            int budget = Math.Min(RebakesPerFrame, _dirtyVisible.Count);
            for (int i = 0; i < budget; i++)
            {
                Bake(_dirtyVisible[i], terrain, overrides);
            }
        }

        private int CompareByDistance(Chunk a, Chunk b) =>
            Distance(a, _sortCenterX, _sortCenterY).CompareTo(Distance(b, _sortCenterX, _sortCenterY));

        private static float Distance(Chunk chunk, float x, float y) =>
            (chunk.X - x) * (chunk.X - x) + (chunk.Y - y) * (chunk.Y - y);

        private void Bake(Chunk chunk, ITerrain terrain, IReadOnlyDictionary<long, byte>? overrides)
        {
            _baker.BakePadded(terrain, overrides, chunk.X, chunk.Y, _season, _pixels);
            RuntimeTextures.Upload(chunk.Texture, _pixels, TextureSize, TextureSize, _scratch);
            chunk.Dirty = false;
            BakeCount++;
        }

        /// <summary>Hrubý náhled hned, plné pečení později (chunk zůstane „špinavý").</summary>
        private void BakeCoarse(Chunk chunk, ITerrain terrain, IReadOnlyDictionary<long, byte>? overrides)
        {
            _baker.BakeCoarsePadded(terrain, overrides, chunk.X, chunk.Y, _season, _pixels);
            RuntimeTextures.Upload(chunk.Texture, _pixels, TextureSize, TextureSize, _scratch);
            chunk.Dirty = true;
            CoarseBakeCount++;
        }

        private void EvictHidden()
        {
            if (_chunks.Count <= MaxChunks)
            {
                return;
            }

            _evict.Clear();
            foreach (var pair in _chunks)
            {
                if (pair.Value.LastFrame != _frame)
                {
                    _evict.Add(pair.Key);
                }
            }

            foreach (long key in _evict)
            {
                var chunk = _chunks[key];
                _chunks.Remove(key);
                chunk.Hide();
                _pool.Push(chunk);
            }
        }

        private Chunk Rent(int cx, int cy)
        {
            var chunk = _pool.Count > 0 ? _pool.Pop() : Chunk.Create(_root, _sortingLayer);
            chunk.Place(cx, cy);
            return chunk;
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>Jeden chunk ve scéně: objekt, textura, sprite. Recykluje se celý.</summary>
        private sealed class Chunk
        {
            private readonly GameObject _gameObject;
            private readonly Sprite _sprite;

            private Chunk(GameObject gameObject, Texture2D texture, Sprite sprite)
            {
                _gameObject = gameObject;
                Texture = texture;
                _sprite = sprite;
            }

            public Texture2D Texture { get; }

            public int X { get; private set; }

            public int Y { get; private set; }

            public int LastFrame { get; set; }

            public bool Dirty { get; set; }

            public static Chunk Create(Transform root, string sortingLayer)
            {
                var texture = RuntimeTextures.Create(TextureSize, TextureSize, "TerrainChunk");

                // Pivot vlevo nahoře: chunk se staví na levý horní roh své první
                // dlaždice. Sprite ukazuje jen vnitřek textury — prstenec kolem je
                // pro shader (zvlněné hranice sahají k sousedům i přes šev chunku).
                var sprite = Sprite.Create(
                    texture, new Rect(1, 1, Size, Size), new Vector2(0f, 1f), pixelsPerUnit: 1f,
                    extrude: 0, SpriteMeshType.FullRect);
                sprite.name = "TerrainChunk";

                var gameObject = new GameObject("TerrainChunk");
                gameObject.transform.SetParent(root, worldPositionStays: false);
                var renderer = gameObject.AddComponent<SpriteRenderer>();
                renderer.sharedMaterial = Meshes.LitSprites.Terrain; // organické hranice + světlo 2D
                renderer.sprite = sprite;
                renderer.sortingLayerName = sortingLayer;
                return new Chunk(gameObject, texture, sprite);
            }

            public void Place(int cx, int cy)
            {
                X = cx;
                Y = cy;
                Dirty = true;
                _gameObject.name = $"TerrainChunk {cx},{cy}";
                _gameObject.transform.localPosition = TileSpace.TileCorner(cx * Size, cy * Size);
                _gameObject.SetActive(true);
            }

            public void Hide() => _gameObject.SetActive(false);

            public void Destroy()
            {
                UnityObjects.Release(_gameObject);
                UnityObjects.Release(_sprite);
                UnityObjects.Release(Texture);
            }
        }
    }
}
