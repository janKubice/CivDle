#nullable enable
using System;
using System.IO;
using CivDle.Core.Content;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using CivDle.UI.Capture;
using CivDle.World;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Render natočené jízdy kamery do sekvence PNG (převod MonoGame
    /// <c>VideoRender</c>): mimo reálný čas, v plném rozlišení a bez LOD.
    /// Video by se v reálném čase nahrát nedalo — jeden 4K snímek bez LOD trvá
    /// déle než šestnáct milisekund — proto se nahrává jen pohyb kamery
    /// (<see cref="CameraTake"/>) a scéna se renderuje po snímcích.
    ///
    /// <para><b>Nad kopií světa.</b> Simulace se posouvá pevným krokem podle
    /// pořadí snímku (<see cref="VideoTiming"/>); kdyby to byla hráčova hra,
    /// render by mu ji posunul o délku videa. Kopie (přes save — tutéž cestou,
    /// kterou jde „Pokračovat") má vlastní, schovaný svět ve scéně.</para>
    ///
    /// <para>Hra nekóduje video (přibalit kodek = balast): skončí sekvencí
    /// <c>frame-000123.png</c> a příkazem pro ffmpeg.</para>
    /// </summary>
    public sealed class VideoRender : IFrameJob
    {
        private readonly GameScene _scene;
        private readonly Simulation _simulation;
        private readonly CameraTake _take;
        private readonly ShareCardOptions _options;
        private readonly WorldPresenter _world;
        private readonly RenderTexture _target;
        private readonly Camera2D _camera = new Camera2D();
        private readonly int _sourceViewportHeight;
        private bool _disposed;

        /// <param name="sourceViewportHeight">Výška okna, ve kterém se jízda natáčela (zoom snímku se přepočte).</param>
        public VideoRender(GameScene scene, Simulation copy, CameraTake take, ShareCardOptions options, string directory, int sourceViewportHeight)
        {
            _scene = scene;
            _simulation = copy;
            _take = take;
            _options = options;
            _sourceViewportHeight = sourceViewportHeight;
            Directory = directory;
            TotalFrames = VideoTiming.FrameCount(take.Duration);
            System.IO.Directory.CreateDirectory(directory);
            _world = scene.CreateOffscreenWorld(copy);
            _target = FrameImage.NewTarget(options.Width, options.Height);
        }

        public string Directory { get; }

        public int TotalFrames { get; }

        public int DoneFrames { get; private set; }

        public bool WasCancelled { get; private set; }

        public double Progress => TotalFrames <= 0 ? 1.0 : Math.Max(0.0, Math.Min(1.0, DoneFrames / (double)TotalFrames));

        public bool IsDone => WasCancelled || DoneFrames >= TotalFrames;

        public string FfmpegCommand => VideoTiming.FfmpegCommand(Directory);

        public void Cancel() => WasCancelled = true;

        /// <summary>
        /// Kopie světa přes save — jediná cesta k nezávislému světu, a tatáž,
        /// kterou prochází „Pokračovat", takže se testuje sama sebou.
        /// </summary>
        public static Simulation Copy(Simulation simulation, SaveMetadata metadata)
        {
            var serializer = new SaveGameSerializer();
            using var stream = new MemoryStream();
            serializer.Write(stream, simulation, metadata);
            stream.Position = 0;
            return serializer.Read(stream, simulation.Content).Simulation;
        }

        public bool RenderNextFrame()
        {
            if (IsDone)
            {
                return false;
            }

            // Simulace jde pevným krokem podle pořadí snímku, ne podle uplynulého
            // času — jinak by video běželo podle výkonu počítače.
            int ticks = VideoTiming.TicksBeforeFrame(DoneFrames);
            for (int i = 0; i < ticks; i++)
            {
                _simulation.Tick();
            }

            var key = _take.Sample(VideoTiming.TimeOfFrame(DoneFrames));
            _camera.SetViewport(_options.Width, _options.Height);
            _camera.Position = key.Position;
            _camera.SetCaptureZoom(_options.ZoomFor(key.Zoom, _sourceViewportHeight));

            // Ve videu se rozostřuje mírněji než na fotce: silné rozostření při
            // pohybu tahá oko pryč od toho, na co se má dívat.
            using (DetailLevel.FullDetail())
            {
                _scene.RenderOther(_world, _simulation, _camera, _target,
                    _options.TiltShift ? TiltShiftOptions.Gentle : null, 1f / VideoTiming.Fps);
            }
            var pixels = FrameImage.Read(_target);
            FrameImage.SavePng(pixels, _options.Width, _options.Height, Path.Combine(Directory, $"frame-{DoneFrames:D6}.png"));
            DoneFrames++;
            return true;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _world.Dispose();
            FrameImage.Release(_target);
        }
    }
}
