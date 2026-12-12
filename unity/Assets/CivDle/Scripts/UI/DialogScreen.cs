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
            UiKit.StyleScrollers(Root);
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

        /// <summary>Bílá (výchozí barva textu Myry) — tam, kde ji MonoGame předloha nechala.</summary>
        protected static readonly Logic.Primitives.Rgba White = new Logic.Primitives.Rgba(255, 255, 255);

        /// <summary>Světle šedá vysvětlivek (MonoGame <c>Color.LightGray</c>).</summary>
        protected static readonly Logic.Primitives.Rgba LightGray = new Logic.Primitives.Rgba(211, 211, 211);

        /// <summary>
        /// Malé tlačítko do řady nebo karty; zhasnuté tlačítko říká „teď ne"
        /// beze slov (nemáš na to, už je hotovo).
        /// </summary>
        protected Button SmallButton(VisualElement parent, string text, Action onClick, bool enabled = true, string? tooltip = null)
        {
            var button = UiKit.SmallButton(text, onClick, tooltip, Ui.Tooltips);
            button.SetEnabled(enabled);
            parent.Add(button);
            return button;
        }

        /// <summary>
        /// Čip přepínače (stupeň, zaměření, kategorie): zapnutý má zelené
        /// pozadí a bílý text. Stav musí být poznat POZADÍM, ne jen textem —
        /// v MonoGame obě větve kdysi vracely tutéž barvu a zapnuté nešlo poznat.
        /// </summary>
        /// <param name="idle">Pozadí vypnutého čipu (výchozí panel; zamčený třeba hluboký panel).</param>
        /// <param name="idleText">Text vypnutého čipu (výchozí běžný text).</param>
        protected Button Chip(
            VisualElement parent, string text, bool active, Action onClick, float width,
            Logic.Primitives.Rgba? idle = null, Logic.Primitives.Rgba? idleText = null)
        {
            var button = UiKit.SmallButton(text, onClick);
            button.style.width = width;
            button.style.height = 32f;
            button.style.marginRight = 6f;
            button.style.marginBottom = 5f;
            button.style.backgroundColor = UiKit.Color(active ? UiPalette.PanelGood : idle ?? UiPalette.Panel);
            button.style.color = UiKit.Color(active ? White : idleText ?? UiPalette.Text);
            parent.Add(button);
            return button;
        }

        /// <summary>Řada čipů, která se zalomí, když se nevejde.</summary>
        protected static VisualElement ChipRow(VisualElement parent)
        {
            var row = Row(parent);
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        /// <summary>
        /// Volba „kolik úrovní jedním kliknutím" (×1, ×10, ×100, max) —
        /// stromy Vzestupu a Odkazu mají upgrady až o padesáti úrovních.
        /// Výběr přestaví obrazovku.
        /// </summary>
        protected VisualElement BatchPicker(Logic.Ui.Screens.PurchaseBatch batch)
        {
            var loc = Ui.Loc;
            var row = new VisualElement();
            row.AddToClassList("civ-picker");
            row.Add(UiKit.Label(loc["prestige.batch"]));
            foreach (int size in Logic.Ui.Screens.PurchaseBatch.Sizes)
            {
                int captured = size;
                var button = UiKit.SmallButton(Logic.Ui.Screens.PurchaseBatch.SizeLabel(loc, size), () =>
                {
                    batch.Size = captured;
                    Rebuild();
                });
                button.EnableInClassList("civ-selected", size == batch.Size);
                row.Add(button);
            }

            return row;
        }

        /// <summary>Nadpis sekce v barvě akcentu (MonoGame <c>UiFactory.Accent</c>).</summary>
        protected static Label Header(VisualElement parent, string text)
        {
            var label = UiKit.Label(text, "civ-line");
            label.style.color = UiKit.Color(UiPalette.Accent);
            label.style.marginTop = 6f;
            parent.Add(label);
            return label;
        }

        /// <summary>Řádek „popisek — hodnota" s pevnou šířkou popisku.</summary>
        protected static VisualElement KeyValue(
            VisualElement parent, string key, string value, float keyWidth = 260f, Logic.Primitives.Rgba? valueColor = null)
        {
            var row = Row(parent);
            Cell(row, key, keyWidth, UiPalette.Text);
            var label = UiKit.Label(value, "civ-line");
            label.style.color = UiKit.Color(valueColor ?? UiPalette.TextBright);
            row.Add(label);
            return row;
        }

        /// <summary>Vodorovná řada prvků.</summary>
        protected static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("civ-row");
            parent.Add(row);
            return row;
        }

        /// <summary>Buňka tabulky s pevnou šířkou a barvou.</summary>
        protected static Label Cell(VisualElement row, string text, float width, Logic.Primitives.Rgba color)
        {
            var label = UiKit.Label(text, "civ-line");
            label.style.width = width;
            label.style.flexShrink = 0f;
            label.style.color = UiKit.Color(color);
            row.Add(label);
            return label;
        }

        /// <summary>
        /// Karta seznamu (dlaždice s rámečkem, <c>civ-card</c>); volitelně
        /// vlastní barva pozadí a rámečku z palety (splněné, zamčené, akcent).
        /// </summary>
        protected static VisualElement Card(
            VisualElement parent, Logic.Primitives.Rgba? background = null, Logic.Primitives.Rgba? border = null)
        {
            var card = new VisualElement();
            card.AddToClassList("civ-card");
            if (background is { } color)
            {
                card.style.backgroundColor = UiKit.Color(color);
            }

            if (border is { } edge)
            {
                var c = UiKit.Color(edge);
                card.style.borderTopColor = c;
                card.style.borderBottomColor = c;
                card.style.borderLeftColor = c;
                card.style.borderRightColor = c;
            }

            parent.Add(card);
            return card;
        }

        /// <summary>
        /// Tenký zaoblený pruh pokroku pro karty (styly v civdle.uss, takže
        /// funguje v každém okně; <see cref="ProgressBar"/> má styl jen v HUD).
        /// </summary>
        protected static VisualElement SlimBar(double fraction, float width)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("civ-quest-bar");
            bar.style.flexGrow = 0f;
            bar.style.width = width;
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("civ-quest-bar-fill");
            fill.style.width = Length.Percent((float)(Math.Max(0, Math.Min(1, fraction)) * 100.0));
            bar.Add(fill);
            return bar;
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
