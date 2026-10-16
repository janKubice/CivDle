#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Hotové budovy upečené do sítí po <b>řádcích dlaždic</b> — místo tisíců
    /// pohledů (každý se svými renderery) pár set sítí.
    ///
    /// <para><b>Řazení jako v MonoGame.</b> Budova patří do řádku své jižní
    /// hrany. Síť řádku stojí na té hraně a její hranice jsou kolem ní souměrné,
    /// takže ji Unity (Custom Axis) řadí přesně jako pohled budovy, jehož kořen
    /// stojí na jižní hraně: řádek dál na jihu se kreslí později a vysoká věž
    /// zakryje, co stojí za ní. Uvnitř řádku se budovy nepřekrývají (každá roste
    /// jen nahoru), takže na pořadí nezáleží.</para>
    ///
    /// <para><b>Sloupce.</b> Řádek je rozdělený po <see cref="ColumnTiles"/>
    /// dlaždicích; budova přes hranici sloupce se nakreslí do obou a každý si
    /// ji ořízne na svůj pás (<see cref="QuadBatch.ClipX"/>). Dva sloupce téhož
    /// řádku se tak nikdy nepřekryjí. Stín patří jen sloupci počátku budovy —
    /// ve vrstvě stínů na pořadí nezáleží.</para>
    ///
    /// <para><b>Přepéká se jen změna.</b> Z budov se spočte otisk čtverce
    /// (sloupec × řádek): poloha, typ a <see cref="BuildingAppearance"/>, tedy
    /// přesně to, co je vidět, plus společný klíč (sníh, atlas, stíny). Čtverec,
    /// jehož otisk se změnil, se přepeče hned v tomtéž snímku. Obsah čtverce
    /// nezávisí na výřezu kamery, takže posun kamery nic nepřepéká.</para>
    ///
    /// <para><b>Kontroluje se po čtvrtinách.</b> Spočítat vzhled tisíců budov
    /// každý snímek stálo milisekundy. Změna zástavby (revize budov, cizí města,
    /// velké dílo, společný klíč) zkontroluje všechny řádky hned — dostavba ani
    /// zboření tak neblikne. Jinak se každý snímek kontroluje čtvrtina řádků
    /// (<see cref="Phases"/>): pomalé změny (prosperita, styl čtvrti) se
    /// projeví do čtyř snímků. Řádky, které právě vjely do výřezu, se
    /// kontrolují vždy.</para>
    ///
    /// <para>Odrazy na vodě se vlní, proto se kreslí každý snímek zvlášť
    /// (<see cref="PresentReflections"/>) — je jich málo.</para>
    /// </summary>
    internal sealed class BuildingRows : IDisposable
    {
        /// <summary>Šířka sloupce v dlaždicích.</summary>
        public const int ColumnTiles = 64;

        /// <summary>Strop čtverců v paměti (viditelné se nevracejí nikdy).</summary>
        public const int MaxChunks = 2048;

        /// <summary>Na kolik snímků se rozloží kontrola řádků bez změny zástavby.</summary>
        public const int Phases = 4;

        private const int ColumnPixels = ColumnTiles * BuildingGeometry.TileSize;

        private readonly GameContent _content;
        private readonly BuildingDrawContext _context;
        private readonly Transform _root;
        private readonly QuadBatch _batch;
        private readonly WorldMaterials _materials;
        private readonly ImmediateLayer _reflections;
        private readonly BatchCanvas _canvas;
        private readonly float _boundsHalfHeight;
        private readonly Dictionary<long, Chunk> _chunks = new Dictionary<long, Chunk>();
        private readonly Stack<Chunk> _pool = new Stack<Chunk>();
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Chunk> _visible = new List<Chunk>();
        private readonly List<int> _order = new List<int>();
        private readonly List<int> _rowStart = new List<int>();
        private readonly List<long> _evict = new List<long>();
        private readonly List<Material> _scratchMaterials = new List<Material>();
        private readonly ReusableComparer<int> _byRow;
        private readonly ReusableComparer<long> _bySeen;
        private ulong[] _hashes = new ulong[256];
        private bool[] _checked = new bool[64];
        private int _frame;
        private int _minRow;
        private int _maxRow;
        private int _minColumn;
        private int _maxColumn;
        private int _lastMinRow = int.MaxValue;
        private int _lastMaxRow = int.MinValue;
        private int _lastMinColumn = int.MaxValue;
        private int _lastMaxColumn = int.MinValue;
        private ulong _globalKey;
        private ulong _layoutKey;
        private bool _shown;

        public BuildingRows(GameContent content, BuildingDrawContext context, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _content = content;
            _context = context;
            _root = new GameObject("Building rows").transform;
            _root.SetParent(parent, worldPositionStays: false);
            _batch = batch;
            _materials = materials;
            _canvas = new BatchCanvas(batch);
            _reflections = new ImmediateLayer("Building reflections", parent, BuildingView.ShadowsLayer, 0, batch, materials);
            _byRow = new ReusableComparer<int>(CompareByRow);
            _bySeen = new ReusableComparer<long>((a, b) => _chunks[a].SeenFrame.CompareTo(_chunks[b].SeenFrame));

            // Hranice sítě souměrné kolem jižní hrany řádku (řazení), dost vysoké
            // pro nejvyšší budovu i s komínem a čepicí (ořez kamerou).
            int tallest = 0;
            for (int i = 0; i < content.Buildings.Count; i++)
            {
                var def = content.Buildings[i];
                tallest = Math.Max(tallest, def.FootprintHeight + def.VisualHeight);
            }

            _boundsHalfHeight = tallest + 2f;
        }

        /// <summary>Hotových budov ve viditelných čtvercích (testy, diagnostika).</summary>
        public int BakedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _visible.Count; i++)
                {
                    count += _visible[i].Owned.Count;
                }

                return count;
            }
        }

        /// <summary>Kolik řádků se v posledním snímku kontrolovalo (testy: po čtvrtinách).</summary>
        public int CheckedRows { get; private set; }

        /// <summary>Čtverců (sloupec × řádek) v paměti.</summary>
        public int ChunkCount => _chunks.Count;

        /// <summary>Kolikrát se celkem čtverec pekl (testy: posun kamery ani klid nepřepéká).</summary>
        public int PaintCount { get; private set; }

        /// <summary>Je budova s počátkem na dlaždici upečená ve viditelném čtverci (testy)?</summary>
        public bool IsBaked(int x, int y)
        {
            for (int c = 0; c < _visible.Count; c++)
            {
                var owned = _visible[c].Owned;
                for (int i = 0; i < owned.Count; i++)
                {
                    if (owned[i].X == x && owned[i].Y == y)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Začne snímek. Okno v dlaždicích určuje, které čtverce se kreslí;
        /// budovy se sbírají z celých sloupců (obsah čtverce nesmí záviset na
        /// výřezu).
        /// </summary>
        /// <param name="minRow">Nejsevernější řádek jižních hran, který může být vidět.</param>
        /// <param name="maxRow">Nejjižnější takový řádek.</param>
        /// <param name="layoutKey">Otisk zástavby (revize budov, cizí města, velké dílo) — změna = zkontrolovat vše.</param>
        public void BeginFrame(int minTileX, int maxTileX, int minRow, int maxRow, long layoutKey)
        {
            _frame++;
            _entries.Clear();
            _minRow = minRow;
            _maxRow = maxRow;
            _minColumn = FloorDiv(minTileX * BuildingGeometry.TileSize - BuildingPainter.HorizontalOverhang, ColumnPixels);
            _maxColumn = FloorDiv(maxTileX * BuildingGeometry.TileSize + BuildingGeometry.TileSize + BuildingPainter.HorizontalOverhang, ColumnPixels);

            // Společný klíč: co mění vzhled všech budov naráz.
            ulong key = (ulong)(byte)Mathf.RoundToInt(_context.Snow * 255f);
            key = key * 31 + (ulong)_context.Atlas.Revision;
            key = key * 31 + (_context.ShadowsEnabled ? 1UL : 0UL);
            _globalKey = Mix(key);

            // Které řádky se tenhle snímek kontrolují.
            ulong layout = Mix((ulong)layoutKey ^ _globalKey);
            bool everything = !_shown || layout != _layoutKey
                || _minColumn != _lastMinColumn || _maxColumn != _lastMaxColumn;
            _layoutKey = layout;
            _shown = true;
            int rows = _maxRow - _minRow + 1;
            if (_checked.Length < rows)
            {
                _checked = new bool[Math.Max(rows, _checked.Length * 2)];
            }

            int phase = _frame % Phases;
            CheckedRows = 0;
            for (int i = 0; i < rows; i++)
            {
                int row = _minRow + i;
                bool entered = row < _lastMinRow || row > _lastMaxRow;
                _checked[i] = everything || entered || FloorMod(row, Phases) == phase;
                CheckedRows += _checked[i] ? 1 : 0;
            }

            _lastMinRow = _minRow;
            _lastMaxRow = _maxRow;
            _lastMinColumn = _minColumn;
            _lastMaxColumn = _maxColumn;

            if (!_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// Kontroluje se řádek jižní hrany v tomhle snímku? Jen pro takové
        /// budovy má smysl počítat vzhled a volat <see cref="Add"/>.
        /// </summary>
        public bool Wants(int southRow) =>
            southRow >= _minRow && southRow <= _maxRow && _checked[southRow - _minRow];

        /// <summary>Tiles sloupců, ze kterých se mají budovy sbírat (celé sloupce okna).</summary>
        public int GatherMinTileX => _minColumn * ColumnTiles;

        /// <inheritdoc cref="GatherMinTileX"/>
        public int GatherMaxTileX => (_maxColumn + 1) * ColumnTiles - 1;

        /// <summary>Hotová budova k upečení (volat po <see cref="BeginFrame"/>).</summary>
        public void Add(int x, int y, int defIndex, BuildingDef def, in BuildingAppearance appearance, bool reflects)
        {
            int southRow = y + def.FootprintHeight - 1;
            if (!Wants(southRow))
            {
                return;
            }

            _entries.Add(new Entry(x, y, defIndex, southRow, appearance, reflects));
        }

        /// <summary>
        /// Srovná čtverce s nasbíranými budovami: změněné přepeče, prázdné
        /// a mimo okno schová.
        /// </summary>
        public void EndFrame()
        {
            int columns = _maxColumn - _minColumn + 1;
            int rows = _maxRow - _minRow + 1;
            int cells = Math.Max(1, columns * rows);
            if (_hashes.Length < cells)
            {
                _hashes = new ulong[Math.Max(cells, _hashes.Length * 2)];
            }

            Array.Clear(_hashes, 0, cells);
            for (int i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                var def = _content.Buildings[entry.DefIndex];
                ulong hash = entry.Hash();
                int row = entry.SouthRow - _minRow;
                Columns(entry.X, def.FootprintWidth, out int first, out int last);
                int owner = FloorDiv(entry.X, ColumnTiles);
                for (int column = Math.Max(first, _minColumn); column <= Math.Min(last, _maxColumn); column++)
                {
                    // Stín patří jen sloupci počátku — i to je součást otisku.
                    ulong cell = column == owner ? hash : hash * 0x9E3779B97F4A7C15UL;
                    _hashes[row * columns + (column - _minColumn)] += cell;
                }
            }

            bool sorted = false;
            _visible.Clear();
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    long key = Key(_minColumn + column, _minRow + row);
                    _chunks.TryGetValue(key, out var chunk);
                    if (!_checked[row])
                    {
                        // Řádek se tenhle snímek nekontroluje — platí, co je upečené.
                        if (chunk != null && chunk.Hash != 0)
                        {
                            chunk.Show();
                            chunk.SeenFrame = _frame;
                            _visible.Add(chunk);
                        }

                        continue;
                    }

                    ulong hash = _hashes[row * columns + column];
                    if (hash == 0)
                    {
                        // Prázdný čtverec: síť není potřeba.
                        if (chunk != null)
                        {
                            chunk.Clear();
                            chunk.SeenFrame = _frame;
                        }

                        continue;
                    }

                    hash = Mix(hash ^ _globalKey);
                    if (chunk == null)
                    {
                        chunk = _pool.Count > 0 ? _pool.Pop() : new Chunk(_root, _boundsHalfHeight);
                        chunk.Place(_minColumn + column, _minRow + row);
                        _chunks[key] = chunk;
                    }

                    if (chunk.Hash != hash)
                    {
                        if (!sorted)
                        {
                            SortByRow();
                            sorted = true;
                        }

                        Paint(chunk, hash);
                    }

                    chunk.Show();
                    chunk.SeenFrame = _frame;
                    _visible.Add(chunk);
                }
            }

            HideAndEvict();
        }

        /// <summary>Odrazy upečených budov u vody — vlní se, kreslí se každý snímek.</summary>
        public void PresentReflections(Vector2Int center)
        {
            bool any = false;
            for (int i = 0; i < _visible.Count && !any; i++)
            {
                any = _visible[i].Reflecting.Count > 0;
            }

            if (!any)
            {
                _reflections.Hide();
                return;
            }

            _canvas.Mode = BatchCanvas.Target.Reflections;
            _reflections.Begin(center);
            for (int c = 0; c < _visible.Count; c++)
            {
                var reflecting = _visible[c].Reflecting;
                for (int i = 0; i < reflecting.Count; i++)
                {
                    var entry = reflecting[i];
                    var def = _content.Buildings[entry.DefIndex];
                    BuildingPainter.Reflection(_canvas, entry.X, entry.DefIndex, Footprint(entry, def), _context);
                }
            }

            _reflections.End();
        }

        /// <summary>Řádky se teď nekreslí (z dálky) — čtverce zůstanou v paměti.</summary>
        public void Hide()
        {
            if (_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(false);
            }

            _reflections.Hide();
            _entries.Clear();
            _visible.Clear();
            _shown = false;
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
            _reflections.Dispose();
            UnityObjects.Release(_root.gameObject);
        }

        private static long Key(int column, int row) => ((long)column << 32) | (uint)row;

        private static ulong Mix(ulong h)
        {
            h ^= h >> 33;
            h *= 0xFF51AFD7ED558CCDUL;
            h ^= h >> 33;
            h *= 0xC4CEB9FE1A85EC53UL;
            return h ^ (h >> 33);
        }

        private static int FloorDiv(int value, int divisor) =>
            value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

        private static int FloorMod(int value, int divisor) => ((value % divisor) + divisor) % divisor;

        private static RectI Footprint(in Entry entry, BuildingDef def) => new RectI(
            entry.X * BuildingGeometry.TileSize, entry.Y * BuildingGeometry.TileSize,
            def.FootprintWidth * BuildingGeometry.TileSize, def.FootprintHeight * BuildingGeometry.TileSize);

        /// <summary>Sloupce, do kterých kresba budovy sahá (i s posunem o pixel).</summary>
        private static void Columns(int x, int footprintWidth, out int first, out int last)
        {
            int left = x * BuildingGeometry.TileSize - BuildingPainter.HorizontalOverhang;
            int right = (x + footprintWidth) * BuildingGeometry.TileSize + BuildingPainter.HorizontalOverhang;
            first = FloorDiv(left, ColumnPixels);
            last = FloorDiv(right - 1, ColumnPixels);
        }

        /// <summary>Pořadí budov po řádcích (pak zleva) a začátky řádků — jen když se něco peče.</summary>
        private void SortByRow()
        {
            _order.Clear();
            for (int i = 0; i < _entries.Count; i++)
            {
                _order.Add(i);
            }

            _order.Sort(_byRow);
            _rowStart.Clear();
            int rows = _maxRow - _minRow + 1;
            int next = 0;
            for (int row = 0; row <= rows; row++)
            {
                while (next < _order.Count && _entries[_order[next]].SouthRow - _minRow < row)
                {
                    next++;
                }

                _rowStart.Add(next);
            }
        }

        private int CompareByRow(int a, int b)
        {
            var first = _entries[a];
            var second = _entries[b];
            int byRow = first.SouthRow.CompareTo(second.SouthRow);
            return byRow != 0 ? byRow : first.X.CompareTo(second.X);
        }

        private void Paint(Chunk chunk, ulong hash)
        {
            int row = chunk.Row - _minRow;
            int from = _rowStart[row];
            int to = _rowStart[row + 1];
            var origin = new Vector2(chunk.Column * ColumnTiles, -(chunk.Row + 1));

            // Těla: všechny budovy, které do pásu sloupce sahají, oříznuté na pás.
            _canvas.Mode = BatchCanvas.Target.Bodies;
            _batch.Begin(origin);
            _batch.ClipX(chunk.Column * ColumnPixels, (chunk.Column + 1) * ColumnPixels);
            for (int i = from; i < to; i++)
            {
                var entry = _entries[_order[i]];
                var def = _content.Buildings[entry.DefIndex];
                Columns(entry.X, def.FootprintWidth, out int first, out int last);
                if (chunk.Column >= first && chunk.Column <= last)
                {
                    BuildingPainter.Building(_canvas, entry.DefIndex, def, Footprint(entry, def), _context, entry.Appearance);
                }
            }

            _batch.ClearClip();
            _batch.WriteTo(chunk.Bodies, _materials, _scratchMaterials);
            chunk.Bodies.bounds = new Bounds(
                new Vector3(ColumnTiles * 0.5f, 0f, 0f),
                new Vector3(ColumnTiles + 2f, _boundsHalfHeight * 2f, 0.1f));
            chunk.SetBodyMaterials(_scratchMaterials);

            // Stíny a odrazy: jen budovy s počátkem v tomhle sloupci.
            _canvas.Mode = BatchCanvas.Target.Shadows;
            _batch.Begin(origin);
            chunk.Owned.Clear();
            chunk.Reflecting.Clear();
            for (int i = from; i < to; i++)
            {
                var entry = _entries[_order[i]];
                if (FloorDiv(entry.X, ColumnTiles) != chunk.Column)
                {
                    continue;
                }

                chunk.Owned.Add(entry);
                if (entry.Reflects)
                {
                    chunk.Reflecting.Add(entry);
                }

                if (_context.ShadowsEnabled)
                {
                    var def = _content.Buildings[entry.DefIndex];
                    BuildingPainter.Grounding(_canvas, Footprint(entry, def), def.FootprintWidth * def.FootprintHeight, _context);
                }
            }

            _batch.WriteTo(chunk.Shadows, _materials, _scratchMaterials);
            chunk.SetShadowMaterials(_scratchMaterials);
            chunk.Hash = hash;
            PaintCount++;
        }

        /// <summary>Schová čtverce mimo okno; nad stropem vrátí do poolu ty nejdéle neviděné.</summary>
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
                chunk.Clear();
                _pool.Push(chunk);
            }
        }

        /// <summary>Hotová budova tak, jak se peče.</summary>
        internal readonly struct Entry
        {
            public Entry(int x, int y, int defIndex, int southRow, BuildingAppearance appearance, bool reflects)
            {
                X = x;
                Y = y;
                DefIndex = defIndex;
                SouthRow = southRow;
                Appearance = appearance;
                Reflects = reflects;
            }

            public int X { get; }

            public int Y { get; }

            public int DefIndex { get; }

            public int SouthRow { get; }

            public BuildingAppearance Appearance { get; }

            public bool Reflects { get; }

            /// <summary>Otisk budovy v čtverci (nikdy 0 — prázdný čtverec má otisk 0).</summary>
            public ulong Hash()
            {
                ulong h = (ulong)(uint)X;
                h = h * 0x100000001B3UL ^ (uint)Y;
                h = h * 0x100000001B3UL ^ (uint)DefIndex;
                h = h * 0x100000001B3UL ^ Appearance.Hash();
                return Mix(h) | 1UL;
            }
        }

        /// <summary>Jeden čtverec: síť těl (vrstva budov) a síť stínů.</summary>
        private sealed class Chunk
        {
            private readonly GameObject _gameObject;
            private readonly MeshRenderer _bodyRenderer;
            private readonly MeshRenderer _shadowRenderer;
            private readonly List<Material> _bodyMaterials = new List<Material>();
            private readonly List<Material> _shadowMaterials = new List<Material>();

            public Chunk(Transform root, float boundsHalfHeight)
            {
                _gameObject = new GameObject("Row");
                _gameObject.transform.SetParent(root, worldPositionStays: false);
                Bodies = NewMesh("CivDle building row");
                Shadows = NewMesh("CivDle building row shadows");
                _bodyRenderer = Renderer(_gameObject, Bodies, BuildingView.ObjectsLayer, 0);
                var shadows = new GameObject("Shadows");
                shadows.transform.SetParent(_gameObject.transform, worldPositionStays: false);
                _shadowRenderer = Renderer(shadows, Shadows, BuildingView.ShadowsLayer, 1);
            }

            public Mesh Bodies { get; }

            public Mesh Shadows { get; }

            /// <summary>Budovy s počátkem v tomhle čtverci (testy).</summary>
            public List<Entry> Owned { get; } = new List<Entry>();

            /// <summary>Z nich ty u vody — odraz se vlní, kreslí se každý snímek.</summary>
            public List<Entry> Reflecting { get; } = new List<Entry>();

            public int Column { get; private set; }

            public int Row { get; private set; }

            public ulong Hash { get; set; }

            public int SeenFrame { get; set; }

            /// <summary>Kořen stojí na jižní hraně řádku, v západním rohu sloupce.</summary>
            public void Place(int column, int row)
            {
                Column = column;
                Row = row;
                Hash = 0;
                _gameObject.transform.localPosition = new Vector3(column * ColumnTiles, -(row + 1), 0f);
            }

            public void SetBodyMaterials(List<Material> materials) => SetMaterials(_bodyRenderer, _bodyMaterials, materials);

            public void SetShadowMaterials(List<Material> materials) => SetMaterials(_shadowRenderer, _shadowMaterials, materials);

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

            public void Clear()
            {
                Bodies.Clear();
                Shadows.Clear();
                Owned.Clear();
                Reflecting.Clear();
                Hash = 0;
                Hide();
            }

            public void Destroy()
            {
                UnityObjects.Release(Bodies);
                UnityObjects.Release(Shadows);
                UnityObjects.Release(_gameObject);
            }

            private static Mesh NewMesh(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                return mesh;
            }

            private static MeshRenderer Renderer(GameObject host, Mesh mesh, string sortingLayer, int sortingOrder)
            {
                host.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = host.AddComponent<MeshRenderer>();
                renderer.sortingLayerName = sortingLayer;
                renderer.sortingOrder = sortingOrder;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return renderer;
            }

            /// <summary>Materiály podsítí — přepisují se jen při změně (přiřazení pole alokuje).</summary>
            private static void SetMaterials(MeshRenderer renderer, List<Material> current, List<Material> materials)
            {
                bool same = materials.Count == current.Count;
                for (int i = 0; same && i < materials.Count; i++)
                {
                    same = materials[i] == current[i];
                }

                if (same)
                {
                    return;
                }

                current.Clear();
                current.AddRange(materials);
                renderer.sharedMaterials = materials.ToArray();
            }
        }

        /// <summary>Plátno nad sdíleným <see cref="QuadBatch"/>: propustí jen díly cílové vrstvy.</summary>
        private sealed class BatchCanvas : IBuildingCanvas
        {
            private readonly QuadBatch _batch;

            public BatchCanvas(QuadBatch batch) => _batch = batch;

            public enum Target
            {
                Bodies,
                Shadows,
                Reflections,
            }

            public Target Mode { get; set; }

            public void Draw(BuildingPart part, Sprite sprite, RectI rect, Color32 color, bool flipX = false, bool flipY = false)
            {
                var target = part switch
                {
                    BuildingPart.Reflection => Target.Reflections,
                    BuildingPart.Shadow or BuildingPart.SecondShadow => Target.Shadows,
                    _ => Target.Bodies,
                };

                if (target == Mode)
                {
                    _batch.SpriteStraight(sprite, rect, color, flipX, flipY);
                }
            }
        }
    }
}
