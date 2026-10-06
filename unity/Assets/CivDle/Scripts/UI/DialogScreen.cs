#nullable enable
using System;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI
{
    /// <summary>
    /// Panel nad hrou ze společné šablony <c>Dialog.uxml</c> — ztmavená hra,
    /// nadpis, obsah, řada tlačítek. Obdoba MonoGame overlayů nad
    /// <c>GameplayScreen</c> (Vzestup, výzkum, úkoly, detail budovy…).
    ///
    /// <para>Potomek staví obsah v <see cref="Build"/>; obrazovka se po akci
    /// (koupě, výzkum) přestaví celá jako v MonoGame — panely jsou malé a
    /// přestavba je nejjednodušší cesta, jak mít všechna čísla aktuální.
    /// Posunutí seznamů se při tom drží (<see cref="RememberScroll"/>).</para>
    /// </summary>
    public abstract class DialogScreen : UiScreen
    {
        private readonly System.Collections.Generic.Dictionary<string, ScrollView> _scrolls =
            new System.Collections.Generic.Dictionary<string, ScrollView>();

        private readonly System.Collections.Generic.Dictionary<string, UnityEngine.Vector2> _scrollOffsets =
            new System.Collections.Generic.Dictionary<string, UnityEngine.Vector2>();

        protected DialogScreen(UiContext ui, float width)
            : base(ui, "Dialog")
        {
            Dialog = Q<VisualElement>("dialog");
            Dialog.style.width = width;
            TitleLabel = Q<Label>("title");
            SubtitleLabel = Q<Label>("subtitle");
            Body = Q<VisualElement>("body");
            Buttons = Q<VisualElement>("buttons");
            SubtitleLabel.style.display = DisplayStyle.None;
        }

        /// <summary>Tmavý panel uprostřed.</summary>
        protected VisualElement Dialog { get; }

        protected Label TitleLabel { get; }

        protected Label SubtitleLabel { get; }

        /// <summary>Obsah panelu.</summary>
        protected VisualElement Body { get; }

        /// <summary>Řada tlačítek dole.</summary>
        protected VisualElement Buttons { get; }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Rebuild();
        }

        /// <summary>Postaví obsah znovu (po akci, změně jazyka).</summary>
        protected void Rebuild()
        {
            foreach (var pair in _scrolls)
            {
                _scrollOffsets[pair.Key] = pair.Value.scrollOffset;
            }

            Body.Clear();
            Buttons.Clear();
            _scrolls.Clear();
            Ui.Tooltips.HideAll();
            Build();
        }

        /// <summary>Obsah panelu (volá konstruktor potomka a <see cref="Rebuild"/>).</summary>
        protected abstract void Build();

        /// <summary>Nadpis a volitelný podtitul.</summary>
        protected void SetTitle(string title, string? subtitle = null)
        {
            TitleLabel.text = title;
            SubtitleLabel.text = subtitle ?? string.Empty;
            SubtitleLabel.style.display = string.IsNullOrEmpty(subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Řádek textu z logiky (barva z řádku).</summary>
        protected Label Line(VisualElement parent, HudLine line, bool center = false)
        {
            var label = UiKit.Label(line.Text, "civ-line");
            label.style.color = UiKit.Color(line.Color);
            if (center)
            {
                label.AddToClassList("civ-line-center");
            }

            parent.Add(label);
            return label;
        }

        /// <summary>Řádek textu s barvou z palety.</summary>
        protected Label Line(VisualElement parent, string text, Logic.Primitives.Rgba color, bool center = false) =>
            Line(parent, new HudLine(text, color), center);

        /// <summary>
        /// Posuvný seznam; jeho posunutí přežije přestavbu obrazovky — bez toho
        /// skočil seznam po každé koupi na začátek a hráč hledal, kde byl.
        /// </summary>
        protected ScrollView RememberScroll(float height, string key = "list")
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("civ-scroll-list");
            scroll.style.maxHeight = height;
            _scrolls[key] = scroll;
            _scrollOffsets.TryGetValue(key, out var offset);
            if (offset != UnityEngine.Vector2.zero)
            {
                // Jednou, až má seznam rozměry — pak už posouvá hráč.
                EventCallback<GeometryChangedEvent>? restore = null;
                restore = _ =>
                {
                    scroll.UnregisterCallback(restore);
                    scroll.scrollOffset = offset;
                };
                scroll.RegisterCallback(restore);
            }

            return scroll;
        }

        /// <summary>Tlačítko do řady dole.</summary>
        protected Button AddButton(string text, Action onClick, string? tooltip = null)
        {
            var button = UiKit.SmallButton(text, onClick, tooltip, Ui.Tooltips);
            Buttons.Add(button);
            return button;
        }

        /// <summary>Ukazatel pokroku (pruh) s podílem 0–1.</summary>
        protected static VisualElement ProgressBar(double fraction, float width, bool tall = true)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("civ-bar");
            if (tall)
            {
                bar.AddToClassList("civ-bar-tall");
            }

            bar.style.width = width;
            bar.style.alignSelf = Align.Center;
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("civ-bar-fill");
            fill.style.width = Length.Percent((float)(Math.Max(0, Math.Min(1, fraction)) * 100.0));
            fill.style.backgroundColor = UiKit.Color(UiPalette.Accent);
            bar.Add(fill);
            return bar;
        }
    }
}
