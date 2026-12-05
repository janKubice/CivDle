#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Ui.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Zprávy (toasty) u pravého okraje pod panelem stavu světa (MonoGame
    /// <c>ToastRenderer</c>). Logika života a doznění je v <see cref="ToastFeed"/>;
    /// řádky se drží v poolu, přeskládají se jen při změně seznamu.
    /// </summary>
    public sealed class ToastsView
    {
        private readonly ToastFeed _feed;
        private readonly VisualElement _list;
        private readonly List<(VisualElement Row, VisualElement Bar, Label Text)> _rows = new List<(VisualElement, VisualElement, Label)>();
        private int _revision = -1;

        public ToastsView(VisualElement root, ToastFeed feed)
        {
            _feed = feed;
            _list = root.Q<VisualElement>("toasts");
            for (int i = 0; i < ToastFeed.MaxVisible; i++)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("civ-toast");
                var bar = new VisualElement { pickingMode = PickingMode.Ignore };
                bar.AddToClassList("civ-toast-bar");
                var text = new Label { pickingMode = PickingMode.Ignore };
                text.AddToClassList("civ-toast-text");
                row.Add(bar);
                row.Add(text);
                row.style.display = DisplayStyle.None;
                _list.Add(row);
                _rows.Add((row, bar, text));
            }
        }

        /// <summary>Výška jednoho řádku zprávy i s mezerou (34 px + 5 px, viz hud.uss).</summary>
        public const float RowHeight = 39f;

        private int _maxRows = ToastFeed.MaxVisible;

        /// <summary>
        /// Kde seznam začíná (pod panelem stavu světa), jak daleko od pravého
        /// okraje a kolik místa dolů má, než narazí na odbočky. Vejde-li se méně
        /// řádků, ukážou se jen nejnovější zprávy (aspoň jedna) — dřív plný
        /// seznam ležel přes odbočky i na 1080p.
        /// </summary>
        public void Place(float top, float right, float room)
        {
            _list.style.top = top;
            _list.style.right = right;
            int rows = float.IsNaN(room) ? ToastFeed.MaxVisible : (int)(room / RowHeight);
            rows = Math.Clamp(rows, 1, ToastFeed.MaxVisible);
            if (rows != _maxRows)
            {
                _maxRows = rows;
                _revision = -1; // překreslit řádky
            }
        }

        public void Update()
        {
            var toasts = _feed.All;
            int visible = Math.Min(_feed.VisibleCount, _maxRows);
            bool changed = _feed.Revision != _revision;
            _revision = _feed.Revision;
            for (int i = 0; i < _rows.Count; i++)
            {
                var (row, bar, text) = _rows[i];
                if (i >= visible)
                {
                    if (changed)
                    {
                        row.style.display = DisplayStyle.None;
                    }

                    continue;
                }

                var toast = toasts[i];
                if (changed)
                {
                    row.style.display = DisplayStyle.Flex;
                    text.text = toast.Text;
                    bar.style.backgroundColor = UiKit.Color(toast.Accent);
                }

                row.style.opacity = toast.Alpha;
            }
        }
    }

    /// <summary>
    /// Velké okamžiky přes obrazovku: nápis průvodce (MonoGame <c>MomentBanner</c>)
    /// a oslava milníku v pruhu (<c>CelebrationRenderer</c>). Logika časování
    /// je v <see cref="MomentBanner"/> a <see cref="Celebration"/>.
    /// </summary>
    public sealed class BannersView
    {
        private readonly MomentBanner _moment;
        private readonly Celebration _celebration;
        private readonly VisualElement _momentRoot;
        private readonly VisualElement _momentBox;
        private readonly Label _momentTitle;
        private readonly Label _momentSubtitle;
        private readonly VisualElement _celebrationRoot;
        private readonly Label _celebrationText;
        private int _momentRevision = -1;
        private int _celebrationRevision = -1;

        public BannersView(VisualElement root, MomentBanner moment, Celebration celebration)
        {
            _moment = moment;
            _celebration = celebration;
            _momentRoot = root.Q<VisualElement>("moment");
            _momentBox = root.Q<VisualElement>("moment-box");
            _momentTitle = root.Q<Label>("moment-title");
            _momentSubtitle = root.Q<Label>("moment-subtitle");
            _celebrationRoot = root.Q<VisualElement>("celebration");
            _celebrationText = root.Q<Label>("celebration-text");
            _momentRoot.style.display = DisplayStyle.None;
            _celebrationRoot.style.display = DisplayStyle.None;
        }

        public void Update(float hudHeight)
        {
            if (_moment.IsShowing)
            {
                if (_moment.Revision != _momentRevision)
                {
                    _momentRevision = _moment.Revision;
                    var accent = UiKit.Color(_moment.Accent);
                    _momentTitle.text = _moment.Title;
                    _momentTitle.style.color = accent;
                    _momentSubtitle.text = _moment.Subtitle;
                    _momentSubtitle.style.display = _moment.Subtitle.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    _momentBox.style.borderBottomColor = accent;
                    _momentRoot.style.display = DisplayStyle.Flex;
                }

                // Těsně pod lištou surovin, ne ve třetině výšky — tam leží okolí táboráku.
                _momentRoot.style.top = Mathf.Max(90f, hudHeight * 0.085f) + _moment.Rise;
                _momentRoot.style.opacity = _moment.Alpha;
            }
            else if (_momentRoot.style.display.value == DisplayStyle.Flex)
            {
                _momentRoot.style.display = DisplayStyle.None;
            }

            if (_celebration.IsPlaying)
            {
                if (_celebration.Revision != _celebrationRevision)
                {
                    _celebrationRevision = _celebration.Revision;
                    var color = UiKit.Color(_celebration.Color);
                    _celebrationText.text = _celebration.Text;
                    _celebrationText.style.color = color;
                    _celebrationRoot.style.borderTopColor = color;
                    _celebrationRoot.style.borderBottomColor = color;
                    _celebrationRoot.style.display = DisplayStyle.Flex;
                }

                _celebrationRoot.style.marginTop = _celebration.Offset;
                _celebrationRoot.style.opacity = _celebration.Alpha;
            }
            else if (_celebrationRoot.style.display.value == DisplayStyle.Flex)
            {
                _celebrationRoot.style.display = DisplayStyle.None;
            }
        }
    }

    /// <summary>
    /// Bublina u kurzoru s tím, co je na dlaždici (MonoGame <c>HoverTooltip</c>
    /// + <c>DrawTileTooltip</c>). Obsah skládá <see cref="TileHover"/>; bublina se
    /// drží v okně — u pravého a dolního okraje se překlopí na druhou stranu kurzoru.
    /// </summary>
    public sealed class HoverView
    {
        private const float CursorGap = 18f;

        private readonly VisualElement _root;
        private readonly Label _title;
        private readonly Label _body;
        private int _tileX = int.MinValue;
        private int _tileY = int.MinValue;

        public HoverView(VisualElement root)
        {
            _root = root.Q<VisualElement>("hover");
            _title = root.Q<Label>("hover-title");
            _body = root.Q<Label>("hover-body");
            Hide();
        }

        /// <summary>Ukáže bublinu u kurzoru (souřadnice v pixelech HUD).</summary>
        public void Show(int tileX, int tileY, TileHoverInfo info, Vector2 cursor, Vector2 hudSize)
        {
            if (tileX != _tileX || tileY != _tileY || _root.style.display.value == DisplayStyle.None)
            {
                _tileX = tileX;
                _tileY = tileY;
                _title.text = info.Title;
                _title.style.color = info.Accent is { } accent ? UiKit.Color(accent) : new StyleColor(StyleKeyword.Null);
                _body.text = info.Body ?? string.Empty;
                _body.style.display = string.IsNullOrEmpty(info.Body) ? DisplayStyle.None : DisplayStyle.Flex;
                _root.style.display = DisplayStyle.Flex;
            }

            float width = _root.layout.width;
            float height = _root.layout.height;
            float x = cursor.x + CursorGap;
            float y = cursor.y + CursorGap;
            if (!float.IsNaN(width) && x + width > hudSize.x)
            {
                x = Mathf.Max(0f, cursor.x - CursorGap - width);
            }

            if (!float.IsNaN(height) && y + height > hudSize.y)
            {
                y = Mathf.Max(0f, cursor.y - CursorGap - height);
            }

            _root.style.left = x;
            _root.style.top = y;
        }

        public void Hide()
        {
            if (_root.style.display.value != DisplayStyle.None)
            {
                _root.style.display = DisplayStyle.None;
            }
        }
    }
}
