#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using CivDle.UI;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Filmové záběry traileru (<c>--cinematic složka [--nahled] [--zabery a,b]</c>):
    /// pro každý záběr z <see cref="CinematicShots.Trailer"/> vypěstuje svět
    /// (stejně jako snímky do obchodu, <see cref="StoreShots.Prepare(Core.Content.GalaxyContent, StoreShot)"/>),
    /// vejde do něj a vyrenderuje jízdu kamery jako sekvenci PNG se 60 fps.
    /// Hudbu a střih k nim dělá <c>tools/promo/trailer.py</c>.
    ///
    /// <para>Renderuje se mimo reálný čas pevným krokem (<see cref="VideoTiming"/>):
    /// snímek bez LOD trvá klidně desetinu vteřiny, video přesto běží plynule.
    /// Svět kreslí druhý, schovaný presenter (<see cref="GameScene.RenderOther"/>)
    /// — s vlastní kamerou, časem animací a světlem podle simulace záběru.</para>
    ///
    /// <para><b>Rozehřátí:</b> sítě se pečou po pár čtvercích za snímek. Před
    /// prvním uloženým snímkem se proto scéna vykreslí naprázdno v koncovém
    /// i počátečním záběru kamery — při oddálení pak nic nedoskakuje.</para>
    /// </summary>
    public static class CinematicRun
    {
        /// <summary>Kolik snímků se vykreslí naprázdno, než se začne ukládat.</summary>
        public const int WarmupFrames = 40;

        /// <summary>Natočí záběry; <paramref name="finished"/> dostane návratový kód (0 = vše).</summary>
        /// <param name="only">Jen záběry s těmito jmény (čárkou); <c>null</c> = všechny.</param>
        public static IEnumerator Run(GameServices services, string directory, bool preview, string? only, Action<int> finished)
        {
            services.CaptureMode = true;
            int width = preview ? StoreShots.Width / 2 : StoreShots.Width;
            int height = preview ? StoreShots.Height / 2 : StoreShots.Height;
            int step = preview ? 2 : 1;
            float scale = width / (float)StoreShots.Width;
            var wanted = only == null ? null : new HashSet<string>(only.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            var target = FrameImage.NewTarget(width, height);
            int failed = 0;
            try
            {
                foreach (var shot in CinematicShots.Trailer)
                {
                    if (wanted != null && !wanted.Contains(shot.Name))
                    {
                        continue;
                    }

                    bool ok = false;
                    yield return Shoot(services, shot, directory, width, height, step, scale, target, done => ok = done);
                    failed += ok ? 0 : 1;
                }
            }
            finally
            {
                FrameImage.Release(target);
            }

            Debug.Log($"CivDle: filmové záběry hotové ({(failed == 0 ? "všechny" : $"{failed} selhalo")}) v {directory}");
            finished(failed == 0 ? 0 : 1);
        }

        private static IEnumerator Shoot(
            GameServices services, CinematicShot shot, string directory, int width, int height, int step, float scale,
            RenderTexture target, Action<bool> done)
        {
            var (simulation, focusX, focusY) = StoreShots.Prepare(services.Galaxy, shot.Setup);
            var content = simulation.Content;
            int preset = shot.Setup.World == null ? content.WorldGen.DefaultPresetIndex : content.World.PresetIndex;
            var metadata = new SaveMetadata(shot.Setup.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[preset].Id, DateTime.UtcNow);
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, new GameLaunch(simulation, metadata, $"trailer {shot.Name}"), found => scene = found);
            if (scene == null)
            {
                Debug.LogError($"CivDle: záběr {shot.Name} — scéna se nenačetla.");
                done(false);
                yield break;
            }

            // Simulaci posouvá snímek videa, ne hra; nad městem nic nevisí.
            if (!scene.Speed.IsPaused)
            {
                scene.Speed.TogglePause();
            }

            services.UiContext?.Screens.Clear();
            float tile = BuildingGeometry.TileSize;
            var focus = new System.Numerics.Vector2((focusX + 0.5f) * tile, (focusY + 0.5f) * tile);

            // Kam kamera dohlédne, tam musí být mapa odkrytá — jinak by oddálení
            // ukázalo černou neprozkoumanou zemi kolem vypěstovaného města.
            simulation.Fog.Reveal(focusX, focusY, RevealRadius(shot, width, height, scale));
            string shotDirectory = Path.Combine(directory, shot.Name);
            Directory.CreateDirectory(shotDirectory);
            var world = scene.CreateOffscreenWorld(simulation);

            // Jako fotorežim: mlha války do filmu nepatří (z neprozkoumaného
            // okolí by byla tmavá plocha s hranou přes moře).
            world.OverlayState.FogOfWar = false;
            world.OverlayState.Districts = false;
            var camera = new Camera2D();
            int saved = 0;
            try
            {
                // Rozehřátí: napřed koncový záběr (při oddálení je nejširší), pak počáteční.
                for (int warm = 0; warm < WarmupFrames; warm++)
                {
                    int frame = warm < WarmupFrames / 2 ? shot.FrameCount - 1 : 0;
                    Render(scene, world, simulation, shot, camera, focus, frame, width, height, scale, target, deltaTime: 0f, firstFrame: true);
                    if (warm % 10 == 0)
                    {
                        yield return null;
                    }
                }

                for (int frame = 0; frame < shot.FrameCount; frame++)
                {
                    int ticks = shot.TicksBeforeFrame(frame);
                    for (int t = 0; t < ticks; t++)
                    {
                        simulation.Tick();
                    }

                    Render(scene, world, simulation, shot, camera, focus, frame, width, height, scale, target,
                        deltaTime: 1f / VideoTiming.Fps, firstFrame: frame == 0);
                    if (frame % step == 0)
                    {
                        var image = FrameImage.Compose(FrameImage.Read(target), width, height, null, height);
                        FrameImage.SavePng(image, width, height, Path.Combine(shotDirectory, $"frame-{frame / step:D6}.png"));
                        saved++;
                    }

                    if (frame % 15 == 0)
                    {
                        yield return null; // okno ať žije
                    }
                }
            }
            finally
            {
                world.Dispose();
            }

            Debug.Log($"CivDle: záběr {shotDirectory} ({saved} snímků, {width}×{height})");
            done(saved > 0);
        }

        private static void Render(
            GameScene scene, World.WorldPresenter world, Simulation simulation, CinematicShot shot, Camera2D camera,
            System.Numerics.Vector2 focus, int frame, int width, int height, float scale, RenderTexture target,
            float deltaTime, bool firstFrame)
        {
            if (shot.TimeOfDayAt(frame) is { } time)
            {
                SetTimeOfDay(simulation, time, firstFrame);
            }

            var (pan, zoom) = shot.CameraAt(frame);
            camera.SetViewport(width, height);
            camera.Position = focus + pan * BuildingGeometry.TileSize;
            camera.SetCaptureZoom(zoom * scale);

            // Bez plného detailu by renderer při oddálení přepnul na LOD a z města by byly čtverečky.
            using (DetailLevel.FullDetail())
            {
                scene.RenderOther(world, simulation, camera, target, TiltShiftOptions.Gentle, deltaTime);
            }
        }

        /// <summary>
        /// Poloměr (dlaždice), který pokryje nejširší pohled záběru: polovina
        /// úhlopříčky obrazu při nejmenším přiblížení, k tomu posun kamery
        /// a rezerva na sítě pečené kousek za okrajem.
        /// </summary>
        private static int RevealRadius(CinematicShot shot, int width, int height, float scale)
        {
            float zoom = Math.Min(shot.ZoomFrom, shot.ZoomTo) * scale;
            float halfDiagonal = (float)Math.Sqrt(width * (double)width + height * (double)height) * 0.5f;
            float pan = Math.Max(shot.PanFrom.Length(), shot.PanTo.Length());
            return (int)Math.Ceiling(halfDiagonal / (zoom * BuildingGeometry.TileSize) + pan) + 16;
        }

        /// <summary>
        /// Posune denní dobu na časosběr. Ladicí posun jde jen dopředu (přes
        /// půlnoc přičte den), takže po prvním snímku se posouvá jen o kousek
        /// vpřed — tik simulace, který čas mezitím posunul za cíl, se nechá být,
        /// jinak by každý snímek přeskočil celý den a s ním i roční období.
        /// </summary>
        private static void SetTimeOfDay(Simulation simulation, double time, bool firstFrame)
        {
            double ahead = time - simulation.TimeOfDay01;
            ahead -= Math.Floor(ahead);
            if (firstFrame || ahead < 0.5)
            {
                simulation.DebugSetTimeOfDay(time);
            }
        }
    }
}
