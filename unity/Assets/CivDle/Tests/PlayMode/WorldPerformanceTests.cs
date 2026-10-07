using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Meshes;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Výkon promítnutí světa (docs/unity/04-roadmapa.md, F2 bod 8): město
    /// s ~25 000 budovami, kamera na přiblíženích z MonoGame <c>PerfRun</c>,
    /// čas <see cref="WorldPresenter.Present"/> na snímek a počet alokací.
    ///
    /// <para>Měří se CPU strana synchronizace (to, co dřív stál MonoGame
    /// <c>Draw</c>); GPU a render thread ukáže Profiler. Výsledek se zapíše do
    /// <c>dist/unity/logs/perf-world.txt</c>. Test hlídá jen hrubé meze — jde
    /// o záznam, ne o křehký limit.</para>
    /// </summary>
    public sealed class WorldPerformanceTests
    {
        private static readonly float[] Zooms = { 4.0f, 2.5f, 1.6f, 1.2f, 0.9f, 0.7f, 0.55f, 0.45f, 0.3f };

        private const int WarmupFrames = 8;
        private const int MeasuredFrames = 24;

        [UnityTest]
        public IEnumerator ABigCityPresentsWithinBudget()
        {
            string data = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
            var content = new ContentLoader().LoadFrom(data);
            var sim = BigCity(content, out int buildings);

            // V noci: měří se i okna, zář a lampy (F4) — ve dne je ta vrstva skrytá.
            sim.DebugSetTimeOfDay(0.95);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            var materials = new WorldMaterials();
            var root = new GameObject("Perf world").transform;
            var world = new WorldPresenter(sim, sprites, atlas, materials, root);
            var camera = new Camera2D();
            camera.SetViewport(1920, 1080);
            var allocations = Recorder.Get("GC.Alloc");
            allocations.enabled = true;
            var cameraObject = new GameObject("Perf camera");
            var unityCamera = cameraObject.AddComponent<Camera>();
            unityCamera.clearFlags = CameraClearFlags.SolidColor;
            unityCamera.backgroundColor = Color.black;
            var target = new RenderTexture(1920, 1080, 24);
            unityCamera.targetTexture = target;

            var report = new StringBuilder();
            report.AppendLine($"=== výkon promítnutí světa ({buildings} budov, {sim.RoadTiles.Count} silnic, 1920×1080, noc) ===");
            report.AppendLine($"{"zoom",6} {"sync ms",8} {"max ms",8} {"render ms",10} {"alokací",8} {"B/sync",8} {"objektů",8}");
            double worst = 0;
            var meter = new AllocationMeter();
            var watch = new Stopwatch();
            var renderWatch = new Stopwatch();
            foreach (float zoom in Zooms)
            {
                camera.CenterOn(new System.Numerics.Vector2(sim.CityCenterX * 16f, sim.CityCenterY * 16f), zoom);
                for (int i = 0; i < WarmupFrames; i++)
                {
                    world.Present(sim, camera, 0.016f);
                    yield return null;
                }

                double total = 0;
                double max = 0;
                double render = 0;
                long allocated = 0;
                long presentBytes = 0;
                for (int i = 0; i < MeasuredFrames; i++)
                {
                    long before = meter.Bytes();
                    watch.Restart();
                    world.Present(sim, camera, 0.016f);
                    watch.Stop();
                    presentBytes += System.Math.Max(0L, meter.Bytes() - before);
                    total += watch.Elapsed.TotalMilliseconds;
                    max = System.Math.Max(max, watch.Elapsed.TotalMilliseconds);

                    CameraRig.Apply(camera, unityCamera);
                    renderWatch.Restart();
                    unityCamera.Render();
                    renderWatch.Stop();
                    render += renderWatch.Elapsed.TotalMilliseconds;
                    yield return null;
                    allocated += allocations.sampleBlockCount;
                }

                double average = total / MeasuredFrames;
                worst = System.Math.Max(worst, average);
                report.AppendLine($"{zoom,6:0.00} {average,8:0.00} {max,8:0.00} {render / MeasuredFrames,10:0.00} {allocated / MeasuredFrames,8} {presentBytes / MeasuredFrames,8} {root.GetComponentsInChildren<Renderer>().Length,8}");
            }

            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            Directory.CreateDirectory(folder);
            report.AppendLine($"(alokací = vzorky GC.Alloc celého snímku i s testem; B/sync = bajty jen z Present, měřeno {meter.Source})");
            File.WriteAllText(Path.Combine(folder, "perf-world.txt"), report.ToString());
            UnityEngine.Debug.Log(report.ToString());

            unityCamera.targetTexture = null;
            Object.Destroy(target);
            Object.Destroy(cameraObject);
            world.Dispose();
            Object.Destroy(root.gameObject);
            materials.Dispose();
            atlas.Dispose();

            Assert.That(buildings, Is.GreaterThan(20_000), "město musí být opravdu velké");
            Assert.That(worst, Is.LessThan(100.0), "synchronizace světa nesmí trvat desítky snímků");
        }

        /// <summary>
        /// Kolik bajtů se naalokovalo: počítadlo vlákna, když ho běhové prostředí
        /// vede (ověří se alokací 4 KB), jinak obsazená halda Mono (mezi dvěma
        /// čteními uvnitř jednoho volání úklid skoro nikdy neproběhne).
        /// </summary>
        private sealed class AllocationMeter
        {
            private readonly bool _perThread;

            public AllocationMeter()
            {
                long before = System.GC.GetAllocatedBytesForCurrentThread();
                var probe = new byte[4096];
                _perThread = System.GC.GetAllocatedBytesForCurrentThread() - before >= probe.Length;
            }

            public string Source => _perThread ? "počítadlem vlákna" : "haldou Mono";

            public long Bytes() => _perThread ? System.GC.GetAllocatedBytesForCurrentThread() : Profiler.GetMonoUsedSizeLong();
        }

        /// <summary>
        /// Mřížka domů v blocích 3×3 s ulicemi mezi nimi na rovné trávě —
        /// hustota jako referenční město MonoGame (<c>CityFixture</c>), jen větší.
        /// </summary>
        private static Simulation BigCity(GameContent content, out int buildings)
        {
            var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            int house = content.Buildings.IndexOf("house");
            const int half = 100;
            for (int y = -half; y < half; y++)
            {
                for (int x = -half; x < half; x++)
                {
                    bool street = Mod(x, 4) == 3 || Mod(y, 4) == 3;
                    if (street)
                    {
                        sim.TryBuildRoad(x, y);
                    }
                    else
                    {
                        sim.DebugPlaceBuilding(house, x, y);
                    }
                }
            }

            sim.DebugCompleteConstruction();
            buildings = sim.Buildings.Length;
            return sim;
        }

        private static int Mod(int value, int divisor) => ((value % divisor) + divisor) % divisor;
    }
}
