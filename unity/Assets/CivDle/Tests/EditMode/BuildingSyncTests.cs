#nullable enable
using System.IO;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Buildings;
using NUnit.Framework;
using UnityEngine;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Budovy ve scéně (docs/unity/04-roadmapa.md, F2): jen viditelné, pool,
    /// klíč podle dlaždice, zjednodušený pohled z dálky, staveniště a atlas
    /// (přímá alfa, sněhové čepice, výřezy staveniště).
    /// </summary>
    public sealed class BuildingSyncTests
    {
        private const long Seed = 20260728;

        private GameContent _content = null!;
        private SpriteCatalog _sprites = null!;
        private RuntimeSpriteAtlas _atlas = null!;
        private CivDle.World.Meshes.WorldMaterials _materials = null!;
        private Transform _root = null!;

        [OneTimeSetUp]
        public void LoadContent()
        {
            _content = new ContentLoader().LoadFrom(DataDirectory);
            _sprites = new SpriteCatalog(_content.Fauna, _content.Buildings.All);
            _atlas = new RuntimeSpriteAtlas(_sprites);
            _materials = new CivDle.World.Meshes.WorldMaterials();
        }

        [OneTimeTearDown]
        public void ReleaseAtlas()
        {
            _materials.Dispose();
            _atlas.Dispose();
        }

        [SetUp]
        public void CreateRoot() => _root = new GameObject("Buildings test").transform;

        [TearDown]
        public void DestroyRoot() => Object.DestroyImmediate(_root.gameObject);

        [Test]
        public void FinishedBuildingsAreBakedIntoRowsAndGetNoViews()
        {
            var sim = NewWorld();
            int house = HouseIndex();
            int[] placed = { sim.DebugBuildNearCity(house), sim.DebugBuildNearCity(house), sim.DebugBuildNearCity(house) };
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                sync.Present(sim, CameraOnCity(sim, zoom: 1.6f), 0.016f);

                foreach (int index in placed)
                {
                    Assert.That(index, Is.GreaterThanOrEqualTo(0), "budova se musí vejít kolem města");
                    var building = sim.Buildings[index];
                    Assert.IsTrue(building.IsComplete);
                    Assert.IsTrue(sync.Rows.IsBaked(building.X, building.Y), $"budova na ({building.X}, {building.Y}) není upečená");
                    Assert.IsNull(sync.PlayerViewAt(building.X, building.Y), "hotová budova nemá vlastní pohled");
                }

                Assert.That(sync.Rows.PaintCount, Is.GreaterThan(0));
                Assert.That(BodyVertices(), Is.GreaterThanOrEqualTo(placed.Length * 4), "těla budov jsou v sítích řádků");
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void ARowIsRepaintedOnlyWhenWhatItShowsChanges()
        {
            var sim = NewWorld();
            int house = HouseIndex();
            int first = sim.DebugBuildNearCity(house);
            for (int i = 0; i < 6; i++)
            {
                sim.DebugBuildNearCity(house);
            }

            var gone = sim.Buildings[first];
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                var camera = CameraOnCity(sim, zoom: 1.6f);
                sync.Present(sim, camera, 0.016f);
                int painted = sync.Rows.PaintCount;
                int allRows = sync.Rows.CheckedRows;

                // Klid: kontroluje se jen část řádků a nic se nepřepéká.
                sync.Present(sim, camera, 0.016f);
                Assert.That(sync.Rows.CheckedRows, Is.LessThan(allRows), "beze změny se kontroluje po částech");

                // Posun kamery o kus: nic se nepřepéká.
                camera.CenterOn(camera.Position + new System.Numerics.Vector2(24f, 16f), 1.6f);
                sync.Present(sim, camera, 0.016f);
                Assert.AreEqual(painted, sync.Rows.PaintCount, "beze změny se řádky nepřepékají");

                // Zboření: zkontroluje se všechno a řádek se přepeče hned v tomtéž snímku.
                Assert.AreEqual(PlacementResult.Ok, sim.TryDemolish(first));
                sync.Present(sim, camera, 0.016f);
                Assert.AreEqual(allRows, sync.Rows.CheckedRows, "změna zástavby kontroluje všechny řádky");
                Assert.That(sync.Rows.PaintCount, Is.GreaterThan(painted));
                Assert.IsFalse(sync.Rows.IsBaked(gone.X, gone.Y), "zbořená budova zmizela");
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void AFinishedSiteMovesFromItsViewIntoItsRowInTheSameFrame()
        {
            var sim = NewWorld();
            var site = PlaceSite(sim);
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                var camera = CameraOnCity(sim, 1.6f, site.X, site.Y);
                sync.Present(sim, camera, 0.016f);
                Assert.IsNotNull(sync.PlayerViewAt(site.X, site.Y), "staveniště je pohled (jeřáb, prach, postup)");
                Assert.IsFalse(sync.Rows.IsBaked(site.X, site.Y));

                sim.DebugCompleteConstruction();
                sync.Present(sim, camera, 0.016f);
                Assert.IsNull(sync.PlayerViewAt(site.X, site.Y), "hotová budova pohled vrátila");
                Assert.IsTrue(sync.Rows.IsBaked(site.X, site.Y), "a je upečená — bez snímku, kdy by nebyla nikde");
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void TheRowDrawsABuildingExactlyAsItsViewWould()
        {
            // Pohled a řádek kreslí týž malíř; liší se jen plátno. Dostavěná
            // budova přechází z pohledu do řádku — nesmí přitom poskočit ani
            // změnit barvu.
            var sim = NewWorld();
            int index = sim.DebugBuildNearCity(HouseIndex());
            var building = sim.Buildings[index];
            var def = _content.Buildings[building.DefIndex];
            var context = new BuildingDrawContext(_content, _atlas);
            context.BeginFrame(sim, 0f, detailed: true);
            double prosperity = sim.ProsperityAt(building.X, building.Y);

            var view = new BuildingView(_root);
            view.Present(building, building.DefIndex, def, context, new BuildingState(true, 1.0, prosperity, index, reflects: false));
            var body = view.BodyRenderer!;

            var rows = new BuildingRows(_content, context, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                int south = building.Y + def.FootprintHeight - 1;
                rows.BeginFrame(building.X - 2, building.X + 2, south - 2, south + 2, layoutKey: 1);
                rows.Add(building.X, building.Y, building.DefIndex, def,
                    BuildingPainter.Appearance(building, def, context, prosperity, index), reflects: false);
                rows.EndFrame();

                MeshFilter? row = null;
                foreach (var filter in _root.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.name == "Row" && filter.sharedMesh.vertexCount > 0)
                    {
                        row = filter;
                    }
                }

                Assert.IsNotNull(row, "budova je upečená v řádku");
                var mesh = row!.sharedMesh;
                var vertices = mesh.vertices;
                var min = row.transform.TransformPoint(Vector3.Min(Vector3.Min(vertices[0], vertices[1]), Vector3.Min(vertices[2], vertices[3])));
                var max = row.transform.TransformPoint(Vector3.Max(Vector3.Max(vertices[0], vertices[1]), Vector3.Max(vertices[2], vertices[3])));
                Assert.AreEqual(body.bounds.min.x, min.x, 1e-4f, "levý okraj těla");
                Assert.AreEqual(body.bounds.max.x, max.x, 1e-4f, "pravý okraj těla");
                Assert.AreEqual(body.bounds.min.y, min.y, 1e-4f, "spodní okraj těla");
                Assert.AreEqual(body.bounds.max.y, max.y, 1e-4f, "horní okraj těla");

                var baked = mesh.colors[0];
                var expected = WorldDraw.Linear(body.color);
                Assert.AreEqual(expected.r, baked.r, 1e-3f);
                Assert.AreEqual(expected.g, baked.g, 1e-3f);
                Assert.AreEqual(expected.b, baked.b, 1e-3f);
                Assert.AreEqual(expected.a, baked.a, 1e-3f);

                var uv = mesh.uv;
                Assert.AreEqual(body.flipX, uv[0].x > uv[1].x, "zrcadlení jako u pohledu");
            }
            finally
            {
                rows.Dispose();
                view.Destroy();
            }
        }

        [Test]
        public void RowsSortByTheirSouthEdgeLikeViews()
        {
            // Unity řadí síť podle středu hranic (Custom Axis): střed musí ležet
            // na jižní hraně řádku, kde stojí i kořen pohledu budovy.
            var sim = NewWorld();
            int house = HouseIndex();
            for (int i = 0; i < 12; i++)
            {
                sim.DebugBuildNearCity(house);
            }

            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                sync.Present(sim, CameraOnCity(sim, zoom: 1.6f), 0.016f);
                int rows = 0;
                foreach (var renderer in _root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (renderer.name != "Row")
                    {
                        continue;
                    }

                    rows++;
                    Assert.AreEqual(BuildingView.ObjectsLayer, renderer.sortingLayerName);
                    Assert.AreEqual(renderer.transform.position.y, renderer.bounds.center.y, 1e-3f, "řadí se podle jižní hrany");
                    Assert.AreEqual(0f, renderer.transform.position.y % 1f, 1e-4f, "jižní hrana leží na hraně dlaždice");
                }

                Assert.That(rows, Is.GreaterThan(0));
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void ViewsGoBackToThePoolAndAreReused()
        {
            var sim = NewWorld();
            var first = PlaceSite(sim);
            PlaceSite(sim, first.X - 4, first.Y - 7);
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                var camera = CameraOnCity(sim, 1.6f, first.X, first.Y);
                sync.Present(sim, camera, 0.016f);
                int active = sync.ActiveCount;
                int objects = _root.childCount;
                Assert.That(active, Is.GreaterThanOrEqualTo(2));

                // Kamera daleko od města: všechno do poolu, nic se neničí.
                camera.CenterOn(new System.Numerics.Vector2(200_000f, 200_000f), 1.6f);
                sync.Present(sim, camera, 0.016f);
                Assert.AreEqual(0, sync.ActiveCount);
                Assert.AreEqual(active, sync.PooledCount);

                // Zpátky: pohledy se vezmou z poolu, nové GameObjecty nevzniknou.
                camera = CameraOnCity(sim, 1.6f, first.X, first.Y);
                sync.Present(sim, camera, 0.016f);
                Assert.AreEqual(active, sync.ActiveCount);
                Assert.AreEqual(0, sync.PooledCount);
                Assert.AreEqual(objects, _root.childCount);
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void AViewStaysWithItsTileWhenAnotherBuildingIsDemolished()
        {
            // Bourání přeskládá pole budov — pohled podle indexu by přeskočil
            // na jinou budovu a celá ulice by o snímek blikla.
            var sim = NewWorld();
            var doomed = PlaceSite(sim);
            var survivor = PlaceSite(sim, doomed.X - 4, doomed.Y - 7);
            int first = IndexAt(sim, doomed.X, doomed.Y);
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                var camera = CameraOnCity(sim, 1.6f, survivor.X, survivor.Y);
                sync.Present(sim, camera, 0.016f);
                var before = sync.PlayerViewAt(survivor.X, survivor.Y)!.GameObject;

                Assert.AreEqual(PlacementResult.Ok, sim.TryDemolish(first));
                sync.Present(sim, camera, 0.016f);

                Assert.AreSame(before, sync.PlayerViewAt(survivor.X, survivor.Y)!.GameObject);
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void FromAfarBuildingsAreColouredRectanglesAndBelowHalfZoomNothing()
        {
            var sim = NewWorld();
            int house = HouseIndex();
            sim.DebugBuildNearCity(house);
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                // Mezi prahem pohledu z výšky a prahem spritů: obdélníky v síti, žádné pohledy.
                float distant = (WorldLod.AggregateZoom + DetailLevel.BuildingSprites) * 0.5f;
                sync.Present(sim, CameraOnCity(sim, distant), 0.016f);
                Assert.AreEqual(0, sync.ActiveCount, "z dálky žádné pohledy budov");
                Assert.That(sync.Blocks.VisibleQuads, Is.GreaterThanOrEqualTo(1), "obdélník budovy v síti");

                // Pod prahem přebírá pohled z výšky.
                sync.Present(sim, CameraOnCity(sim, WorldLod.AggregateZoom * 0.9f), 0.016f);
                Assert.AreEqual(0, sync.ActiveCount);
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void AConstructionSiteShowsItsFoundationAndProgressBar()
        {
            var sim = NewWorld();
            var site = PlaceSite(sim);
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                sync.Present(sim, CameraOnCity(sim, 1.6f, site.X, site.Y), 0.016f);
                var view = sync.PlayerViewAt(site.X, site.Y)!.GameObject.transform;
                Assert.IsTrue(Renderer(view, "Foundation").enabled, "základy");
                Assert.IsTrue(Renderer(view, "Progress0").enabled, "pozadí ukazatele");
                Assert.IsTrue(Renderer(view, "Progress1").enabled, "postup");
                Assert.IsTrue(Renderer(view, "Scaffold0").enabled, "lešení");
            }
            finally
            {
                sync.Dispose();
            }
        }

        [Test]
        public void TheAtlasStoresStraightAlpha()
        {
            // Kresba ukládá předvynásobeně: poloprůhledná červená (128, 0, 0, 128).
            Assert.AreEqual(new Color32(255, 0, 0, 128), RuntimeTextures.ToStraight(new Rgba(128, 0, 0, 128)));
            Assert.AreEqual(new Color32(10, 20, 30, 255), RuntimeTextures.ToStraight(new Rgba(10, 20, 30)));
            Assert.AreEqual(0, RuntimeTextures.ToStraight(Rgba.Transparent).a);
        }

        [Test]
        public void HousesGetASnowCapAndFieldsDoNot()
        {
            string house = "building." + _content.Buildings[HouseIndex()].Id;
            var cap = _atlas.SnowCap(house);
            Assert.IsNotNull(cap);
            var image = _atlas.ImageOf(house)!;
            Assert.AreEqual(Mathf.Max(1, (int)System.MathF.Round(image.Height * RuntimeSpriteAtlas.SnowCapFraction)), (int)cap!.rect.height);

            foreach (string id in _sprites.Ids)
            {
                if (id.StartsWith("building.") && _sprites.IsFlat(id))
                {
                    Assert.IsNull(_atlas.SnowCap(id), $"{id} leží na zemi, sníh na něj nepatří");
                    return;
                }
            }

            Assert.Fail("v obsahu není žádná budova, která leží na zemi");
        }

        [Test]
        public void TheConstructionCropIsTheBottomOfTheSpriteAndIsRemembered()
        {
            string house = "building." + _content.Buildings[HouseIndex()].Id;
            var full = _atlas.Get(house)!;
            var crop = _atlas.CropBottom(house, 5)!;

            Assert.AreEqual(5f, crop.rect.height);
            Assert.AreEqual(full.rect.y, crop.rect.y, "výřez začíná u spodní hrany spritu");
            Assert.AreSame(crop, _atlas.CropBottom(house, 5));
            Assert.AreSame(full, _atlas.CropBottom(house, (int)full.rect.height));
        }

        /// <summary>Staveniště 2×2 kousek od středu města (nebo od dané dlaždice).</summary>
        private BuildingInstance PlaceSite(Simulation sim, int? nearX = null, int? nearY = null)
        {
            int big = BigBuildingIndex();
            int x = nearX ?? sim.CityCenterX;
            int y = nearY ?? sim.CityCenterY;
            for (int r = 4; r < 120; r += 3)
            {
                if (sim.DebugPlaceBuilding(big, x + r, y + r) == PlacementResult.Ok)
                {
                    var site = sim.Buildings[sim.Buildings.Length - 1];
                    Assert.IsFalse(site.IsComplete, $"{_content.Buildings[big].Id} se musí stavět");
                    return site;
                }
            }

            Assert.Fail("staveniště se musí vejít");
            return default;
        }

        private static int IndexAt(Simulation sim, int x, int y)
        {
            var buildings = sim.Buildings;
            for (int i = 0; i < buildings.Length; i++)
            {
                if (buildings[i].X == x && buildings[i].Y == y)
                {
                    return i;
                }
            }

            Assert.Fail($"na ({x}, {y}) nic nestojí");
            return -1;
        }

        /// <summary>Vrcholů ve všech sítích těl řádků.</summary>
        private int BodyVertices()
        {
            int vertices = 0;
            foreach (var filter in _root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.name == "Row" && filter.sharedMesh != null)
                {
                    vertices += filter.sharedMesh.vertexCount;
                }
            }

            return vertices;
        }

        private int HouseIndex()
        {
            for (int i = 0; i < _content.Buildings.Count; i++)
            {
                var def = _content.Buildings[i];
                if (def.FootprintWidth == 1 && def.FootprintHeight == 1 && !def.HasStages
                    && _atlas.SnowCap("building." + def.Id) != null)
                {
                    return i;
                }
            }

            Assert.Fail("v obsahu není dům 1×1 se spritem");
            return -1;
        }

        private int BigBuildingIndex()
        {
            for (int i = 0; i < _content.Buildings.Count; i++)
            {
                var def = _content.Buildings[i];
                if (def.FootprintWidth == 2 && def.FootprintHeight == 2 && def.TakesTimeToBuild && !def.HasStages)
                {
                    return i;
                }
            }

            Assert.Fail("v obsahu není stavba 2×2, která se staví");
            return -1;
        }

        private static SpriteRenderer Renderer(Transform view, string part)
        {
            foreach (var renderer in view.GetComponentsInChildren<SpriteRenderer>(includeInactive: true))
            {
                if (renderer.name == part)
                {
                    return renderer;
                }
            }

            Assert.Fail($"pohled nemá díl {part}");
            return null!;
        }

        private Simulation NewWorld()
        {
            var preset = _content.WorldGen.Presets[_content.WorldGen.DefaultPresetIndex];
            var sim = new Simulation(_content, new ProceduralTerrain(_content.Biomes, preset, Seed), Seed);
            sim.SkipTutorial();
            return sim;
        }

        private static Camera2D CameraOnCity(Simulation sim, float zoom, int? tileX = null, int? tileY = null)
        {
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(
                new System.Numerics.Vector2(
                    ((tileX ?? sim.CityCenterX) + 0.5f) * BuildingGeometry.TileSize,
                    ((tileY ?? sim.CityCenterY) + 0.5f) * BuildingGeometry.TileSize),
                zoom);
            return camera;
        }

        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
    }
}
