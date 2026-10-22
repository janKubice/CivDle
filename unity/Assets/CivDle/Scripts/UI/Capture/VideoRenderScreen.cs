#nullable enable
using System;
using System.Diagnostics;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Capture
{
    /// <summary>
    /// Práce po snímcích, kterou obrazovka průběhu posouvá (render videa).
    /// Rozhraní, aby UI nemuselo znát scénu, která snímky kreslí.
    /// </summary>
    public interface IFrameJob : IDisposable
    {
        int DoneFrames { get; }

        int TotalFrames { get; }

        double Progress { get; }

        bool IsDone { get; }

        bool WasCancelled { get; }

        /// <summary>Kam se snímky ukládají.</summary>
        string Directory { get; }

        /// <summary>Příkaz, kterým se ze sekvence složí video.</summary>
        string FfmpegCommand { get; }

        /// <summary>Vykreslí a uloží další snímek; <c>false</c>, když už není co.</summary>
        bool RenderNextFrame();

        void Cancel();
    }

    /// <summary>
    /// Průběh renderu videa (převod MonoGame <c>VideoRenderScreen</c>): pruh,
    /// počítadlo snímků a tlačítko přerušit. Snímky se renderují v rozpočtu
    /// času za snímek hry, aby okno zůstalo živé; každý snímek bez LOD trvá
    /// déle, než by video běželo, proto se nahrává jen jízda kamery.
    /// </summary>
    public sealed class VideoRenderScreen : DialogScreen
    {
        /// <summary>Kolik milisekund za snímek hry smí render zabrat (aspoň jeden snímek videa vždy).</summary>
        private const double MillisPerFrame = 8.0;

        private readonly IFrameJob _job;
        private readonly Action<IFrameJob> _finished;
        private readonly Stopwatch _clock = new Stopwatch();
        private Label? _status;
        private VisualElement? _bar;
        private bool _done;

        /// <param name="finished">Zavolá se po posledním snímku (nebo přerušení) — volající ohlásí, kde video je.</param>
        public VideoRenderScreen(UiContext ui, IFrameJob job, Action<IFrameJob> finished)
            : base(ui, 520f)
        {
            _job = job;
            _finished = finished;
            Rebuild();
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (_done)
            {
                return;
            }

            _clock.Restart();
            do
            {
                _job.RenderNextFrame();
            }
            while (!_job.IsDone && _clock.Elapsed.TotalMilliseconds < MillisPerFrame);

            Refresh();
            if (!_job.IsDone)
            {
                return;
            }

            _done = true;
            _finished(_job);
            _job.Dispose();
            Close();
        }

        /// <summary>Escape přeruší render (co je hotové, zůstane na disku).</summary>
        public override bool HandleEscape()
        {
            _job.Cancel();
            return true;
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["video.rendering"]);
            _status = Line(Body, string.Empty, UiPalette.TextBright, center: true);
            var holder = new VisualElement();
            holder.style.alignItems = Align.Center;
            Body.Add(holder);
            _bar = ProgressBar(0, 440f);
            holder.Add(_bar);
            AddButton(loc["video.cancel"], _job.Cancel);
            Refresh();
        }

        private void Refresh()
        {
            if (_status != null)
            {
                _status.text = Ui.Loc.Format("video.progress", _job.DoneFrames, _job.TotalFrames, (int)(_job.Progress * 100));
            }

            if (_bar?.parent is { } holder)
            {
                int index = holder.IndexOf(_bar);
                _bar.RemoveFromHierarchy();
                _bar = ProgressBar(_job.Progress, 440f);
                holder.Insert(index, _bar);
            }
        }
    }
}
