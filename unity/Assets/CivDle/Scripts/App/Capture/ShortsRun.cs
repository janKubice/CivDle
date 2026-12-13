#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Capture.Shorts;
using CivDle.Logic.Scene;
using CivDle.UI;
using CivDle.UI.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Natočí shorty — svislá videa na sítě (<c>--shorts složka [--zabery 1,2]</c>).
    ///
    /// <para>Každý záběr (<see cref="ShortSegment"/>) se vykreslí jako sekvence PNG
    /// do <c>složka/&lt;short&gt;/seg-NN/</c> a vedle se zapíše <c>manifest.json</c>.
    /// Háček, popisky, koncovou kartu a hudbu přidá <c>tools/shorts_compose.py</c>
    /// (ffmpeg) — texty mají jedno místo, rozpis <c>docs/steam/shorts-plan.csv</c>.</para>
    ///
    /// <para>Dvě cesty kreslení:</para>
    /// <list type="bullet">
    /// <item><description><b>Svět na výšku</b> (<see cref="ShortLayout.Full"/>): kopie
    /// světa mimo obrazovku jako u filmových záběrů (<see cref="CinematicRun"/>) —
    /// simulaci posouvá snímek, ne čas počítače, takže video nikdy nezasekne.</description></item>
    /// <item><description><b>Karta</b> (<see cref="ShortLayout.Card"/>): živá hra i s HUD
    /// a obrazovkou na šířku. Unity má pevný krok snímku
    /// (<see cref="Time.captureFramerate"/>), takže i živá hra běží po snímcích.</description></item>
    /// </list>
    /// <para>Kurzor a kroužek kliku se kreslí do hotového snímku podle režie záběru.</para>
    /// </summary>
    public static class ShortsRun
    {
        /// <summary>Kolik snímků se svět před záběrem „rozehřeje" (zvěř, kouř, voda).</summary>
        public const int WarmupFrames = 90;

        public static IEnumerator Run(GameServices services, string directory, string? only, Action<int> finished)
        {
            services.CaptureMode = true;

            // Shorty jsou anglicky: HUD a obrazovky na kartách musí mluvit stejně jako titulky.
            services.Loc.SetLanguage("en");
            var worlds = new ShortWorlds(services.Galaxy);
            int failed = 0;
            foreach (var spec in ShortCatalog.Select(only))
            {
                bool ok = false;
                var started = DateTime.UtcNow;
                yield return Shoot(services, worlds, spec, Path.Combine(directory, spec.Name), done => ok = done);
                Debug.Log($"CivDle: short {spec.Name} {(ok ? "hotový" : "SELHAL")} za {(DateTime.UtcNow - started).TotalSeconds:0} s");
                failed += ok ? 0 : 1;
            }

            Time.captureFramerate = 0;
            Debug.Log($"CivDle: shorty hotové ({(failed == 0 ? "všechny" : $"{failed} selhalo")}) v {directory}");
            finished(failed == 0 ? 0 : 1);
        }

        private static IEnumerator Shoot(GameServices services, ShortWorlds worlds, ShortSpec spec, string directory, Action<bool> done)
        {
            Directory.CreateDirectory(directory);
            worlds.Previous = null;
            var segmentFrames = new List<(string Dir, int Frames, ShortLayout Layout)>();
            for (int i = 0; i < spec.Segments.Count; i++)
            {
                var segment = spec.Segments[i];
                ShortStage stage;
                try
                {
                    stage = segment.Stage(worlds);
                }
                catch (Exception error)
                {
                    Debug.LogError($"CivDle: short {spec.Name}, záběr {i}: příprava světa selhala — {error}");
                    done(false);
                    yield break;
                }

                worlds.Remember(stage);
                string segmentDirectory = Path.Combine(directory, $"seg-{i:D2}");
                if (Directory.Exists(segmentDirectory))
                {
                    Directory.Delete(segmentDirectory, recursive: true);
                }

                Directory.CreateDirectory(segmentDirectory);
                int saved = 0;
                var routine = segment.Layout == ShortLayout.Full
                    ? ShootWorld(services, spec, segment, stage, segmentDirectory, count => saved = count)
                    : ShootCard(services, spec, segment, stage, segmentDirectory, count => saved = count);
                yield return routine;
                if (saved != segment.FrameCount)
                {
                    Debug.LogError($"CivDle: short {spec.Name}, záběr {i}: uloženo {saved} z {segment.FrameCount} snímků.");
                    done(false);
                    yield break;
                }

                segmentFrames.Add(($"seg-{i:D2}", saved, segment.Layout));
            }

            File.WriteAllText(Path.Combine(directory, "manifest.json"), Manifest(spec, segmentFrames), new UTF8Encoding(false));
            done(true);
        }

        // --- svět na výšku ----------------------------------------------------------------

        private static IEnumerator ShootWorld(
            GameServices services, ShortSpec spec, ShortSegment segment, ShortStage stage, string directory, Action<int> done)
        {
            var simulation = stage.Simulation;
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, Launch(simulation, spec), found => scene = found);
            if (scene == null)
            {
                Debug.LogError($"CivDle: short {spec.Name} — scéna se nenačetla.");
                done(0);
                yield break;
            }

            // Simulaci posouvá snímek videa, ne hra; nad městem nic nevisí.
            if (!scene.Speed.IsPaused)
            {
                scene.Speed.TogglePause();
            }

            services.UiContext?.Screens.Clear();
            var (width, height) = segment.Size;
            var target = FrameImage.NewTarget(width, height);
            var world = scene.CreateOffscreenWorld(simulation, services.Loc);
            world.OverlayState.FogOfWar = segment.Fog;
            world.OverlayState.Districts = false;
            var context = new ShortContext(stage, segment);
            simulation.Fog.Reveal(stage.FocusX, stage.FocusY, RevealRadius(segment, width, height));
            var camera = new Camera2D();
            int saved = 0;
            double pendingTicks = 0;
            try
            {
                // Rozehřátí na prvním snímku: voda, kouř a zvěř se rozběhnou, simulace stojí.
                for (int warm = 0; warm < WarmupFrames; warm++)
                {
                    context.Frame = 0;
                    Render(scene, world, segment, context, camera, width, height, target, warm == 0 ? 0f : 1f / VideoTiming.Fps);
                    if (warm % 15 == 0)
                    {
                        yield return null;
                    }
                }

                for (int frame = 0; frame < segment.FrameCount; frame++)
                {
                    context.Frame = frame;
                    segment.Direct?.Invoke(context);
                    ShowPrayer(world, context, camera);

                    double speed = context.Speed ?? segment.SpeedAt(context.Progress);
                    pendingTicks += Math.Max(0, speed) * Simulation.TicksPerSecond / VideoTiming.Fps;
                    int ticks = (int)pendingTicks;
                    pendingTicks -= ticks;
                    if (ticks > 0)
                    {
                        if (segment.Advance != null)
                        {
                            segment.Advance(context, ticks);
                        }
                        else
                        {
                            for (int t = 0; t < ticks; t++)
                            {
                                simulation.Tick();
                            }
                        }
                    }

                    Render(scene, world, segment, context, camera, width, height, target, 1f / VideoTiming.Fps);
                    var pixels = FrameImage.Compose(FrameImage.Read(target), width, height, null, height);
                    if (context.CursorVisible)
                    {
                        var screen = camera.WorldToScreen((context.CursorTile) * BuildingGeometry.TileSize);
                        ShortCursorArt.Draw(pixels, width, height, screen.X, screen.Y, scale: 3, context.SinceClick, context.CursorDown);
                    }

                    FrameImage.SavePng(pixels, width, height, Path.Combine(directory, $"frame-{frame:D6}.png"));
                    saved++;
                    if (frame % 10 == 0)
                    {
                        yield return null; // okno ať žije
                    }
                }
            }
            finally
            {
                world.Dispose();
                FrameImage.Release(target);
            }

            done(saved);
        }

        private static void Render(
            GameScene scene, World.WorldPresenter world, ShortSegment segment, ShortContext context, Camera2D camera,
            int width, int height, RenderTexture target, float deltaTime)
        {
            var simulation = context.Simulation;

            // Denní doba jen pro obraz: hodiny simulace jdou dál (posouvat je by
            // šlo jen dopředu a při časosběru by každý snímek přeskočil den).
            simulation.DebugShowTimeOfDay(context.TimeOfDay ?? DayAt(segment, context.Progress));

            var (center, zoom) = ShortCamera.At(segment, context);
            camera.SetViewport(width, height);
            camera.Position = center * BuildingGeometry.TileSize;
            camera.SetCaptureZoom(zoom);
            camera.UpdateShake(deltaTime);

            if (context.ZonePreview is { } zone)
            {
                world.OverlayState.ZonePreviewType = zone.Type;
                world.OverlayState.ZonePreview = (zone.X, zone.Y, zone.Width, zone.Height);
            }
            else
            {
                world.OverlayState.ZonePreviewType = -1;
            }

            // Bez plného detailu by renderer při oddálení přepnul na LOD a z města by byly čtverečky.
            try
            {
                using (DetailLevel.FullDetail())
                {
                    scene.RenderOther(world, simulation, camera, target, segment.TiltShift ? TiltShiftOptions.Gentle : null, deltaTime);
                }
            }
            finally
            {
                simulation.DebugShowTimeOfDay(null);
            }
        }

        /// <summary>
        /// Podívaná modlitby z režie záběru — hra ji kreslí jen po kliku hráče
        /// (WorldInteraction), záběr modlí přímo přes simulaci.
        /// </summary>
        private static void ShowPrayer(World.WorldPresenter world, ShortContext context, Camera2D camera)
        {
            if (context.Prayer is not { } prayer)
            {
                return;
            }

            context.Prayer = null;
            if (world.Juice is { } juice)
            {
                var at = prayer.Tile * BuildingGeometry.TileSize; // dlaždice už míří na střed
                float shake = juice.Effects.OnPrayer(context.Simulation, prayer.Effect, prayer.Outcome, at.X, at.Y);
                if (shake > 0f)
                {
                    camera.Shake(shake);
                }
            }
        }

        private static double? DayAt(ShortSegment segment, double progress)
        {
            if (segment.DayFrom is not { } from || segment.DayTo is not { } to)
            {
                return null;
            }

            double time = from + (to - from) * progress;
            return time - Math.Floor(time);
        }

        private static int RevealRadius(ShortSegment segment, int width, int height)
        {
            float zoom = Math.Max(0.12f, Math.Min(segment.ZoomFrom, segment.ZoomTo));
            float halfDiagonal = (float)Math.Sqrt(width * (double)width + height * (double)height) * 0.5f;
            float pan = Math.Max(segment.PanFrom.Length(), segment.PanTo.Length());
            return (int)Math.Ceiling(halfDiagonal / (zoom * BuildingGeometry.TileSize) + pan) + 48;
        }

        // --- karta: živá hra s HUD ---------------------------------------------------------

        private static IEnumerator ShootCard(
            GameServices services, ShortSpec spec, ShortSegment segment, ShortStage stage, string directory, Action<int> done)
        {
            var simulation = stage.Simulation;
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, Launch(simulation, spec), found => scene = found);
            if (scene == null || services.Ui == null || services.UiContext is not { } ui)
            {
                Debug.LogError($"CivDle: short {spec.Name} — karta potřebuje scénu i UI.");
                done(0);
                yield break;
            }

            var (width, height) = segment.Size;
            var worldTarget = FrameImage.NewTarget(width, height);
            var uiTarget = FrameImage.NewTarget(width, height, depth: false);
            services.Ui.RenderInto(uiTarget);
            scene.SetPhotoMode(false);
            if (scene.Speed.IsPaused)
            {
                scene.Speed.TogglePause();
            }

            simulation.Fog.Reveal(stage.FocusX, stage.FocusY, RevealRadius(segment, width, height));
            ui.Screens.Clear();
            var context = new ShortContext(stage, segment);
            var camera = new Camera2D();
            string? shownScreen = null;
            IUiScreen? screen = null;
            int saved = 0;

            // Pevný krok: živá hra (HUD, simulace) jde po snímcích videa, ne podle výkonu.
            Time.captureFramerate = VideoTiming.Fps;
            try
            {
                for (int warm = 0; warm < 30; warm++)
                {
                    Focus(scene, segment, context, camera, width, height);
                    yield return null;
                }

                for (int frame = 0; frame < segment.FrameCount; frame++)
                {
                    context.Frame = frame;
                    context.Screen = segment.Screen;
                    segment.Direct?.Invoke(context);
                    if (context.Screen != shownScreen)
                    {
                        if (screen != null)
                        {
                            ui.Screens.Clear();
                        }

                        shownScreen = context.Screen;
                        screen = shownScreen == null ? null : ScreenFor(shownScreen, ui, simulation, services);
                        if (screen != null)
                        {
                            ui.Screens.Push(screen);
                        }
                    }

                    Focus(scene, segment, context, camera, width, height);
                    yield return null; // HUD a simulace se posunou o snímek

                    simulation.DebugShowTimeOfDay(context.TimeOfDay);
                    try
                    {
                        using (DetailLevel.FullDetail())
                        {
                            scene.RenderTo(worldTarget, camera, fullDetail: true, tiltShift: null);
                        }
                    }
                    finally
                    {
                        simulation.DebugShowTimeOfDay(null);
                    }

                    var pixels = FrameImage.Compose(FrameImage.Read(worldTarget), width, height, FrameImage.Read(uiTarget), height);
                    var cursor = CardCursor(context, segment, screen, uiTarget, camera);
                    if (cursor is { } point)
                    {
                        ShortCursorArt.Draw(pixels, width, height, point.x, point.y, scale: 4, context.SinceClick, context.CursorDown);
                    }

                    FrameImage.SavePng(pixels, width, height, Path.Combine(directory, $"frame-{frame:D6}.png"));
                    saved++;
                }
            }
            finally
            {
                Time.captureFramerate = 0;
                ui.Screens.Clear();
                services.Ui.RenderInto(null);
                FrameImage.Release(uiTarget);
                FrameImage.Release(worldTarget);
            }

            done(saved);
        }

        private static void Focus(GameScene scene, ShortSegment segment, ShortContext context, Camera2D camera, int width, int height)
        {
            var (center, zoom) = ShortCamera.At(segment, context);
            camera.SetViewport(width, height);
            camera.Position = center * BuildingGeometry.TileSize;
            camera.SetCaptureZoom(zoom);
            camera.UpdateShake(deltaTime);
            scene.FocusForCapture(camera.Position, zoom);
        }

        /// <summary>
        /// Kurzor na kartě: z režie (pixely karty, nebo dlaždice světa), u obrazovky
        /// Vzestupu sám jede na velké tlačítko a v ~70 % záběru na něj klikne.
        /// </summary>
        private static (float x, float y)? CardCursor(ShortContext context, ShortSegment segment, IUiScreen? screen, RenderTexture uiTarget, Camera2D camera)
        {
            if (context.CursorScreen is { } screenPoint)
            {
                return context.CursorVisible ? (screenPoint.X, screenPoint.Y) : ((float, float)?)null;
            }

            if (screen != null && screen.Root.Q(className: "civ-big-button") is { } button && button.panel != null)
            {
                var bounds = button.worldBound;
                float panelWidth = button.panel.visualTree.layout.width;
                float scale = panelWidth > 0 ? uiTarget.width / panelWidth : 1f;
                var target = new Vector2(bounds.center.x * scale, bounds.center.y * scale);
                var start = new Vector2(uiTarget.width * 0.78f, uiTarget.height * 0.86f);
                double t = context.Seconds;
                double arrive = segment.Seconds * 0.55;
                var position = ShortContext.Glide(
                    new System.Numerics.Vector2(start.x, start.y), new System.Numerics.Vector2(target.x, target.y), 0.6, arrive, t);
                if (t >= segment.Seconds * 0.7 && context.SinceClick > 5)
                {
                    context.Click();
                }

                return (position.X, position.Y);
            }

            if (!context.CursorVisible)
            {
                return null;
            }

            var world = camera.WorldToScreen(context.CursorTile * BuildingGeometry.TileSize);
            return (world.X, world.Y);
        }

        private static IUiScreen? ScreenFor(string key, UiContext ui, Simulation simulation, GameServices services) => key switch
        {
            "galaxy" => GalaxyFor(ui, simulation, services),
            "ascension" => new AscensionScreen(ui, simulation),
            "quests" => new QuestsScreen(ui, simulation),
            "prayer" => new PrayerScreen(ui, simulation, (_, _) => { }),
            "settlements" => new SettlementsScreen(ui, simulation, new Camera2D()),
            "chronicle" => new ChroniclePageScreen(ui, simulation),
            _ => null,
        };

        /// <summary>
        /// Mapa galaxie nad městem: brána se otevře stejnou cestou jako v ladicím
        /// menu (dostavěný projekt), planety se upečou z map světů.
        /// </summary>
        private static IUiScreen? GalaxyFor(UiContext ui, Simulation simulation, GameServices services)
        {
            int gate = simulation.Content.Buildings.IndexOf("star_gate");
            if (!simulation.IsGateOpened && gate >= 0)
            {
                simulation.DebugBuildNearCity(gate);
            }

            var content = simulation.Content;
            var metadata = new SaveMetadata(simulation.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id, DateTime.UtcNow);
            var session = Core.Galaxy.GalaxySession.Resume(services.Galaxy, new LoadedSave(simulation, metadata, null));
            session.State.Refresh(simulation);
            return new GalaxyScreen(ui, session);
        }

        // --- společné ----------------------------------------------------------------------

        private static GameLaunch Launch(Simulation simulation, ShortSpec spec)
        {
            var content = simulation.Content;
            var metadata = new SaveMetadata(simulation.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.World.PresetIndex >= 0 ? content.World.PresetIndex : content.WorldGen.DefaultPresetIndex].Id,
                DateTime.UtcNow);
            return new GameLaunch(simulation, metadata, $"short {spec.Name}");
        }

        private static string Manifest(ShortSpec spec, List<(string Dir, int Frames, ShortLayout Layout)> segments)
        {
            var json = new StringBuilder();
            json.Append("{\n");
            json.Append($"  \"name\": \"{spec.Name}\",\n");
            json.Append($"  \"number\": {spec.Number},\n");
            json.Append("  \"width\": 1080, \"height\": 1920,\n");
            json.Append($"  \"fps\": {VideoTiming.Fps},\n");
            json.Append(spec.Music == null ? "  \"music\": null,\n" : $"  \"music\": \"{spec.Music}\",\n");
            json.Append($"  \"crossfade\": {spec.Crossfade.ToString(CultureInfo.InvariantCulture)},\n");
            json.Append($"  \"loop\": {(spec.Loop ? "true" : "false")},\n");
            json.Append("  \"segments\": [\n");
            for (int i = 0; i < segments.Count; i++)
            {
                var (dir, frames, layout) = segments[i];
                json.Append($"    {{\"dir\": \"{dir}\", \"frames\": {frames}, \"layout\": \"{(layout == ShortLayout.Full ? "full" : "card")}\"}}");
                json.Append(i < segments.Count - 1 ? ",\n" : "\n");
            }

            json.Append("  ],\n");
            json.Append("  \"captions\": [");
            var captions = spec.Captions ?? Array.Empty<ShortCaption>();
            for (int i = 0; i < captions.Count; i++)
            {
                var caption = captions[i];
                json.Append(i == 0 ? "\n" : ",\n");
                json.Append($"    {{\"text\": \"{Escape(caption.Text)}\", \"start\": {caption.Start.ToString(CultureInfo.InvariantCulture)}, \"end\": {caption.End.ToString(CultureInfo.InvariantCulture)}}}");
            }

            json.Append(captions.Count > 0 ? "\n  ]\n" : "]\n");
            json.Append("}\n");
            return json.ToString();
        }

        private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    /// <summary>
    /// Kurzor myši do snímku videa: klasická šipka (bílá s tmavým obrysem
    /// a stínem) a kroužek kliku. Kreslí se do hotových pixelů (řádek 0 dole,
    /// jak je vrací <see cref="FrameImage"/>); souřadnice jsou od levého horního rohu.
    /// </summary>
    public static class ShortCursorArt
    {
        // X = obrys, W = výplň. Hrot vlevo nahoře.
        private static readonly string[] Arrow =
        {
            "X...........",
            "XX..........",
            "XWX.........",
            "XWWX........",
            "XWWWX.......",
            "XWWWWX......",
            "XWWWWWX.....",
            "XWWWWWWX....",
            "XWWWWWWWX...",
            "XWWWWWWWWX..",
            "XWWWWWWWWWX.",
            "XWWWWWWXXXXX",
            "XWWWXWWX....",
            "XWWX.XWWX...",
            "XWX..XWWX...",
            "XX....XWWX..",
            "X.....XWWX..",
            ".......XWWX.",
            ".......XXX..",
        };

        private static readonly Color32 Ink = new Color32(18, 20, 28, 255);
        private static readonly Color32 Fill = new Color32(250, 250, 252, 255);
        private static readonly Color32 Pressed = new Color32(214, 226, 240, 255);

        public static void Draw(Color32[] pixels, int width, int height, float x, float y, int scale, double sinceClick, bool down)
        {
            if (sinceClick >= 0 && sinceClick < 0.45)
            {
                Ring(pixels, width, height, x, y, sinceClick / 0.45, scale);
            }

            // Měkký stín o kus vpravo dolů — kurzor „visí" nad hrou.
            Stamp(pixels, width, height, (int)x + scale, (int)y + scale * 2, scale, shadow: true, down);
            Stamp(pixels, width, height, (int)x, (int)y, scale, shadow: false, down);
        }

        private static void Stamp(Color32[] pixels, int width, int height, int x0, int y0, int scale, bool shadow, bool down)
        {
            for (int row = 0; row < Arrow.Length; row++)
            {
                string line = Arrow[row];
                for (int col = 0; col < line.Length; col++)
                {
                    char c = line[col];
                    if (c == '.')
                    {
                        continue;
                    }

                    var color = shadow ? new Color32(0, 0, 0, 70) : c == 'X' ? Ink : down ? Pressed : Fill;
                    for (int sy = 0; sy < scale; sy++)
                    {
                        for (int sx = 0; sx < scale; sx++)
                        {
                            Blend(pixels, width, height, x0 + col * scale + sx, y0 + row * scale + sy, color);
                        }
                    }
                }
            }
        }

        private static void Ring(Color32[] pixels, int width, int height, float cx, float cy, double t, int scale)
        {
            float radius = (float)(6 * scale + 14 * scale * t);
            float thickness = scale * 1.4f;
            byte alpha = (byte)(220 * (1 - t));
            var color = new Color32(255, 255, 255, alpha);
            int r = (int)Math.Ceiling(radius + thickness);
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (Math.Abs(d - radius) <= thickness * 0.5f)
                    {
                        Blend(pixels, width, height, (int)cx + dx, (int)cy + dy, color);
                    }
                }
            }
        }

        private static void Blend(Color32[] pixels, int width, int height, int x, int y, Color32 color)
        {
            if (x < 0 || y < 0 || x >= width || y >= height)
            {
                return;
            }

            int index = (height - 1 - y) * width + x;
            var under = pixels[index];
            float a = color.a / 255f;
            pixels[index] = new Color32(
                (byte)(color.r * a + under.r * (1 - a)),
                (byte)(color.g * a + under.g * (1 - a)),
                (byte)(color.b * a + under.b * (1 - a)),
                255);
        }
    }
}
