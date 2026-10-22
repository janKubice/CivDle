#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using CivDle.UI.Capture;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Obrázky z UI (stránka kroniky): prvek se položí do panelu kresleného do
    /// textury (<see cref="OffscreenPanel"/>), po dvou snímcích se textura
    /// přečte a uloží jako PNG. Úlohy jdou po jedné; posouvá je
    /// <see cref="FramePump"/> na objektu UI, takže exportér nepotřebuje
    /// korutinu ani scénu.
    /// </summary>
    public sealed class PanelImageExporter : IImageExporter
    {
        /// <summary>Po kolika snímcích je panel v textuře nakreslený.</summary>
        private const int FramesToDraw = 2;

        private readonly UiHost _host;
        private readonly Queue<Job> _queue = new Queue<Job>();
        private Job? _current;

        public PanelImageExporter(UiHost host)
        {
            _host = host;
            host.Pump.Tick += Update;
        }

        /// <summary>Čeká nebo se kreslí nějaký obrázek? (testy)</summary>
        public bool IsBusy => _current != null || _queue.Count > 0;

        public void Export(VisualElement page, int width, int height, string path, Action<string?, Exception?> done) =>
            _queue.Enqueue(new Job(page, width, height, path, done));

        /// <summary>Posune rozdělanou úlohu o snímek.</summary>
        public void Update()
        {
            if (_current == null)
            {
                if (_queue.Count == 0)
                {
                    return;
                }

                _current = _queue.Dequeue();
                _current.Start(_host);
                return;
            }

            if (++_current.Frames < FramesToDraw)
            {
                return;
            }

            var job = _current;
            _current = null;
            job.Finish();
        }

        private sealed class Job
        {
            private readonly VisualElement _page;
            private readonly int _width;
            private readonly int _height;
            private readonly string _path;
            private readonly Action<string?, Exception?> _done;
            private RenderTexture? _target;
            private OffscreenPanel? _panel;

            public Job(VisualElement page, int width, int height, string path, Action<string?, Exception?> done)
            {
                _page = page;
                _width = width;
                _height = height;
                _path = path;
                _done = done;
            }

            public int Frames { get; set; }

            public void Start(UiHost host)
            {
                _target = FrameImage.NewTarget(_width, _height, depth: false);
                _panel = host.CreateOffscreen(_target, 1f);
                _panel.Root.Add(_page);
            }

            public void Finish()
            {
                string? path = null;
                Exception? failure = null;
                try
                {
                    // Panel kreslí s předvynásobenou alfou; stránka je neprůhledná, takže se nic neskládá.
                    var pixels = FrameImage.Read(_target!);
                    path = FrameImage.SavePng(pixels, _width, _height, _path);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    failure = error;
                }
                finally
                {
                    _page.RemoveFromHierarchy();
                    _panel?.Dispose();
                    FrameImage.Release(_target);
                }

                _done(path, failure);
            }
        }
    }
}
