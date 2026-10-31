#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CivDle.App;
using CivDle.Core.Save;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Kde snímek alokuje (F8 „žádné alokace za snímek ve světě a HUD").
    ///
    /// <para>Halda Mono měří po 4 KB stránkách a jen řekne, <i>že</i> se
    /// alokuje. Tady se snímky pozastavené hry (tik simulace se měří zvlášť)
    /// nahrají Profilerem s callstacky alokací a každý <c>GC.Alloc</c> se
    /// přičte metodě CivDle, která ho způsobila, a nejbližšímu markeru.
    /// Zpráva: <c>dist/unity/logs/alloc-frame.txt</c>.</para>
    /// </summary>
    public sealed class FrameAllocationTests
    {
        private const int Frames = 30;

        [UnityTest]
        [Explicit("diagnostika alokací za snímek — spouští se ručně filtrem")]
        public IEnumerator WhereDoesAFrameAllocate()
        {
            var rig = UiRig.Create("civdle-alloc");
            return TestRig.Run(Body(rig), rig.Cleanup);
        }

        private static IEnumerator Body(UiRig rig)
        {
#if UNITY_EDITOR
            var services = rig.Services;
            services.CaptureMode = true;
            var city = CityFixture.Grow(services.Content, seed: 20260728, minutes: 6);
            var content = services.Content;
            var metadata = new SaveMetadata(city.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id, DateTime.UtcNow);
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, new GameLaunch(city, metadata, "alokace"), found => scene = found);
            Assert.IsNotNull(scene, "scéna se nenačetla");
            scene!.Speed.TogglePause();

            var report = new StringBuilder();
            report.AppendLine($"=== alokace za snímek v pauze ({city.Buildings.Length} budov, {Frames} snímků na přiblížení) ===");
            float tile = BuildingGeometry.TileSize;
            var focus = new System.Numerics.Vector2((city.CityCenterX + 0.5f) * tile, (city.CityCenterY + 0.5f) * tile);
            foreach (float zoom in new[] { 2.5f, 1.2f, 0.45f })
            {
                scene.FocusForCapture(focus, zoom);
                for (int i = 0; i < 10; i++)
                {
                    yield return null;
                }

                var tally = new Tally();
                yield return Record(tally);
                tally.Write(report, zoom);
            }

            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
            Directory.CreateDirectory(logs);
            string path = Path.Combine(logs, "alloc-frame.txt");
            File.Delete(path);
            File.WriteAllText(path, report.ToString());
            Debug.Log("CivDle: alokace za snímek\n" + report);
#else
            Assert.Ignore("jen v editoru (Profiler)");
            yield break;
#endif
        }

#if UNITY_EDITOR
        /// <summary>Nahraje <see cref="Frames"/> snímků Profilerem a sečte jejich <c>GC.Alloc</c>.</summary>
        private static IEnumerator Record(Tally tally)
        {
            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            UnityEditorInternal.ProfilerDriver.profileEditor = false;
            UnityEngine.Profiling.Profiler.enableAllocationCallstacks = true;
            UnityEditorInternal.ProfilerDriver.enabled = true;
            for (int i = 0; i < Frames; i++)
            {
                yield return null;
            }

            UnityEditorInternal.ProfilerDriver.enabled = false;
            UnityEngine.Profiling.Profiler.enableAllocationCallstacks = false;
            yield return null; // poslední snímek se dopíše

            int first = UnityEditorInternal.ProfilerDriver.firstFrameIndex;
            int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
            for (int frame = Math.Max(0, first); frame <= last; frame++)
            {
                using var view = UnityEditorInternal.ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (view == null || !view.valid)
                {
                    continue;
                }

                tally.Frames++;
                tally.Add(view);
            }
        }

        /// <summary>Součty alokací podle metody CivDle a podle markeru.</summary>
        private sealed class Tally
        {
            private readonly Dictionary<string, (long Bytes, int Count)> _byMethod = new Dictionary<string, (long, int)>();
            private readonly Dictionary<string, (long Bytes, int Count)> _byMarker = new Dictionary<string, (long, int)>();
            private readonly List<ulong> _callstack = new List<ulong>();
            private long _total;
            private int _count;

            public int Frames { get; set; }

            public void Add(UnityEditor.Profiling.RawFrameDataView view)
            {
                int gcAlloc = view.GetMarkerId("GC.Alloc");

                // Vzorky jdou do hloubky; zásobník rodičů dá nejbližší marker.
                var parents = new Stack<(int Index, int Remaining)>();
                for (int i = 0; i < view.sampleCount; i++)
                {
                    while (parents.Count > 0 && parents.Peek().Remaining == 0)
                    {
                        parents.Pop();
                    }

                    string parent = parents.Count > 0 ? view.GetSampleName(parents.Peek().Index) : "(kořen)";
                    if (parents.Count > 0)
                    {
                        var top = parents.Pop();
                        parents.Push((top.Index, top.Remaining - 1));
                    }

                    if (view.GetSampleMarkerId(i) == gcAlloc)
                    {
                        long bytes = view.GetSampleMetadataCount(i) > 0 ? view.GetSampleMetadataAsLong(i, 0) : 0;
                        _total += bytes;
                        _count++;
                        Add(_byMarker, parent, bytes);
                        Add(_byMethod, Caller(view, i), bytes);
                    }

                    int children = view.GetSampleChildrenCount(i);
                    if (children > 0)
                    {
                        parents.Push((i, children));
                    }
                }
            }

            public void Write(StringBuilder report, float zoom)
            {
                int frames = Math.Max(1, Frames);
                report.AppendLine();
                report.AppendLine($"--- zoom {zoom:0.00}: {_total / frames:N0} B a {_count / (double)frames:0.0} alokací na snímek ({Frames} snímků)");
                report.AppendLine("podle metody (B/snímek, počet/snímek):");
                foreach (var entry in _byMethod.OrderByDescending(e => e.Value.Bytes).Take(25))
                {
                    report.AppendLine($"  {entry.Value.Bytes / frames,8:N0} {entry.Value.Count / (double)frames,6:0.0}  {entry.Key}");
                }

                report.AppendLine("podle markeru:");
                foreach (var entry in _byMarker.OrderByDescending(e => e.Value.Bytes).Take(15))
                {
                    report.AppendLine($"  {entry.Value.Bytes / frames,8:N0} {entry.Value.Count / (double)frames,6:0.0}  {entry.Key}");
                }
            }

            /// <summary>Tři nejbližší řízené metody callstacku (první z CivDle zvýrazněná).</summary>
            private string Caller(UnityEditor.Profiling.RawFrameDataView view, int sample)
            {
                _callstack.Clear();
                view.GetSampleCallstack(sample, _callstack);
                var names = new List<string>();
                string? ours = null;
                foreach (ulong address in _callstack)
                {
                    var method = view.ResolveMethodInfo(address);
                    if (string.IsNullOrEmpty(method.methodName))
                    {
                        continue;
                    }

                    if (names.Count < 3)
                    {
                        names.Add(method.methodName);
                    }

                    if (ours == null && method.methodName.Contains("CivDle"))
                    {
                        ours = $"{method.methodName} ({Path.GetFileName(method.sourceFileName)}:{method.sourceFileLine})";
                    }
                }

                if (names.Count == 0)
                {
                    return "(bez callstacku)";
                }

                return ours == null ? string.Join(" ← ", names) : $"{ours}  [{string.Join(" ← ", names)}]";
            }

            private static void Add(Dictionary<string, (long Bytes, int Count)> into, string key, long bytes)
            {
                into.TryGetValue(key, out var value);
                into[key] = (value.Bytes + bytes, value.Count + 1);
            }
        }
#endif
    }
}
