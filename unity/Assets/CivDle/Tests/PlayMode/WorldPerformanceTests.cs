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
        private static readonly float[] Zooms = { 4.0f, 2.5f, 1.6f, 1.2f, 0.9f, 0.7f, 0.55f, 0.45f, 0.3f, 0.18f, 0.12f };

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
            // Rychlé oddálení kolečkem z blízka až na nejmenší zoom: nově viditelný
            // terén se dřív pekl celý v jednom snímku a hra sekala (stovky ms).
            var sweep = new Stopwatch();
            double sweepWorst = 0;
            var sweepLayers = new System.Collections.Generic.Dictionary<string, double>();
            const int sweepFrames = 14;

            // Výchozí pohled jako ve hře: město zblízka už nakreslené.
            camera.CenterOn(new System.Numerics.Vector2(sim.CityCenterX * 16f, sim.CityCenterY * 16f), 1.6f);
            for (int i = 0; i < 30; i++)
            {
                world.Present(sim, camera, 0.016f);
                yield return null;
            }

            var frames = new StringBuilder("        snímky ms:");
            for (int i = 1; i <= sweepFrames; i++)
            {
                float zoom = 1.6f * (float)System.Math.Pow(0.12 / 1.6, i / (double)sweepFrames);
                camera.CenterOn(new System.Numerics.Vector2(sim.CityCenterX * 16f, sim.CityCenterY * 16f), zoom);
                double frame = 0;
                foreach (var (name, present) in Layers(world, sim, camera))
                {
                    sweep.Restart();
                    present();
                    sweep.Stop();
                    double ms = sweep.Elapsed.TotalMilliseconds;
                    frame += ms;
                    sweepLayers.TryGetValue(name, out double previous);
                    sweepLayers[name] = System.Math.Max(previous, ms);
                }

                sweepWorst = System.Math.Max(sweepWorst, frame);
                frames.Append($" {zoom:0.00}={frame:0}");
                yield return null;
            }

            report.AppendLine($"oddálení 1,6 → 0,12 za {sweepFrames} snímků: nejhorší snímek {sweepWorst:0.00} ms (hrubě upečeno {world.Terrain.CoarseBakeCount} chunků)");
            var sweepLine = new StringBuilder("        nejhorší vrstvy ms:");
            foreach (var pair in sweepLayers)
            {
                if (pair.Value >= 0.5)
                {
                    sweepLine.Append($" {pair.Key} {pair.Value:0.0};");
                }
            }

            report.AppendLine(sweepLine.ToString());
            report.AppendLine(frames.ToString());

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
                TimeBreakdown(world, sim, camera, report);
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
            Assert.That(sweepWorst, Is.LessThan(120.0), "rychlé oddálení nesmí zaseknout hru");
        }

        /// <summary>
        /// „Hotovo, když" F4: svět v ustáleném stavu nealokuje. Pevný výřez
        /// (zblízka se vším životem, středně, z výšky), dvanáct set snímků
        /// zahřátí — bazény a seznamy dorostou na svou velikost, lidé vyšlapou
        /// stezky — a pak šedesát snímků, ve kterých
        /// <see cref="WorldPresenter.Present"/> nesmí sáhnout na haldu.
        ///
        /// <para>Halda Mono roste po 4 KB stránkách, takže test pozná, že se
        /// alokuje, ale ne kde; na bajt (a po vrstvách) to měří
        /// <c>SteadyAllocationTests</c> v CivDle.Art.Tests.</para>
        /// </summary>
        [UnityTest]
        public IEnumerator TheWorldDoesNotAllocateInSteadyState()
        {
            string data = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
            var content = new ContentLoader().LoadFrom(data);
            var sim = SmallCity(content);
            sim.DebugSetTimeOfDay(0.95); // v noci kreslí i okna a lampy
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            var materials = new WorldMaterials();
            var root = new GameObject("Allocation world").transform;
            var world = new WorldPresenter(sim, sprites, atlas, materials, root);
            var camera = new Camera2D();
            camera.SetViewport(1920, 1080);
            var meter = new AllocationMeter();
            var report = new StringBuilder();
            long worst = 0;
            foreach (float zoom in new[] { 2.0f, 0.7f, 0.3f })
            {
                camera.CenterOn(new System.Numerics.Vector2(sim.CityCenterX * 16f, sim.CityCenterY * 16f), zoom);

                // Paměť terénu (bloky 32×32) se plní líně, jak zvěř bloudí po
                // okolí — ohraničený rozjezd, ne ustálený stav; nahřeje se předem.
                var area = CameraRig.VisibleTiles(camera);
                for (int y = area.yMin - 96; y < area.yMax + 96; y++)
                {
                    for (int x = area.xMin - 96; x < area.xMax + 96; x++)
                    {
                        sim.BiomeAt(x, y);
                    }
                }

                for (int i = 0; i < 1200; i++)
                {
                    world.Present(sim, camera, 0.016f);
                    if (i % 20 == 0)
                    {
                        yield return null;
                    }
                }

                long allocated = 0;
                for (int i = 0; i < 60; i++)
                {
                    long before = meter.Bytes();
                    world.Present(sim, camera, 0.016f);
                    allocated += System.Math.Max(0L, meter.Bytes() - before);
                }

                report.AppendLine($"zoom {zoom:0.00}: {allocated} B za 60 snímků");
                worst = System.Math.Max(worst, allocated);
                if (allocated > 0)
                {
                    Breakdown(world, sim, camera, meter, report);
                }

                yield return null;
            }

            UnityEngine.Debug.Log("CivDle: alokace světa (" + meter.Source + ")\n" + report);
            world.Dispose();
            Object.Destroy(root.gameObject);
            materials.Dispose();
            atlas.Dispose();
            Assert.That(worst, Is.EqualTo(0), "svět v ustáleném stavu nealokuje:\n" + report);
        }

        /// <summary>
        /// Kdo alokuje: každá vrstva světa zvlášť, šest set snímků (halda Mono
        /// roste po stránkách, malé alokace se ukážou až v součtu).
        /// </summary>
        private static void Breakdown(WorldPresenter world, Simulation sim, Camera2D camera, AllocationMeter meter, StringBuilder report)
        {
            foreach (var (name, present) in Layers(world, sim, camera))
            {
                for (int i = 0; i < 30; i++)
                {
                    present();
                }

                long total = 0;
                for (int i = 0; i < 600; i++)
                {
                    long before = meter.Bytes();
                    present();
                    total += System.Math.Max(0L, meter.Bytes() - before);
                }

                if (total > 0)
                {
                    report.AppendLine($"    {name}: {total} B za 600 snímků");
                }
            }
        }

        /// <summary>
        /// Kolik stojí každá vrstva světa zvlášť (průměr ms za snímek) — ať je
        /// vidět, kam jde čas synchronizace, ne jen jeho součet.
        /// </summary>
        private static void TimeBreakdown(WorldPresenter world, Simulation sim, Camera2D camera, StringBuilder report)
        {
            var watch = new Stopwatch();
            var line = new StringBuilder("        vrstvy ms:");
            foreach (var (name, present) in Layers(world, sim, camera))
            {
                for (int i = 0; i < 4; i++)
                {
                    present();
                }

                watch.Restart();
                for (int i = 0; i < MeasuredFrames; i++)
                {
                    present();
                }

                watch.Stop();
                double average = watch.Elapsed.TotalMilliseconds / MeasuredFrames;
                if (average >= 0.05)
                {
                    line.Append($" {name} {average:0.00};");
                }
            }

            report.AppendLine(line.ToString());
        }

        /// <summary>Vrstvy světa ve stejném pořadí jako <see cref="WorldPresenter.Present"/>.</summary>
        private static (string Name, System.Action Present)[] Layers(WorldPresenter world, Simulation sim, Camera2D camera)
        {
            float night = DayNightCycle.NightFactor(sim.TimeOfDay01);
            var tiles = CameraRig.VisibleTiles(camera);
            var season = SeasonGround.From(sim.CurrentSeason);
            float time = 0f;
            return new (string, System.Action)[]
            {
                ("terén", () => world.Terrain.Present(sim.Terrain, sim.BiomeOverrideMap, sim.TerrainRevision, season, tiles)),
                ("zem", () => world.Ground.Present(sim, camera, 0.016f)),
                ("překryvy", () => world.Overlays.Present(sim, camera, world.OverlayState)),
                ("porost a značky", () => world.Props.Present(sim, camera, time += 0.016f, 0.016f)),
                ("silnice", () => world.Roads.Present(sim, camera)),
                ("budovy", () => world.Buildings.Present(sim, camera, 0.016f)),
                ("z výšky", () =>
                {
                    if (WorldLod.ShowsIndividuals(camera.Zoom))
                    {
                        world.Aggregate.Hide();
                    }
                    else
                    {
                        world.Aggregate.Present(sim, camera, night);
                    }
                }),
                ("noční světla", () => world.NightLights.Present(sim, camera, night, time += 0.016f)),
                ("nebe", () => world.Sky.Present(sim, camera, 0.016f)),
                ("voda", () => world.Water.Present(sim, camera, 0.016f)),
                ("život", () => world.Life.Present(sim, camera, 0.016f)),
                ("světy", () => world.Features.Present(sim, camera, 0.016f)),
            };
        }

        /// <summary>Menší čtvrť (rychlý test): domy v blocích s ulicemi, lidé a provoz.</summary>
        private static Simulation SmallCity(GameContent content)
        {
            var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            int house = content.Buildings.IndexOf("house");
            for (int y = -30; y < 30; y++)
            {
                for (int x = -30; x < 30; x++)
                {
                    if (Mod(x, 4) == 3 || Mod(y, 4) == 3)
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
            sim.SetPopulationForTest(2000);
            return sim;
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
