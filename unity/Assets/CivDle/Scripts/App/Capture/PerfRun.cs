#nullable enable
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.Profiling;

namespace CivDle.App
{
    /// <summary>
    /// Měření výkonu v hotové hře (<c>--perf [zpráva]</c>, převod MonoGame
    /// <c>PerfRun</c>): kolik stojí snímek při různém přiblížení nad velkým
    /// městem a kolik tik simulace. Existuje kvůli hlášení „když kousek oddálím,
    /// laguje to" — měří se v playeru, ne v editoru, protože editor má jiné
    /// náklady.
    ///
    /// <para>Snímek se měří skutečným časem s vypnutým VSync (jinak by se
    /// měřilo čekání na monitor); alokace počítadlem vlákna, kde ho runtime
    /// má, jinak velikostí haldy (po 4 KB stránkách — hrubší, ale pozná, že se
    /// alokuje).</para>
    /// </summary>
    public static class PerfRun
    {
        private static readonly float[] Zooms = { 4.0f, 2.5f, 1.6f, 1.2f, 0.9f, 0.7f, 0.55f, 0.45f, 0.3f };

        private const int WarmupFrames = 8;
        private const int MeasuredFrames = 24;

        /// <summary>Změří a zprávu zapíše do logu (a do souboru, je-li zadaný); kód 0.</summary>
        public static IEnumerator Run(GameServices services, string? reportPath, Action<int> finished, double minutes = 20)
        {
            services.CaptureMode = true;
            var city = CityFixture.Grow(services.Content, seed: 20260728, minutes: minutes);
            var content = services.Content;
            var metadata = new SaveMetadata(city.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id, DateTime.UtcNow);
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, new GameLaunch(city, metadata, "měření výkonu"), found => scene = found);
            if (scene == null)
            {
                UnityEngine.Debug.LogError("CivDle: měření — scéna se nenačetla.");
                finished(1);
                yield break;
            }

            int vSync = QualitySettings.vSyncCount;
            int targetFrameRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var meter = new AllocationMeter();
            var report = new StringBuilder();
            report.AppendLine($"=== výkon vykreslování ({city.Buildings.Length} budov, {Screen.width}×{Screen.height}, měřeno {meter.Source}) ===");
            report.AppendLine($"{"zoom",6} {"ms/snímek",12} {"FPS",8} {"B/snímek",12} {"B/sn. pauza",12}");
            float tile = BuildingGeometry.TileSize;
            var focus = new System.Numerics.Vector2((city.CityCenterX + 0.5f) * tile, (city.CityCenterY + 0.5f) * tile);
            var window = new Window();
            foreach (float zoom in Zooms)
            {
                scene.FocusForCapture(focus, zoom);
                for (int i = 0; i < WarmupFrames; i++)
                {
                    yield return null;
                }

                yield return window.Measure(meter);
                double ms = window.Seconds * 1000.0 / MeasuredFrames;
                long running = window.Bytes / MeasuredFrames;

                // Totéž v pauze: za běhu padá do okna i tik simulace (stovky
                // bajtů, měřený zvlášť níž) — v pauze zbude jen kresba a UI.
                scene.Speed.TogglePause();
                yield return null;
                yield return window.Measure(meter);
                scene.Speed.TogglePause();
                report.AppendLine($"{zoom,6:0.00} {ms,12:0.00} {1000.0 / Math.Max(0.001, ms),8:0} {running,12:N0} {window.Bytes / MeasuredFrames,12:N0}");
            }

            QualitySettings.vSyncCount = vSync;
            Application.targetFrameRate = targetFrameRate;
            MeasureTick(city, meter, report);
            report.AppendLine();
            report.AppendLine("Cíl: pod 16 ms (60 FPS). Nad 33 ms je to znát jako sekání.");
            report.AppendLine("Alokace: každý bajt za snímek je práce pro GC, která se vrátí jako záškub.");
            UnityEngine.Debug.Log("CivDle:\n" + report);
            if (reportPath != null)
            {
                try
                {
                    File.WriteAllText(reportPath, report.ToString());
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    UnityEngine.Debug.LogError($"CivDle: zprávu o výkonu nejde zapsat: {error.Message}");
                }
            }

            finished(0);
        }

        /// <summary>Tik simulace: tisíc tiků po zahřátí (stejně jako MonoGame).</summary>
        private static void MeasureTick(Simulation simulation, AllocationMeter meter, StringBuilder report)
        {
            const int Warmup = 200;
            const int Measured = 1000;
            for (int i = 0; i < Warmup; i++)
            {
                simulation.Tick();
            }

            long before = meter.Bytes();
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < Measured; i++)
            {
                simulation.Tick();
            }

            watch.Stop();
            long allocated = Math.Max(0L, meter.Bytes() - before);
            report.AppendLine();
            report.AppendLine($"=== tik simulace ({simulation.Buildings.Length} budov) ===");
            report.AppendLine($"ms/tik:    {watch.Elapsed.TotalMilliseconds / Measured,10:0.000}");
            report.AppendLine($"B/tik:     {allocated / (double)Measured,10:N0}");
        }

        /// <summary>Jedno měřicí okno: <see cref="MeasuredFrames"/> snímků, čas a alokace.</summary>
        private sealed class Window
        {
            public double Seconds { get; private set; }

            public long Bytes { get; private set; }

            public IEnumerator Measure(AllocationMeter meter)
            {
                Seconds = 0;
                Bytes = 0;
                for (int i = 0; i < MeasuredFrames; i++)
                {
                    long before = meter.Bytes();
                    yield return null;
                    Seconds += Time.unscaledDeltaTime;
                    Bytes += Math.Max(0L, meter.Bytes() - before);
                }
            }
        }

        /// <summary>Alokace vlákna, kde je runtime počítá; jinak velikost haldy Mono.</summary>
        private sealed class AllocationMeter
        {
            private readonly bool _perThread;

            public AllocationMeter()
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                var probe = new byte[4096];
                _perThread = GC.GetAllocatedBytesForCurrentThread() - before >= probe.Length;
            }

            public string Source => _perThread ? "počítadlem vlákna" : "haldou Mono";

            public long Bytes() => _perThread ? GC.GetAllocatedBytesForCurrentThread() : Profiler.GetMonoUsedSizeLong();
        }
    }
}
