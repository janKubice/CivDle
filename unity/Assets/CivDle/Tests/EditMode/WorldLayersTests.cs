#nullable enable
using System.IO;
using CivDle.Art;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Lighting;
using CivDle.World.Effects;
using CivDle.World.Ground;
using CivDle.World.Life;
using CivDle.World.Meshes;
using CivDle.World.Overlays;
using CivDle.World.Roads;
using CivDle.World.Sky;
using NUnit.Framework;
using UnityEngine;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Sítě světa (docs/unity/04-roadmapa.md, F2): příjemce malířů, vrstvy po
    /// čtvercích a okamžité vrstvy, silnice, prolnutí překryvů; z F4 aditivní
    /// vrstvy a noční světla.
    /// </summary>
    public sealed class WorldLayersTests
    {
        private GameContent _content = null!;
        private RuntimeSpriteAtlas _atlas = null!;
        private WorldMaterials _materials = null!;
        private Transform _root = null!;

        [OneTimeSetUp]
        public void LoadContent()
        {
            _content = new ContentLoader().LoadFrom(DataDirectory);
            _atlas = new RuntimeSpriteAtlas(new SpriteCatalog(_content.Fauna, _content.Buildings.All));
            _materials = new WorldMaterials();
        }

        [OneTimeTearDown]
        public void Release()
        {
            _materials.Dispose();
            _atlas.Dispose();
        }

        [SetUp]
        public void CreateRoot() => _root = new GameObject("Layers test").transform;

        [TearDown]
        public void DestroyRoot() => Object.DestroyImmediate(_root.gameObject);

        [Test]
        public void AFilledQuadRendersInItsColour()
        {
            // Sítě kreslí výchozí sprite materiál přes MeshRenderer — barva musí
            // jít z vrcholů, jinak by silnice a překryvy byly bílé nebo neviditelné.
            var batch = new QuadBatch(_atlas);
            var layer = new ImmediateLayer("Quad", _root, "Default", 0, batch, _materials);
            var sink = layer.Begin(Vector2Int.zero);
            sink.Fill(new RectI(-16, -16, 32, 32), new Rgba(220, 40, 30));
            layer.End();

            var pixel = RenderCenter(new Vector3(0f, 0f, -10f));

            Assert.That(pixel.r, Is.GreaterThan(180), $"barva {pixel}");
            Assert.That(pixel.g, Is.LessThan(90), $"barva {pixel}");
            Assert.That(pixel.b, Is.LessThan(90), $"barva {pixel}");
            layer.Dispose();
        }

        [Test]
        public void PremultipliedColoursBecomeStraightInTheVertices()
        {
            var batch = new QuadBatch(_atlas);
            batch.Begin(Vector2.zero);
            batch.Fill(new RectI(0, 0, 16, 16), new Rgba(200, 100, 50) * 0.5f);
            var mesh = new Mesh();
            var materials = new System.Collections.Generic.List<Material>();
            batch.WriteTo(mesh, _materials, materials);

            Color32 color = mesh.colors[0].gamma;
            Assert.AreEqual(127, color.a);
            Assert.That(color.r, Is.InRange(197, 203));
            Assert.That(color.g, Is.InRange(97, 103));
            Assert.AreEqual(1, materials.Count);

            // Dlaždice (0, 0) leží v Unity od y = 0 dolů k −1.
            Assert.AreEqual(new Vector3(0f, -1f, 0f), mesh.vertices[0]);
            Assert.AreEqual(new Vector3(1f, 0f, 0f), mesh.vertices[2]);
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void AdditiveLayersAddWhatMonoGameAdds()
        {
            // MonoGame BlendState.Additive přičte rgb × a předvynásobené barvy:
            // (100, 50, 25, 127) → (50, 25, 12). Vrchol to nese s alfou 1.
            var batch = new QuadBatch(_atlas);
            batch.Begin(Vector2.zero, additive: true);
            batch.Fill(new RectI(0, 0, 16, 16), new Rgba(200, 100, 50) * 0.5f);
            var mesh = new Mesh();
            var materials = new System.Collections.Generic.List<Material>();
            batch.WriteTo(mesh, _materials, materials);

            Color32 color = mesh.colors[0].gamma;
            Assert.AreEqual(255, color.a);
            Assert.That(color.r, Is.InRange(48, 52));
            Assert.That(color.g, Is.InRange(23, 27));
            Assert.That(color.b, Is.InRange(11, 14));
            Assert.AreEqual(WorldMaterials.AdditiveShader, materials[0].shader.name);
            Object.DestroyImmediate(mesh);

            // Na černém podkladu vyjde přesně přičtená hodnota.
            var layer = new ImmediateLayer("Glow", _root, "Default", 0, new QuadBatch(_atlas), _materials, additive: true);
            var sink = layer.Begin(Vector2Int.zero);
            sink.Fill(new RectI(-16, -16, 32, 32), Rgba.White * 0.5f);
            layer.End();
            var pixel = RenderCenter(new Vector3(0f, 0f, -10f));
            Assert.That(pixel.r, Is.InRange(56, 72), $"barva {pixel}");
            layer.Dispose();
        }

        [Test]
        public void FlickeringQuadsCarryTheirPhaseInTheSecondUvSet()
        {
            // Okna mihotá shader: fáze jde do druhé sady UV (x = fáze, y = 1),
            // stálé obdélníky mají nulu a síť bez mihotání sadu vůbec nemá.
            var batch = new QuadBatch(_atlas);
            var mesh = new Mesh();
            var materials = new System.Collections.Generic.List<Material>();
            batch.Begin(Vector2.zero, additive: true);
            batch.Fill(new RectI(0, 0, 4, 4), Rgba.White);
            batch.WriteTo(mesh, _materials, materials);
            Assert.AreEqual(0, mesh.uv2.Length, "bez mihotání druhá sada UV není");

            batch.Begin(Vector2.zero, additive: true);
            batch.SetFlicker(1.25f);
            batch.Fill(new RectI(0, 0, 4, 4), Rgba.White);
            batch.SetFlicker(null);
            batch.Fill(new RectI(8, 0, 4, 4), Rgba.White);
            batch.WriteTo(mesh, _materials, materials);
            var uvs = new System.Collections.Generic.List<Vector2>();
            mesh.GetUVs(1, uvs);
            Assert.AreEqual(8, uvs.Count);
            Assert.AreEqual(new Vector2(1.25f, 1f), uvs[0]);
            Assert.AreEqual(new Vector2(1.25f, 1f), uvs[3]);
            Assert.AreEqual(Vector2.zero, uvs[4], "po SetFlicker(null) je světlo stálé");

            // Další síť začíná stálá — fáze z minula se nepřenese (síť si sadu
            // UV po Mesh.Clear() drží, takže v ní musí být nuly).
            batch.Begin(Vector2.zero, additive: true);
            batch.Fill(new RectI(0, 0, 4, 4), Rgba.White);
            batch.WriteTo(mesh, _materials, materials);
            mesh.GetUVs(1, uvs);
            Assert.That(uvs.TrueForAll(uv => uv == Vector2.zero), "stálá síť nemihotá");
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void ClippingTrimsQuadsAndTheirUvsToTheBand()
        {
            // Řádky budov kreslí do sloupce jen jeho pás: budova přes hranici se
            // ořízne i s texturou, ne smrští.
            Sprite? sprite = null;
            for (int i = 0; i < _content.Buildings.Count && sprite == null; i++)
            {
                sprite = _atlas.Get("building." + _content.Buildings[i].Id);
            }

            Assert.IsNotNull(sprite, "v atlasu je sprite budovy");
            var batch = new QuadBatch(_atlas);
            var mesh = new Mesh();
            var materials = new System.Collections.Generic.List<Material>();
            batch.Begin(Vector2.zero);
            batch.ClipX(8f, 24f);
            batch.SpriteStraight(sprite!, new RectI(0, 0, 32, 16), new Color32(255, 255, 255, 255));
            batch.Fill(new RectI(30, 0, 4, 4), Rgba.White); // celý mimo pás
            batch.ClearClip();
            batch.WriteTo(mesh, _materials, materials);

            Assert.AreEqual(4, mesh.vertexCount, "obdélník mimo pás zmizel");
            var vertices = mesh.vertices;
            var uvs = mesh.uv;
            float u0 = sprite!.rect.xMin / sprite.texture.width;
            float u1 = sprite.rect.xMax / sprite.texture.width;
            for (int i = 0; i < 4; i++)
            {
                Assert.That(vertices[i].x, Is.InRange(0.5f - 1e-4f, 1.5f + 1e-4f), "obdélník je v pásu (8–24 px = 0,5–1,5 dlaždice)");
                bool left = vertices[i].x < 1f;
                Assert.AreEqual(left ? u0 + (u1 - u0) * 0.25f : u0 + (u1 - u0) * 0.75f, uvs[i].x, 1e-5f, "UV zkrácené ve stejném poměru");
            }

            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void NightLightsShineOnlyAtNightAndCloseUp()
        {
            var sim = new Simulation(_content, new UniformTerrain(_content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            sim.DebugFillStorages();
            int house = _content.Buildings.IndexOf("house");
            for (int i = 0; i < 6; i++)
            {
                sim.TryPlaceBuildingFree(house, i * 2, 0);
                sim.TryBuildRoad(i * 2, 2);
                sim.TryBuildRoad(i * 2 + 1, 2);
            }

            var sprites = new SpriteCatalog(_content.Fauna, _content.Buildings.All);
            var lights = new NightLightsSync(_content, sprites, _root, new QuadBatch(_atlas), _materials);
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(96f, 24f), 2f);

            lights.Present(sim, camera, nightFactor: 0f, time: 0f);
            Assert.AreEqual(0, lights.QuadCount, "ve dne nic nesvítí");

            lights.Present(sim, camera, nightFactor: 1f, time: 0f);
            Assert.That(lights.QuadCount, Is.GreaterThanOrEqualTo(6 * 3), "v noci aspoň tři vrstvy záře nad každým domem");

            camera.CenterOn(new System.Numerics.Vector2(96f, 24f), WorldLod.AggregateZoom * 0.5f);
            lights.Present(sim, camera, nightFactor: 1f, time: 0f);
            Assert.AreEqual(0, lights.QuadCount, "z výšky svítí upečená hustota, ne jednotlivé budovy");
            lights.Dispose();
        }

        [Test]
        public void TheSkyHasCloudsAlwaysMistAtDawnAndPaperFromAfar()
        {
            var sim = new Simulation(_content, new UniformTerrain(_content.Biomes.IndexOf("grassland")));
            var sky = new SkySync(_content, sim.Seed, _root, new QuadBatch(_atlas), _materials);
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(160f, 90f), 2f);

            sim.DebugSetTimeOfDay(0.5);
            sky.Present(sim, camera, 0.016f);
            Assert.That(sky.ShadowOpacity, Is.GreaterThan(0f), "i za jasna plují stíny mraků");
            Assert.That(sky.CloudOpacity, Is.GreaterThan(0f), "i za jasna jsou nad městem mraky");
            float dayClouds = sky.CloudOpacity;
            float dayShadows = sky.ShadowOpacity;
            sim.DebugSetTimeOfDay(0.0);
            sky.Present(sim, camera, 0.016f);
            Assert.That(sky.CloudOpacity, Is.LessThan(dayClouds * 0.5f), "v noci mraky ustoupí — bílé chuchvalce přes světla byly šedý závoj");
            Assert.That(sky.ShadowOpacity, Is.LessThan(dayShadows * 0.5f), "v noci nesvítí slunce, které by vrhalo stíny");

            sim.DebugSetTimeOfDay(0.5);
            sky.Present(sim, camera, 0.016f);
            Assert.AreEqual(0, sky.MistBlobs, "v poledne mlha není");
            Assert.AreEqual(0f, sky.ParchmentStrength, "zblízka žádný papír");

            // Rovná zem má výšku 0,5 — pod prahem nížiny, takže za rozbřesku tu leží mlha.
            sim.DebugSetTimeOfDay(0.22);
            sky.Present(sim, camera, 0.016f);
            Assert.That(sky.MistBlobs, Is.GreaterThan(0), "za rozbřesku leží v nížině mlha");
            Assert.That(sky.GlowQuads, Is.EqualTo(GodRayPainter.RayCount), "za rozbřesku svítí paprsky");

            camera.CenterOn(new System.Numerics.Vector2(160f, 90f), Parchment.FullZoom);
            sky.Present(sim, camera, 0.016f);
            Assert.AreEqual(1f, sky.ParchmentStrength, "z výšky leží mapa na papíře");
            Assert.AreEqual(0, sky.MistBlobs, "z výšky mlha zmizí");
            sky.Dispose();
        }

        [Test]
        public void WaterSparklesOnlyOnWater()
        {
            int ocean = 0;
            while (!_content.Biomes[ocean].IsWater)
            {
                ocean++;
            }

            var sea = new Simulation(_content, new UniformTerrain(ocean));
            var land = new Simulation(_content, new UniformTerrain(_content.Biomes.IndexOf("grassland")));
            var water = new WaterShimmerSync(_root, new QuadBatch(_atlas), _materials);
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(160f, 90f), 2f);

            water.Present(sea, camera, 3f);
            Assert.That(water.Sparkles, Is.GreaterThan(0), "na moři se třpytí");
            water.Present(land, camera, 0.1f);
            Assert.AreEqual(0, water.Sparkles, "na souši ne");
            water.Dispose();
        }

        [Test]
        public void AHarvestClickShowsChipsAndAFloatingNumber()
        {
            var sim = new Simulation(_content, new UniformTerrain(_content.Biomes.IndexOf("grassland")));
            var loc = new Localization(_content.Languages, _content.Languages[0].Id);
            var labels = new UnityEngine.UIElements.VisualElement();
            var juice = new JuiceSync(_content, loc, _root, new QuadBatch(_atlas), _materials, labels);
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(160f, 90f), 2f);

            juice.Effects.OnHarvest(sim, 10, 5, 0, 3, HarvestOutcome.Normal, felled: true);
            juice.Effects.OnVisualEvent(new VisualEvent(VisualEventKind.MilestoneReached, 10, 5, -1));
            juice.Present(sim, camera, 0.016f, 1f);
            Assert.AreEqual(1, juice.VisiblePopups, "nad místem kliku visí „+3\"");
            Assert.AreEqual(1, labels.childCount);
            Assert.That(juice.Effects.Bursts.Count, Is.GreaterThan(0), "třísky letí");
            Assert.That(juice.Effects.Fireworks.IsPlaying, Is.True, "milník odpálil salvu");

            juice.Present(sim, camera, 2f, 1f);
            Assert.AreEqual(0, juice.VisiblePopups, "popisek dožil");
            Assert.AreEqual(0, juice.Effects.Bursts.Count, "třísky dopadly");
            juice.Dispose();
            Assert.AreEqual(0, labels.childCount);
        }

        [Test]
        public void WorkingBuildingsSmokeEvenFromMidDistance()
        {
            var sim = new Simulation(_content, new UniformTerrain(_content.Biomes.IndexOf("grassland")));
            int works = 0;
            while (_content.Buildings[works].Category != "power"
                || AmbientLifePainter.StackKind(_content.Buildings[works], 0, 0) != AmbientLifePainter.Stack.Works)
            {
                works++;
            }

            Assert.AreEqual(PlacementResult.Ok, sim.DebugPlaceBuilding(works, 8, 4));
            sim.DebugCompleteConstruction();
            var life = new LifeSync(_content, new SpriteCatalog(_content.Fauna, _content.Buildings.All), _root, new QuadBatch(_atlas), _materials, sim.Seed);
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(140f, 80f), 0.6f);

            life.Present(sim, camera, 1.3f);
            Assert.That(life.AmbientQuads, Is.GreaterThan(0), "i z mírné dálky stoupá kouř");

            camera.CenterOn(new System.Numerics.Vector2(140f, 80f), 0.3f);
            life.Present(sim, camera, 0.1f);
            Assert.AreEqual(0, life.AmbientQuads, "z výšky ne");
            life.Dispose();
        }

        [Test]
        public void ChunksArePaintedAtOnceRepaintedWithinBudgetAndEvicted()
        {
            var painter = new CountingPainter();
            var layer = new ChunkMeshLayer("Chunks", _root, "Default", 0, chunkTiles: 8, maxChunks: 6, new QuadBatch(_atlas), _materials);
            var view = new RectInt(0, 0, 15, 15); // 2×2 čtverce

            layer.Present(view, revision: 1, painter, budget: 1);
            Assert.AreEqual(4, painter.Calls, "nové čtverce se kreslí hned, bez ohledu na rozpočet");

            layer.Present(view, revision: 1, painter, budget: 1);
            Assert.AreEqual(4, painter.Calls, "bez změny se nic nepřekresluje");

            layer.Present(view, revision: 2, painter, budget: 1);
            Assert.AreEqual(5, painter.Calls, "změna revize překreslí jen tolik, kolik dovolí rozpočet");

            layer.Present(new RectInt(96, 96, 15, 15), revision: 2, painter, budget: 1); // jiné 2×2
            Assert.AreEqual(6, layer.ChunkCount, "nad stropem se neviditelné čtverce vrátí do poolu");
            layer.Dispose();
        }

        [Test]
        public void RoadsGetMeshesCloseUpAndANetworkFromAfar()
        {
            var sim = new Simulation(_content, new UniformTerrain(_content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            for (int x = 0; x < 20; x++)
            {
                Assert.AreEqual(PlacementResult.Ok, sim.TryBuildRoad(x, 5));
            }

            var roads = new RoadSync(_content, _root, "Default", new QuadBatch(_atlas), _materials);
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(160f, 90f), 2f);

            roads.Present(sim, camera);
            Assert.That(roads.Tiles.VisibleQuads, Is.GreaterThanOrEqualTo(20 * 2), "zblízka obrubník a vozovka na každé dlaždici");

            camera.CenterOn(new System.Numerics.Vector2(160f, 90f), WorldLod.AggregateZoom * 0.5f);
            roads.Present(sim, camera);
            Assert.AreEqual(20, roads.Network.VisibleQuads, "z výšky jedna plná dlaždice na silnici");
            roads.Dispose();
        }

        [Test]
        public void OverlaysFadeInAndOut()
        {
            var overlays = new WorldOverlays { Network = 0 };
            overlays.Advance(0.1f);
            Assert.That(overlays.NetworkFade, Is.EqualTo(0.5f).Within(0.001f));
            overlays.Advance(1f);
            Assert.AreEqual(1f, overlays.NetworkFade);

            overlays.Network = -1;
            overlays.Advance(0.1f);
            Assert.That(overlays.NetworkFade, Is.EqualTo(0.5f).Within(0.001f));
            Assert.AreEqual(0, overlays.ShownNetwork, "zhasínající překryv kreslí dál poslední síť");
        }

        /// <summary>Vyrenderuje 32×32 kolem bodu a vrátí prostřední pixel.</summary>
        private Color32 RenderCenter(Vector3 cameraPosition)
        {
            var cameraObject = new GameObject("Test camera");
            cameraObject.transform.SetParent(_root, worldPositionStays: false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = cameraPosition;
            var target = new RenderTexture(32, 32, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 32, 32), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            var pixel = image.GetPixel(16, 16);
            camera.targetTexture = null;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            return pixel;
        }

        private sealed class CountingPainter : IChunkPainter
        {
            public int Calls { get; private set; }

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink)
            {
                Calls++;
                sink.Fill(new RectI(minTileX * 16, minTileY * 16, 16, 16), Rgba.White);
            }
        }

        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
    }
}
