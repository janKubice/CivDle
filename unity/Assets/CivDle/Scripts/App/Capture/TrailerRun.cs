#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CivDle.Art.Capture;
using CivDle.Core.Save;
using CivDle.Logic.Capture;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Záběry do traileru (<c>--trailer složka [--nahled]</c>, převod MonoGame
    /// <c>TrailerDirector</c>): přehlídka spritů a přelety nad ukázkovými
    /// městečky jako sekvence PNG se 60 fps a příkazem pro ffmpeg. Renderuje
    /// se po snímcích mimo reálný čas, simulace jde pevným krokem
    /// (<see cref="VideoTiming"/>) — náhled stejným tempem, jen ukládá každý
    /// druhý snímek v polovičním rozlišení.
    ///
    /// <para>Co je na snímku, kreslí jádro (<see cref="TrailerCanvas"/>,
    /// <see cref="SpriteParade"/>, <see cref="CityShowcase"/>); engine dodá
    /// písmo (nápisy jednou vykreslené panelem UI, <see cref="PanelTextStamps"/>)
    /// a svět městečka (schovaný druhý svět, <see cref="GameScene.RenderOther"/>).</para>
    /// </summary>
    public static class TrailerRun
    {
        /// <summary>Natočí všechny záběry; <paramref name="finished"/> dostane návratový kód.</summary>
        public static IEnumerator Run(GameServices services, string directory, TrailerPreset preset, Action<int> finished)
        {
            services.CaptureMode = true;
            var content = services.Content;
            var stamps = new PanelTextStamps();
            var texts = new List<string>(SpriteParade.Texts) { TrailerPreset.CityCaption };
            if (services.Ui != null)
            {
                yield return stamps.Prepare(services.Ui, texts);
            }

            // Hostitelská scéna: první městečko (v pauze — simulaci posouvá snímek, ne hra).
            var first = ShowcaseTown.Build(content, TrailerPreset.CitySeeds[0]);
            var metadata = new SaveMetadata(first.Simulation.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id, DateTime.UtcNow);
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, new GameLaunch(first.Simulation, metadata, "trailer"), found => scene = found);
            if (scene == null)
            {
                Debug.LogError("CivDle: trailer — scéna se nenačetla.");
                finished(1);
                yield break;
            }

            if (!scene.Speed.IsPaused)
            {
                scene.Speed.TogglePause();
            }

            services.UiContext?.Screens.Clear();
            var canvas = new TrailerCanvas(preset.Width, preset.Height);
            Debug.Log($"CivDle: trailer {preset.Width}×{preset.Height}, {VideoTiming.Fps / preset.FrameStep} fps");

            var parade = new SpriteParade(services.Sprites, content);
            string paradeDirectory = Path.Combine(directory, parade.Name);
            int saved = 0;
            for (int frame = 0; frame < parade.FrameCount; frame++)
            {
                parade.DrawFrame(frame, canvas, stamps);
                saved += Save(canvas, paradeDirectory, frame, preset) ? 1 : 0;
                if (frame % 30 == 0)
                {
                    yield return null; // okno ať žije
                }
            }

            Debug.Log($"CivDle: záběr {paradeDirectory} ({saved} snímků)");

            int cities = Math.Min(preset.Cities, TrailerPreset.CitySeeds.Count);
            var target = FrameImage.NewTarget(preset.Width, preset.Height);
            try
            {
                for (int i = 0; i < cities; i++)
                {
                    var town = i == 0 ? first : ShowcaseTown.Build(content, TrailerPreset.CitySeeds[i]);

                    // Titulek nese jen první město; na dalších by přebíjel to, na co se divák dívá.
                    var shot = new CityShowcase(i + 2, town.Center, i == 0 ? TrailerPreset.CityCaption : null);
                    string shotDirectory = Path.Combine(directory, shot.Name);
                    var world = scene.CreateOffscreenWorld(town.Simulation);
                    var camera = new Camera2D();
                    int shotSaved = 0;
                    try
                    {
                        for (int frame = 0; frame < shot.FrameCount; frame++)
                        {
                            int ticks = VideoTiming.TicksBeforeFrame(frame);
                            for (int t = 0; t < ticks; t++)
                            {
                                town.Simulation.Tick();
                            }

                            var (position, zoom) = shot.CameraAt(frame);
                            camera.SetViewport(preset.Width, preset.Height);
                            camera.Position = position;
                            camera.SetCaptureZoom(zoom * canvas.Scale);

                            // Bez plného detailu by renderer při oddálení přepnul na LOD a z městečka by byly čtverečky.
                            using (DetailLevel.FullDetail())
                            {
                                scene.RenderOther(world, town.Simulation, camera, target, tiltShift: null, 1f / VideoTiming.Fps);
                            }

                            canvas.CopyFrom(ToRgba(FrameImage.Read(target), preset.Width, preset.Height));
                            shot.DrawOverlay(frame, canvas, stamps);
                            shotSaved += Save(canvas, shotDirectory, frame, preset) ? 1 : 0;
                            if (frame % 10 == 0)
                            {
                                yield return null;
                            }
                        }
                    }
                    finally
                    {
                        world.Dispose();
                    }

                    Debug.Log($"CivDle: záběr {shotDirectory} ({shotSaved} snímků)");
                }
            }
            finally
            {
                FrameImage.Release(target);
            }

            Debug.Log("CivDle: sekvence jsou hotové. Video z nich uděláš takhle:\n  "
                + VideoTiming.FfmpegCommand(paradeDirectory));
            finished(0);
        }

        /// <summary>Uloží snímek, je-li na řadě (náhled ukládá jen každý n-tý).</summary>
        private static bool Save(TrailerCanvas canvas, string directory, int frame, TrailerPreset preset)
        {
            if (frame % preset.FrameStep != 0)
            {
                return false;
            }

            var pixels = canvas.Pixels;
            var image = new Color32[pixels.Length];
            for (int y = 0; y < canvas.Height; y++)
            {
                int from = y * canvas.Width;
                int to = (canvas.Height - 1 - y) * canvas.Width; // Unity má řádek 0 dole
                for (int x = 0; x < canvas.Width; x++)
                {
                    var pixel = pixels[from + x];
                    image[to + x] = new Color32(pixel.R, pixel.G, pixel.B, 255);
                }
            }

            FrameImage.SavePng(image, canvas.Width, canvas.Height, Path.Combine(directory, $"frame-{frame / preset.FrameStep:D6}.png"));
            return true;
        }

        /// <summary>Pixely render textury (řádek 0 dole) jako obraz plátna (řádek 0 nahoře).</summary>
        internal static Rgba[] ToRgba(Color32[] pixels, int width, int height)
        {
            var image = new Rgba[pixels.Length];
            for (int y = 0; y < height; y++)
            {
                int from = (height - 1 - y) * width;
                int to = y * width;
                for (int x = 0; x < width; x++)
                {
                    var pixel = pixels[from + x];
                    image[to + x] = new Rgba(pixel.r, pixel.g, pixel.b, pixel.a);
                }
            }

            return image;
        }
    }

    /// <summary>
    /// Nápisy traileru vykreslené jednou panelem UI do textury (písmo hry,
    /// bílé, předvynásobená alfa) a oříznuté na rozměr nápisu. Plátno je pak
    /// zmenšuje a barví bez enginu.
    /// </summary>
    public sealed class PanelTextStamps : ITextStamps
    {
        /// <summary>Velikost písma, ve které se nápisy kreslí (plátno je jen zmenšuje).</summary>
        public const float ReferencePixels = 96f;

        private const int RowHeight = 140;
        private const int TargetWidth = 2048;

        private readonly Dictionary<string, TextStamp> _stamps = new Dictionary<string, TextStamp>();

        public TextStamp? Get(string text) => _stamps.TryGetValue(text, out var stamp) ? stamp : null;

        /// <summary>Vykreslí nápisy pod sebe do jedné textury (jeden průchod panelu) a rozřeže je.</summary>
        public IEnumerator Prepare(UiHost host, IReadOnlyList<string> texts)
        {
            int height = RowHeight * Math.Max(1, texts.Count);
            var target = FrameImage.NewTarget(TargetWidth, height, depth: false);
            var panel = host.CreateOffscreen(target, 1f);
            var labels = new List<Label>();
            try
            {
                for (int i = 0; i < texts.Count; i++)
                {
                    var label = new Label(texts[i]) { pickingMode = PickingMode.Ignore };
                    label.style.position = Position.Absolute;
                    label.style.left = 0;
                    label.style.top = i * RowHeight;
                    label.style.fontSize = ReferencePixels;
                    label.style.color = Color.white;
                    label.style.marginLeft = label.style.marginRight = 0;
                    label.style.paddingLeft = label.style.paddingRight = 0;
                    label.style.paddingTop = label.style.paddingBottom = 0;
                    label.style.whiteSpace = WhiteSpace.Pre; // mezery v nápisech jsou rozvržení
                    panel.Root.Add(label);
                    labels.Add(label);
                }

                yield return null;
                yield return null;
                var pixels = FrameImage.Read(target);
                for (int i = 0; i < texts.Count; i++)
                {
                    var rect = labels[i].layout;
                    int width = Mathf.Clamp(Mathf.CeilToInt(rect.width), 1, TargetWidth);
                    int rows = Mathf.Clamp(Mathf.CeilToInt(rect.height), 1, RowHeight);
                    var stamp = new Rgba[width * rows];
                    for (int y = 0; y < rows; y++)
                    {
                        int sourceRow = height - 1 - (i * RowHeight + y); // textura má řádek 0 dole
                        for (int x = 0; x < width; x++)
                        {
                            var pixel = pixels[sourceRow * TargetWidth + x];
                            stamp[y * width + x] = new Rgba(pixel.r, pixel.g, pixel.b, pixel.a);
                        }
                    }

                    _stamps[texts[i]] = new TextStamp(width, rows, stamp, ReferencePixels);
                }
            }
            finally
            {
                panel.Dispose();
                FrameImage.Release(target);
            }
        }
    }
}
