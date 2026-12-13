#nullable enable
using System;
using CivDle.Core;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Lišta surovin vlevo nahoře: ikona, zásoba / kapacita (dojíždějící
    /// číslo) a přírůstek za sekundu; pod ní nečinné budovy, dozvuky událostí
    /// a řádek guvernéra. Lidé jsou v kartě města (<see cref="WorldInfoView"/>).
    ///
    /// <para>Neznámá surovina se v liště neukáže — hra nesmí prozrazovat obsah,
    /// ke kterému se hráč nedostal. Suroviny se zalamují do řádků samy (flex
    /// wrap); šířku lišty hlídá <see cref="Layout"/>, aby nevlezla pod pravý
    /// panel. Popisky mají pevnou šířku, takže se lišta při změně čísla nehýbe.</para>
    ///
    /// <para>Bez alokací za snímek: text se přepíše jen při změně zobrazené
    /// hodnoty, bubliny se skládají až při najetí.</para>
    /// </summary>
    public sealed class ResourceBarView
    {
        /// <summary>Kolik místa vpravo nahoře patří kartě města (300 px a okraje).</summary>
        public const float RightPanelReserve = 330f;

        /// <summary>Pod tuhle šířku se lišta nesmrskne (řádek guvernéra se do ní musí vejít).</summary>
        public const float MinWidth = 380f;

        /// <summary>Šířka jedné suroviny v liště (ikona, zásoba, přírůstek, mezera - viz hud.uss).</summary>
        private const float ChipWidth = 174f;

        /// <summary>
        /// Vnitřní okraje panelu (26 px) a rezerva na zaokrouhlení při škálování
        /// rozhraní — bez ní poslední surovina v řádku přepadla do dalšího.
        /// </summary>
        private const float PanelPadding = 32f;

        private readonly HudContext _hud;
        private readonly VisualElement _panel;
        private readonly Chip[] _chips;
        private readonly Label _idle;
        private readonly Label _eventEffects;
        private readonly Label _governor;
        private readonly RollingNumbers _rolling;
        private readonly ResourceRates _rates;
        private readonly GovernorLine _governorLine = new GovernorLine();
        private readonly Func<int, double> _amountOf;
        private float _hudWidth = float.NaN;
        private int _knownCount = -1;

        public ResourceBarView(HudContext hud, VisualElement root, ResourceRates rates)
        {
            _hud = hud;
            _rates = rates;
            var content = hud.Ui.Content;
            var sim = hud.Simulation;
            _panel = root.Q<VisualElement>("resources");
            var rows = root.Q<VisualElement>("resource-rows");
            _idle = root.Q<Label>("idle");
            _eventEffects = root.Q<Label>("event-effects");
            _governor = root.Q<Label>("governor");
            _amountOf = sim.GetResource;
            _rolling = new RollingNumbers(content.Resources.Count);
            _rolling.SnapTo(_amountOf); // na startu (i po načtení savu) žádné dojíždění

            var tips = hud.Ui.Tooltips;
            var loc = hud.Ui.Loc;
            tips.Attach(_idle, () => loc["tip.idleBuildings"]);
            tips.Attach(_eventEffects, () => loc["tip.eventEffects"]);
            tips.Attach(_governor, () => _governorTip);

            _chips = new Chip[content.Resources.Count];
            for (int i = 0; i < _chips.Length; i++)
            {
                int index = i;
                var element = new VisualElement();
                element.AddToClassList("civ-resource-chip");
                var icon = hud.Ui.Icon($"icon.{content.Resources[i].Id}");
                if (icon != null)
                {
                    element.Add(UiKit.Icon(icon, 20f));
                }
                else
                {
                    var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                    swatch.AddToClassList("civ-resource-swatch");
                    swatch.style.backgroundColor = UiKit.Color(content.Resources[i].MapColor.ToRgba());
                    element.Add(swatch);
                }

                var amount = new Label { pickingMode = PickingMode.Ignore };
                amount.AddToClassList("civ-resource-amount");
                var rate = new Label { pickingMode = PickingMode.Ignore };
                rate.AddToClassList("civ-resource-rate");
                element.Add(amount);
                element.Add(rate);
                tips.Attach(element, () => ResourceTooltip.Build(_hud.Ui.Content, _hud.Ui.Loc, _hud.Simulation, index));
                rows.Add(element);
                _chips[i] = new Chip(element, amount, rate);
            }
        }

        private string _governorTip = string.Empty;

        /// <summary>
        /// Šířka lišty podle šířky HUD (volá se při změně velikosti). Pevná, ne
        /// max-width: zalomení surovin do řádků potřebuje známou šířku, jinak
        /// layout spočítá výšku pro jeden řádek a druhý leze přes souhrn.
        /// </summary>
        public void Layout(float hudWidth)
        {
            if (float.IsNaN(hudWidth) || hudWidth <= 0f)
            {
                return;
            }

            _hudWidth = hudWidth;
            ApplyWidth();
        }

        /// <summary>
        /// Lišta jen tak široká, kolik surovin hráč zná (dřív vždy přes celou
        /// horní hranu a mezi čtyřmi surovinami zela prázdná místa), nejvýš
        /// k hraně karty města - pak se suroviny zalomí do dalšího řádku.
        /// </summary>
        private void ApplyWidth()
        {
            if (float.IsNaN(_hudWidth))
            {
                return;
            }

            float available = Mathf.Max(MinWidth, _hudWidth - RightPanelReserve - 10f);
            float perRow = Mathf.Max(1, Mathf.Floor((available - PanelPadding) / ChipWidth));
            float wanted = Mathf.Min(Mathf.Max(1, _knownCount), perRow) * ChipWidth + PanelPadding;
            _panel.style.width = Mathf.Clamp(wanted, MinWidth, available);
        }

        /// <summary>Snímek: dojíždění čísel (reálným časem) a texty.</summary>
        public void Update(float deltaTime)
        {
            var sim = _hud.Simulation;

            // Čísla dojíždějí reálným časem — v pauze by zamrzla na půl cesty.
            _rolling.Update(deltaTime, _amountOf);

            int knownCount = 0;
            for (int i = 0; i < _chips.Length; i++)
            {
                var chip = _chips[i];
                bool known = sim.IsResourceKnown(i);
                knownCount += known ? 1 : 0;
                if (chip.Known != known)
                {
                    chip.Known = known;
                    chip.Root.style.display = known ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (!known)
                {
                    continue;
                }

                double cap = sim.GetStorageCap(i);
                double shown = _rolling.Shown(i);

                // Porovnávají se zaokrouhlená čísla: dřív stačil rozdíl ≥ 0,5,
                // a zásoba stojící přesně na půlce (12,5 → zaokrouhleno 12)
                // přepisovala text — a alokovala řetězec — každý snímek.
                double rounded = Math.Round(shown);
                if (rounded != chip.ShownAmount || cap != chip.ShownCap)
                {
                    chip.ShownAmount = rounded;
                    chip.ShownCap = cap;
                    chip.Amount.text = Numbers.FormatRatio(shown, cap);
                }

                // Přeteklý sklad zežloutne; přírůstek krátce rozsvítí zeleně.
                var baseColor = sim.GetResource(i) >= cap - 0.5 ? UiPalette.TextBright : new Rgba(255, 255, 255);
                float flash = _rolling.Flash(i);
                var color = flash > 0.001f ? Lerp(baseColor, UiPalette.Good, flash) : baseColor;
                if (!color.Equals(chip.Color))
                {
                    chip.Color = color;
                    chip.Amount.style.color = UiKit.Color(color);
                }

                double perSecond = _rates.PerSecond(i);
                int tenths = perSecond >= 0.05 ? (int)Math.Round(perSecond * 10) : 0;
                if (tenths != chip.ShownRateTenths)
                {
                    chip.ShownRateTenths = tenths;
                    chip.Rate.text = tenths > 0 ? $"+{Numbers.Format(perSecond)}/s" : string.Empty;
                }
            }

            if (knownCount != _knownCount)
            {
                _knownCount = knownCount;
                ApplyWidth();
            }
        }

        /// <summary>Řádky, které se mění pomalu (volá se několikrát za sekundu).</summary>
        public void RefreshSlow()
        {
            var sim = _hud.Simulation;
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            HudViews.Apply(_idle, HudText.IdleBuildings(loc, sim));
            HudViews.Apply(_eventEffects, HudText.EventEffects(content, loc, sim));
            var governor = _governorLine.Update(content, loc, sim);
            _governorTip = governor.Tooltip ?? string.Empty;
            HudViews.Apply(_governor, governor);
        }

        /// <summary>Po Vzestupu nebo načtení: čísla bez dojíždění.</summary>
        public void Snap() => _rolling.SnapTo(_amountOf);

        private static Rgba Lerp(Rgba a, Rgba b, float t) => new Rgba(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t),
            (int)(a.A + (b.A - a.A) * t));

        private sealed class Chip
        {
            public Chip(VisualElement root, Label amount, Label rate)
            {
                Root = root;
                Amount = amount;
                Rate = rate;
            }

            public VisualElement Root { get; }

            public Label Amount { get; }

            public Label Rate { get; }

            public bool Known { get; set; } = true;

            public double ShownAmount { get; set; } = double.NaN;

            public double ShownCap { get; set; } = double.NaN;

            public int ShownRateTenths { get; set; } = -1;

            public Rgba Color { get; set; }
        }
    }

    /// <summary>Společné drobnosti HUD: přepsat popisek řádkem z logiky.</summary>
    public static class HudViews
    {
        /// <summary>
        /// Přepíše popisek řádkem HUD: text, barvu, viditelnost. Sahá na prvek
        /// jen při změně — UI Toolkit by jinak přepočítával rozvržení zbytečně.
        /// </summary>
        public static void Apply(Label label, HudLine line)
        {
            bool visible = line.IsVisible;
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (label.style.display.value != display)
            {
                label.style.display = display;
            }

            if (!visible)
            {
                return;
            }

            if (label.text != line.Text)
            {
                label.text = line.Text;
            }

            var color = UiKit.Color(line.Color);
            if (label.style.color.value != color)
            {
                label.style.color = color;
            }
        }
    }
}
