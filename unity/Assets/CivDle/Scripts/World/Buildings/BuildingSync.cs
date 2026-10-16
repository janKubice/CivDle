#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Budovy u kamery (docs/unity/02-architektura.md §7.2, převod MonoGame
    /// <c>BuildingRenderer.Draw</c>).
    ///
    /// <list type="bullet">
    /// <item><description><b>Hotové budovy</b> jsou upečené po řádcích dlaždic
    /// (<see cref="BuildingRows"/>) — pár set sítí místo tisíců pohledů; při
    /// přiblížení 1,2 to bylo ~11 000 rendererů a 10 ms renderu.</description></item>
    /// <item><description><b>Pohyblivé</b> — staveniště (jeřáb, prach, postup),
    /// balon nad kotvištěm, velké dílo — zůstávají pohledy ve scéně
    /// (<see cref="BuildingView"/>), řazené podle jižní hrany stejně jako
    /// řádky. Obojí kreslí týž <see cref="BuildingPainter"/>.</description></item>
    /// <item><description><b>Jen viditelné:</b> ptá se prostorového indexu
    /// simulace (<see cref="Simulation.BuildingsIn"/>), ne celého města —
    /// při deseti tisících budovách nakreslí dvě stě a na zbytek nesáhne.
    /// Výřez se dole prodlouží o nejvyšší přerůstání, aby věž, jejíž pata je
    /// pod okrajem obrazovky, nezmizela i se střechou (MonoGame tohle
    /// neuměl).</description></item>
    /// <item><description><b>Klíč = dlaždice počátku</b>, ne index: pole budov
    /// se při bourání přeskládá a pohled by pak přeskočil na jinou budovu.
    /// Hráčovy budovy a cizí města mají každé svůj slovník.</description></item>
    /// <item><description><b>Pool:</b> co odjede z obrazu, vrátí se do poolu
    /// (nejvýš <see cref="MaxPooled"/>), nové budovy si z něj berou.</description></item>
    /// <item><description><b>Z dálky</b> (pod <c>DetailLevel.BuildingSprites</c>)
    /// jsou budovy jen barevné obdélníky — kreslí je síť po čtvercích
    /// (<see cref="BuildingBlockPainter"/>) místo tisíců objektů; pohledy se
    /// vrátí do poolu.</description></item>
    /// <item><description>Pod <see cref="WorldLod.AggregateZoom"/> se nekreslí
    /// nic — město přebírá pohled z výšky.</description></item>
    /// </list>
    ///
    /// <para>Za snímek se nealokuje: seznam viditelných, klíče i výřezy se
    /// drží v polích třídy; nové GameObjecty vznikají jen při růstu poolu.</para>
    /// </summary>
    public sealed class BuildingSync : IDisposable
    {
        /// <summary>Kolik nepoužitých pohledů se drží pro příští použití.</summary>
        public const int MaxPooled = 2048;

        /// <summary>Okraj výřezu v pixelech: komín, balon a jeřáb přesahují půdorys.</summary>
        private const int MarginPixels = 24;

        private readonly GameContent _content;
        private readonly Transform _root;
        private readonly BuildingDrawContext _context;
        private readonly Dictionary<long, BuildingView> _player = new Dictionary<long, BuildingView>();
        private readonly Dictionary<long, BuildingView> _foreign = new Dictionary<long, BuildingView>();
        private readonly Stack<BuildingView> _pool = new Stack<BuildingView>();
        private readonly List<int> _visible = new List<int>();
        private readonly List<long> _evict = new List<long>();
        private readonly ChunkMeshLayer _blocks;
        private readonly BlockChunks _blockChunks;
        private readonly BuildingRows _rows;
        private readonly Dictionary<long, CachedReflection> _reflections = new Dictionary<long, CachedReflection>();
        private readonly int _reach;
        private readonly int _deepestFootprint;
        private long _reflectionRevision = long.MinValue;

        private int _frame;
        private float _time;

        /// <param name="content">Obsah světa, jehož simulace se bude kreslit.</param>
        /// <param name="atlas">Atlas spritů (sdílený pro celou hru).</param>
        /// <param name="root">Rodič pohledů ve scéně.</param>
        /// <param name="batch">Sdílený sběrač sítí (obdélníky z dálky).</param>
        /// <param name="materials">Materiály sítí.</param>
        public BuildingSync(GameContent content, RuntimeSpriteAtlas atlas, Transform root, QuadBatch batch, WorldMaterials materials)
        {
            _content = content;
            _root = root;
            _context = new BuildingDrawContext(content, atlas);
            _blockChunks = new BlockChunks(new BuildingBlockPainter(content));
            _blocks = new ChunkMeshLayer("Building blocks", root, SortingLayers.Objects, 0, chunkTiles: 32, maxChunks: 256, batch, materials);
            _rows = new BuildingRows(content, _context, root, batch, materials);
            for (int i = 0; i < content.Buildings.Count; i++)
            {
                var def = content.Buildings[i];
                _reach = Math.Max(_reach, def.FootprintHeight + def.VisualHeight);
                _deepestFootprint = Math.Max(_deepestFootprint, def.FootprintHeight);
            }
        }

        /// <summary>Upečené řádky hotových budov (testy, diagnostika).</summary>
        internal BuildingRows Rows => _rows;

        /// <summary>Budovy z dálky jako síť obdélníků (testy, diagnostika).</summary>
        public ChunkMeshLayer Blocks => _blocks;

        /// <summary>Pohledy právě ve scéně (hráčovy i cizí).</summary>
        public int ActiveCount => _player.Count + _foreign.Count;

        /// <summary>Pohledy čekající v poolu.</summary>
        public int PooledCount => _pool.Count;

        /// <summary>Pohled hráčovy budovy s počátkem na dlaždici (testy, výběr).</summary>
        internal BuildingView? PlayerViewAt(int x, int y) => _player.TryGetValue(Key(x, y), out var view) ? view : null;

        /// <summary>
        /// Srovná pohledy s výřezem kamery; volat jednou za snímek
        /// (<c>LateUpdate</c>), po posunu simulace.
        /// </summary>
        /// <param name="deltaTime">Skutečný čas od minula — animace jedou i při pauze hry.</param>
        public void Present(Simulation simulation, Camera2D camera, float deltaTime)
        {
            _time += deltaTime;
            _frame++;

            bool individuals = WorldLod.ShowsIndividuals(camera.Zoom);
            if (!individuals || camera.Zoom < DetailLevel.BuildingSprites)
            {
                ReleaseUnseen(_player);
                ReleaseUnseen(_foreign);
                _rows.Hide();
                if (individuals)
                {
                    // Při oddálení jsou budovy pár pixelů velké: sprite ani stín
                    // nejsou k rozeznání — barevné obdélníky v síti po čtvercích.
                    _blockChunks.Prepare(simulation);
                    long revision = unchecked(simulation.BuildingRevision * 31 + simulation.NpcBuildings.Length);
                    _blocks.Present(CameraRig.VisibleTiles(camera), revision, _blockChunks, budget: 8);
                }
                else
                {
                    _blocks.Hide();
                }

                return;
            }

            _blocks.Hide();
            _context.BeginFrame(simulation, _time, detailed: true);
            if (_reflectionRevision != simulation.TerrainRevision)
            {
                _reflections.Clear(); // voda se změnila (terraformace) — odrazy znovu
                _reflectionRevision = simulation.TerrainRevision;
            }

            var (min, max) = camera.VisibleWorldBounds();
            int minX = (int)Math.Floor((min.X - MarginPixels) / BuildingGeometry.TileSize);
            int minY = (int)Math.Floor((min.Y - MarginPixels) / BuildingGeometry.TileSize);
            int maxX = (int)Math.Ceiling((max.X + MarginPixels) / BuildingGeometry.TileSize);
            int maxY = (int)Math.Ceiling((max.Y + MarginPixels) / BuildingGeometry.TileSize);

            // Řádky jižních hran, které mohou být vidět: budova pod výřezem do něj
            // sahá tělem (půdorys + falešná výška). Hotové budovy se sbírají
            // z celých sloupců řádků — obsah čtverce nesmí záviset na výřezu.
            long layout = unchecked(simulation.BuildingRevision * 31 + simulation.NpcBuildings.Length) * 31 + simulation.GrandWorkStage;
            _rows.BeginFrame(minX, maxX, minY, maxY + _reach, layout);
            simulation.BuildingsIn(_rows.GatherMinTileX, minY - _deepestFootprint, _rows.GatherMaxTileX, maxY + _reach, _visible);
            var buildings = simulation.Buildings;
            for (int slot = 0; slot < _visible.Count; slot++)
            {
                int index = _visible[slot];
                if (index >= buildings.Length)
                {
                    continue; // index z novějšího stavu, než jaký se kreslí
                }

                ref readonly var building = ref buildings[index];
                var def = _content.Buildings[building.DefIndex];
                if (!IsAnimated(building, def))
                {
                    if (!_rows.Wants(building.Y + def.FootprintHeight - 1))
                    {
                        continue; // řádek se tenhle snímek nekontroluje
                    }

                    double prosperity = _context.ShowsProsperity ? simulation.ProsperityAt(building.X, building.Y) : 1.0;
                    var appearance = BuildingPainter.Appearance(building, def, _context, prosperity, index);
                    _rows.Add(building.X, building.Y, building.DefIndex, def, appearance, ReflectsCached(simulation, building, def));
                    continue;
                }

                if (!IsVisible(building, minX, minY, maxX, maxY, out def))
                {
                    continue;
                }

                bool complete = building.IsComplete;
                var view = Acquire(_player, building.X, building.Y);
                var state = new BuildingState(
                    complete,
                    complete ? 1.0 : simulation.ConstructionProgress01(index),
                    _context.ShowsProsperity && complete ? simulation.ProsperityAt(building.X, building.Y) : 1.0,
                    index,
                    Reflects(view, simulation, building, def));
                view.Present(building, building.DefIndex, def, _context, state);
            }

            // Cizí města: tytéž instance budov, týž kód. Jejich prosperita je věc
            // jejich vlastníků — neutrální 1.0, dům udržovaný, bez ozdob.
            var foreign = simulation.NpcBuildings;
            for (int i = 0; i < foreign.Length; i++)
            {
                ref readonly var building = ref foreign[i];
                if (building.X < _rows.GatherMinTileX || building.X > _rows.GatherMaxTileX)
                {
                    continue;
                }

                var def = _content.Buildings[building.DefIndex];
                if (!IsAnimated(building, def))
                {
                    if (!_rows.Wants(building.Y + def.FootprintHeight - 1))
                    {
                        continue;
                    }

                    var appearance = BuildingPainter.Appearance(building, def, _context, prosperity: 1.0, ornamentSeed: i);
                    _rows.Add(building.X, building.Y, building.DefIndex, def, appearance, ReflectsCached(simulation, building, def));
                    continue;
                }

                if (!IsVisible(building, minX, minY, maxX, maxY, out def))
                {
                    continue;
                }

                var view = Acquire(_foreign, building.X, building.Y);
                var state = new BuildingState(complete: true, progress: 1.0, prosperity: 1.0, i, Reflects(view, simulation, building, def));
                view.Present(building, building.DefIndex, def, _context, state);
            }

            _rows.EndFrame();
            _rows.PresentReflections(new Vector2Int((minX + maxX) / 2, (minY + maxY) / 2));
            ReleaseUnseen(_player);
            ReleaseUnseen(_foreign);
        }

        public void Dispose()
        {
            _blocks.Dispose();
            _rows.Dispose();
            foreach (var view in _player.Values)
            {
                view.Destroy();
            }

            foreach (var view in _foreign.Values)
            {
                view.Destroy();
            }

            while (_pool.Count > 0)
            {
                _pool.Pop().Destroy();
            }

            _player.Clear();
            _foreign.Clear();
        }

        /// <summary>Klíč dlaždice (souřadnice mohou být záporné — mapa je nekonečná).</summary>
        private static long Key(int x, int y) => ((long)x << 32) | (uint)y;

        /// <summary>
        /// Leží budova i s přerůstáním nahoru ve výřezu (v dlaždicích)? Index
        /// vrací budovy po chuncích, ořezává se tady.
        /// </summary>
        private bool IsVisible(in BuildingInstance building, int minX, int minY, int maxX, int maxY, out BuildingDef def)
        {
            def = _content.Buildings[building.DefIndex];
            int top = building.Y - def.VisualHeight;
            int bottom = building.Y + def.FootprintHeight;
            return building.X + def.FootprintWidth >= minX && building.X <= maxX && bottom >= minY && top <= maxY;
        }

        /// <summary>
        /// Hýbe se na budově něco, co nejde upéct? Staveniště (jeřáb, prach,
        /// postup), balon nad kotvištěm a velké dílo zůstávají pohledy.
        /// </summary>
        private bool IsAnimated(in BuildingInstance building, BuildingDef def) =>
            !building.IsComplete
            || (building.DefIndex == _context.GrandWorkBuildingIndex && _context.GrandWorkStage > 0)
            || (def.Scouts && def.FootprintWidth == 1);

        /// <summary>
        /// Odraz upečené budovy — spočítá se jednou pro polohu a typ, znovu až
        /// po změně terénu (<see cref="_reflectionRevision"/>).
        /// </summary>
        private bool ReflectsCached(Simulation simulation, in BuildingInstance building, BuildingDef def)
        {
            long key = Key(building.X, building.Y);
            if (_reflections.TryGetValue(key, out var cached) && cached.DefIndex == building.DefIndex)
            {
                return cached.Reflects;
            }

            bool reflects = BuildingGeometry.ReflectsOnWater(simulation, building.X, building.Y, def.FootprintWidth, def.FootprintHeight);
            _reflections[key] = new CachedReflection(building.DefIndex, reflects);
            return reflects;
        }

        /// <summary>Odraz zapamatovaný pro polohu (a typ, který tam stál).</summary>
        private readonly struct CachedReflection
        {
            public CachedReflection(int defIndex, bool reflects)
            {
                DefIndex = defIndex;
                Reflects = reflects;
            }

            public int DefIndex { get; }

            public bool Reflects { get; }
        }

        /// <summary>
        /// Odraz se počítá jen při prvním zobrazení a po změně terénu — poloha
        /// budovy se nemění a vodu mění jen terraformace.
        /// </summary>
        private static bool Reflects(BuildingView view, Simulation simulation, in BuildingInstance building, BuildingDef def)
        {
            long revision = simulation.TerrainRevision;
            if (view.ReflectionRevision != revision)
            {
                view.Reflects = BuildingGeometry.ReflectsOnWater(simulation, building.X, building.Y, def.FootprintWidth, def.FootprintHeight);
                view.ReflectionRevision = revision;
            }

            return view.Reflects;
        }

        private sealed class BlockChunks : IChunkPainter
        {
            private readonly BuildingBlockPainter _painter;
            private Simulation? _simulation;

            public BlockChunks(BuildingBlockPainter painter) => _painter = painter;

            public void Prepare(Simulation simulation) => _simulation = simulation;

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink) =>
                _painter.Paint(_simulation!, minTileX, minTileY, tiles, sink);
        }

        private BuildingView Acquire(Dictionary<long, BuildingView> views, int x, int y)
        {
            long key = Key(x, y);
            if (!views.TryGetValue(key, out var view))
            {
                view = _pool.Count > 0 ? _pool.Pop() : new BuildingView(_root);
                view.Activate();
                views[key] = view;
            }

            view.LastFrame = _frame;
            return view;
        }

        private void ReleaseUnseen(Dictionary<long, BuildingView> views)
        {
            _evict.Clear();
            foreach (var pair in views)
            {
                if (pair.Value.LastFrame != _frame)
                {
                    _evict.Add(pair.Key);
                }
            }

            for (int i = 0; i < _evict.Count; i++)
            {
                var view = views[_evict[i]];
                views.Remove(_evict[i]);
                if (_pool.Count < MaxPooled)
                {
                    view.Deactivate();
                    _pool.Push(view);
                }
                else
                {
                    view.Destroy();
                }
            }
        }
    }
}
