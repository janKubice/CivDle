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
        public void EveryBuildingAroundTheCameraGetsAViewWithItsSprite()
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
                    var view = sync.PlayerViewAt(building.X, building.Y);
                    Assert.IsNotNull(view, $"budova na ({building.X}, {building.Y}) nemá pohled");
                    Assert.IsTrue(view!.BodyRenderer!.enabled);
                    Assert.AreEqual("building." + _content.Buildings[house].Id, view.BodyRenderer.sprite.name);
                }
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
            int house = HouseIndex();
            for (int i = 0; i < 5; i++)
            {
                sim.DebugBuildNearCity(house);
            }

            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                var camera = CameraOnCity(sim, zoom: 1.6f);
                sync.Present(sim, camera, 0.016f);
                int active = sync.ActiveCount;
                int objects = _root.childCount;
                Assert.That(active, Is.GreaterThanOrEqualTo(5));

                // Kamera daleko od města: všechno do poolu, nic se neničí.
                camera.CenterOn(new System.Numerics.Vector2(200_000f, 200_000f), 1.6f);
                sync.Present(sim, camera, 0.016f);
                Assert.AreEqual(0, sync.ActiveCount);
                Assert.AreEqual(active, sync.PooledCount);

                // Zpátky: pohledy se vezmou z poolu, nové GameObjecty nevzniknou.
                camera = CameraOnCity(sim, zoom: 1.6f);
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
            int house = HouseIndex();
            int first = sim.DebugBuildNearCity(house);
            int second = sim.DebugBuildNearCity(house);
            var survivor = sim.Buildings[second];
            var sync = new BuildingSync(_content, _atlas, _root, new CivDle.World.Meshes.QuadBatch(_atlas), _materials);
            try
            {
                var camera = CameraOnCity(sim, zoom: 1.6f);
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
            int big = BigBuildingIndex();
            var def = _content.Buildings[big];
            int index = -1;
            for (int r = 4; r < 80 && index < 0; r += 3)
            {
                if (sim.DebugPlaceBuilding(big, sim.CityCenterX + r, sim.CityCenterY + r) == PlacementResult.Ok)
                {
                    index = sim.Buildings.Length - 1;
                }
            }

            Assert.That(index, Is.GreaterThanOrEqualTo(0), "staveniště se musí vejít");
            var site = sim.Buildings[index];
            Assert.IsFalse(site.IsComplete, $"{def.Id} se musí stavět");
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
