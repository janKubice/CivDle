#nullable enable
using System;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Input;
using CivDle.Logic.Ui;
using CivDle.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Časosběr (převod MonoGame <c>TimelapseScreen</c>): přehrávka celého
    /// růstu města od první chalupy po metropoli nad skutečným terénem.
    /// Hráč staví hodiny a pak Vzestupem všechno smaže — zůstane mu číslo
    /// v bilanci, ale ne <b>obraz</b> toho, co postavil. Tohle je ten obraz.
    ///
    /// <para>Na konci se chvíli počká a jede se znovu — hotové město si
    /// zaslouží, aby na něj šlo koukat. Čte hotové snímky, nic nepočítá ani
    /// nemění; kreslí <see cref="TimelapseView"/>.</para>
    /// </summary>
    public sealed class TimelapseScreen : UiScreen
    {
        /// <summary>Kolik snímků za sekundu se přehrává.</summary>
        private const float FramesPerSecond = 12f;

        /// <summary>Jak dlouho se drží poslední snímek, než se přehrávka zopakuje.</summary>
        private const float HoldSeconds = 1.8f;

        private readonly CityHistory _history;
        private readonly Action? _saveToCollection;
        private readonly TimelapseView _view;
        private readonly Label _caption;
        private readonly VisualElement _progressFill;
        private readonly VisualElement _buttons;
        private float _position;
        private float _holdTimer;
        private bool _playing = true;
        private bool _saved;

        /// <param name="content">Obsah světa, ve kterém kronika vznikla (biomy, barva silnic).</param>
        /// <param name="terrain">Terén světa (ze seedu).</param>
        /// <param name="seed">Seed světa.</param>
        /// <param name="saveToCollection">Uloží časosběr do sbírky v menu; <c>null</c> u už uloženého.</param>
        public TimelapseScreen(UiContext ui, GameContent content, CityHistory history, ITerrain terrain, long seed, Action? saveToCollection = null)
            : base(ui, "Blank")
        {
            _history = history;
            _saveToCollection = saveToCollection;
            var canvas = Q<VisualElement>("canvas");
            _view = new TimelapseView(content, history, terrain, seed);
            canvas.Add(_view);

            // Ztmavené pruhy nahoře a dole, ať popisky neplavou v pixelech mapy.
            var top = Band(canvas, top: true, 88f);
            var title = UiKit.Label(ui.Loc["timelapse.title"], "civ-line");
            title.AddToClassList("civ-line-center");
            title.style.color = UiKit.Color(UiPalette.TextBright);
            top.Add(title);
            _caption = UiKit.Label(string.Empty, "civ-line");
            _caption.AddToClassList("civ-line-center");
            _caption.style.color = (Color)new Color32(211, 211, 211, 255);
            top.Add(_caption);
            var hint = UiKit.Label(ui.Loc["timelapse.controls"], "civ-line");
            hint.AddToClassList("civ-line-center");
            hint.style.color = UiKit.Color(UiPalette.TextDim);
            top.Add(hint);

            var bottom = Band(canvas, top: false, 96f);
            if (history.Count == 0)
            {
                // Prázdná kronika není chyba — na začátku hry ještě není co přehrávat.
                var empty = UiKit.Label(ui.Loc["timelapse.empty"], "civ-line");
                empty.AddToClassList("civ-line-center");
                empty.style.color = UiKit.Color(UiPalette.TextDim);
                bottom.Add(empty);
            }

            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.height = 4f;
            bar.style.width = Length.Percent(80);
            bar.style.alignSelf = Align.Center;
            bar.style.backgroundColor = (Color)new Color32(60, 66, 74, 255);
            _progressFill = new VisualElement { pickingMode = PickingMode.Ignore };
            _progressFill.style.height = 4f;
            _progressFill.style.backgroundColor = UiKit.Color(UiPalette.TextBright);
            bar.Add(_progressFill);
            bottom.Add(bar);

            _buttons = new VisualElement();
            _buttons.AddToClassList("civ-dialog-buttons");
            _buttons.style.marginTop = 10f;
            bottom.Add(_buttons);
            BuildButtons();
            ShowPosition();
        }

        public override bool IsOverlay => false;

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            BuildButtons();
            ShowPosition();
        }

        public override void Update(float deltaTime)
        {
            if (Ui.Keyboard.WasPressed(GameKey.Space))
            {
                _playing = !_playing;
            }

            _view.Pan(Ui.Keyboard, deltaTime);
            if (_history.Count == 0 || !_playing)
            {
                return;
            }

            if (_position >= _history.Count - 1)
            {
                _holdTimer += deltaTime;
                if (_holdTimer >= HoldSeconds)
                {
                    _holdTimer = 0f;
                    _position = 0f;
                }
            }
            else
            {
                _position = Math.Min(_history.Count - 1, _position + deltaTime * FramesPerSecond);
            }

            ShowPosition();
        }

        public override void Dispose()
        {
            base.Dispose();
            _view.Dispose();
        }

        /// <summary>Skočí na snímek (testy, snímky obrazovky).</summary>
        internal void Seek(int frame)
        {
            _position = Math.Max(0, Math.Min(_history.Count - 1, frame));
            ShowPosition();
        }

        private void ShowPosition()
        {
            if (_history.Count == 0)
            {
                _caption.text = string.Empty;
                return;
            }

            int frame = Math.Max(0, Math.Min(_history.Count - 1, (int)_position));
            _view.ShowFrame(frame);
            var at = _history.FrameAt(frame);
            _caption.text = Ui.Loc.Format("timelapse.caption", DurationFormat.Human(at.Seconds), Numbers.Format(at.Population), at.Buildings);
            float progress = _history.Count > 1 ? _position / (_history.Count - 1) : 1f;
            _progressFill.style.width = Length.Percent(progress * 100f);
        }

        private void BuildButtons()
        {
            var loc = Ui.Loc;
            _buttons.Clear();
            _buttons.Add(UiKit.SmallButton(loc["timelapse.toggle"], () => _playing = !_playing));
            _buttons.Add(UiKit.SmallButton(loc["timelapse.restart"], () =>
            {
                _position = 0f;
                _holdTimer = 0f;
                _playing = true;
                ShowPosition();
            }));

            if (_saveToCollection != null && _history.Count > 1)
            {
                _buttons.Add(UiKit.SmallButton(loc[_saved ? "timelapse.savedNow" : "timelapse.save"], () =>
                {
                    if (_saved)
                    {
                        return; // dvojklik nemá vyrábět dva stejné soubory
                    }

                    _saveToCollection();
                    _saved = true;
                    BuildButtons();
                }));
            }

            _buttons.Add(UiKit.SmallButton(loc["panel.close"], Close));
        }

        private static VisualElement Band(VisualElement canvas, bool top, float height)
        {
            var band = new VisualElement();
            band.style.position = Position.Absolute;
            band.style.left = 0;
            band.style.right = 0;
            if (top)
            {
                band.style.top = 0;
                band.style.paddingTop = 12f;
            }
            else
            {
                band.style.bottom = 0;
                band.style.paddingBottom = 16f;
                band.style.justifyContent = Justify.FlexEnd;
            }

            band.style.minHeight = height;
            band.style.backgroundColor = new Color(0f, 0f, 0f, 0.7f);
            canvas.Add(band);
            return band;
        }
    }
}
