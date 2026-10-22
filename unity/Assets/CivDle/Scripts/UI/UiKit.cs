#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI
{
    /// <summary>
    /// Stavebnice UI — obdoba MonoGame <c>UiFactory</c>: tlačítka menu,
    /// tmavé panely, ikony z atlasu, lokalizace stromu prvků. Vzhled je
    /// v USS (<c>Assets/CivDle/UI/civdle.uss</c>), tady se jen skládá a dávají
    /// třídy — žádné barvy natvrdo kromě převodu <see cref="Rgba"/>.
    /// </summary>
    public static class UiKit
    {
        /// <summary>Šířka tlačítek menu (MonoGame <c>MenuButtonWidth</c>).</summary>
        public const float MenuButtonWidth = 300f;

        /// <summary>Strana čtvercového tlačítka nástroje (MonoGame <c>IconButtonSize</c>).</summary>
        public const float IconButtonSize = 46f;

        /// <summary>
        /// Barva z palety hry jako barva UI Toolkit. Tmavá průhledná plocha
        /// (panel, ztmavení) dostane alfu přepočtenou na lineární míchání —
        /// viz <see cref="LinearBlendAlpha"/>.
        /// </summary>
        public static Color Color(Rgba color)
        {
            byte alpha = QualitySettings.activeColorSpace == ColorSpace.Linear ? LinearBlendAlpha(color) : color.A;
            return new Color32(color.R, color.G, color.B, alpha);
        }

        /// <summary>Nejjasnější složka, do které se barva bere jako „tmavá" pro přepočet alfy.</summary>
        internal const int DarkChannelLimit = 64;

        /// <summary>
        /// Alfa tmavé průhledné plochy pro projekt v lineárním barevném prostoru.
        ///
        /// <para>Proč: MonoGame míchal průhlednost v gammě; Unity v lineárním
        /// prostoru míchá lineárně. Černý panel s alfou 0,8 pak zakryje podklad
        /// jen jako 0,5 v gammě — dialogy prosvítaly a HUD pod nimi rušil.
        /// Pro skoro černou barvu je přepočet přesný a nezávisí na podkladu:
        /// výsledek gamma míchání <c>c·(1−a)</c> dá lineární míchání s alfou
        /// <c>1 − (1−a)^2,2</c>. Světlé a barevné plochy se nepřepočítávají —
        /// u nich přesná náhrada neexistuje a jejich alfy jsou malé efekty
        /// (hrana, zvýraznění). Stejné pravidlo platí pro hodnoty v USS.</para>
        /// </summary>
        internal static byte LinearBlendAlpha(Rgba color)
        {
            if (color.A == 255 || color.A == 0 || Math.Max(color.R, Math.Max(color.G, color.B)) > DarkChannelLimit)
            {
                return color.A;
            }

            double gamma = color.A / 255.0;
            double linear = 1.0 - Math.Pow(1.0 - gamma, 2.2);
            return (byte)Math.Round(linear * 255.0);
        }

        /// <summary>
        /// Dosadí texty všem <see cref="LocLabel"/> a <see cref="LocButton"/>
        /// ve stromu a připojí tooltipy z klíčů. Volá se po naklonování šablony
        /// a po změně jazyka.
        /// </summary>
        public static void Localize(VisualElement root, Localization loc, Tooltips? tooltips)
        {
            root.Query<LocLabel>().ForEach(label =>
            {
                if (label.Key.Length > 0)
                {
                    label.text = loc[label.Key];
                }
            });
            root.Query<LocButton>().ForEach(button =>
            {
                if (button.Key.Length > 0)
                {
                    button.text = loc[button.Key];
                }

                if (tooltips != null && button.TooltipKey.Length > 0 && button.userData == null)
                {
                    string key = button.TooltipKey;
                    tooltips.Attach(button, () => loc[key]);
                    button.userData = key; // tooltip je připojený jen jednou
                }
            });
        }

        /// <summary>Velké tlačítko menu.</summary>
        public static Button MenuButton(string text, Action onClick, string? tooltip = null, Tooltips? tooltips = null)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-menu-button");
            AttachTooltip(button, tooltip, tooltips);
            return button;
        }

        /// <summary>Hlavní (zvýrazněné) tlačítko menu — „Hrát", „Pokračovat".</summary>
        public static Button PrimaryButton(string text, Action onClick, string? tooltip = null, Tooltips? tooltips = null)
        {
            var button = MenuButton(text, onClick, tooltip, tooltips);
            button.AddToClassList("civ-primary");
            return button;
        }

        /// <summary>Zamčené tlačítko dema (🔒 + vysvětlení v tooltipu).</summary>
        public static Button DemoLockedButton(string text, string explanation, Tooltips? tooltips = null)
        {
            var button = MenuButton("🔒 " + text, () => { }, explanation, tooltips);
            button.SetEnabled(false);
            button.AddToClassList("civ-locked");
            return button;
        }

        /// <summary>Malé tlačítko (dialogy, řádky).</summary>
        public static Button SmallButton(string text, Action onClick, string? tooltip = null, Tooltips? tooltips = null)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-small-button");
            AttachTooltip(button, tooltip, tooltips);
            return button;
        }

        /// <summary>Čtvercové tlačítko nástroje s ikonou (bez ikony text — nikdy prázdný čtvereček).</summary>
        public static Button ToolButton(Sprite? icon, string tooltip, Action onClick, Tooltips? tooltips, string? fallbackText = null)
        {
            var button = new Button(onClick);
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-tool-button");
            if (icon != null)
            {
                var image = Icon(icon, IconButtonSize - 14f);
                button.Add(image);
            }
            else
            {
                button.text = fallbackText ?? "?";
            }

            AttachTooltip(button, tooltip, tooltips);
            return button;
        }

        /// <summary>
        /// Tlačítko s ikonkou a textem (vylepšit, sloučit) — ikonka nese význam
        /// rychleji než slovo (MonoGame <c>UiFactory.IconButton</c>).
        /// </summary>
        public static Button IconButton(Sprite? icon, string text, Action onClick, string? tooltip = null, Tooltips? tooltips = null)
        {
            var button = new Button(onClick);
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-icon-button");
            if (icon != null)
            {
                button.Add(Icon(icon, 22f));
            }

            var label = Label(text);
            label.pickingMode = PickingMode.Ignore;
            button.Add(label);
            AttachTooltip(button, tooltip, tooltips);
            return button;
        }

        /// <summary>Ikona ze spritu atlasu ve čtverci <paramref name="size"/>.</summary>
        public static VisualElement Icon(Sprite? sprite, float size)
        {
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("civ-icon");
            icon.style.width = size;
            icon.style.height = size;
            if (sprite != null)
            {
                icon.style.backgroundImage = new StyleBackground(sprite);
            }

            return icon;
        }

        /// <summary>Tmavý panel (HUD, menu).</summary>
        public static VisualElement DarkPanel(string? name = null)
        {
            var panel = new VisualElement { name = name };
            panel.AddToClassList("civ-dark-panel");
            return panel;
        }

        /// <summary>Popisek s třídou (barva/velikost z USS).</summary>
        public static Label Label(string text, string? className = null)
        {
            var label = new Label(text);
            if (className != null)
            {
                label.AddToClassList(className);
            }

            return label;
        }

        /// <summary>Řádek tooltipu se značkou druhu (barevné řádky).</summary>
        public static string Tip(TipKind kind, string text) => TipLine.Tag(kind, text);

        private static void AttachTooltip(VisualElement element, string? tooltip, Tooltips? tooltips)
        {
            if (!string.IsNullOrEmpty(tooltip) && tooltips != null)
            {
                tooltips.Attach(element, tooltip!);
            }
        }
    }
}
