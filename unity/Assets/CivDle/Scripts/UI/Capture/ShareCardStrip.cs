#nullable enable
using CivDle.Logic.Capture;
using CivDle.Logic.Primitives;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Capture
{
    /// <summary>
    /// Proužek sdílecí karty (vzhled MonoGame <c>ShareCard.DrawStrip</c>):
    /// tmavý pruh se zlatou linkou, jméno města, řádek čísel a podpis vpravo.
    /// Texty skládá <see cref="ShareCardText"/>; tady je jen rozložení.
    ///
    /// <para>Rozměry jsou v jednotkách panelu karty, který má měřítko
    /// <see cref="ShareCardOptions.Scale"/> — proužek tak roste s obrázkem
    /// a ve 4K není pruh o výšce vlasu.</para>
    /// </summary>
    public static class ShareCardStrip
    {
        private static readonly Rgba StripColor = new Rgba(14, 18, 24, 240);
        private static readonly Rgba Gold = new Rgba(255, 226, 150);
        private static readonly Rgba NumbersColor = new Rgba(215, 220, 228);
        private static readonly Rgba BrandColor = new Rgba(140, 150, 165);

        /// <summary>Proužek přišpendlený ke spodku panelu karty.</summary>
        public static VisualElement Build(string headline, string numbers)
        {
            var strip = new VisualElement { name = "share-strip", pickingMode = PickingMode.Ignore };
            strip.style.position = Position.Absolute;
            strip.style.left = 0;
            strip.style.right = 0;
            strip.style.bottom = 0;
            strip.style.height = ShareCardOptions.ReferenceStripHeight;
            strip.style.backgroundColor = Opaque(StripColor);
            strip.style.borderTopWidth = 2;
            strip.style.borderTopColor = Opaque(Gold);

            strip.Add(Text("share-headline", headline, Gold, 22, top: 14));
            strip.Add(Text("share-numbers", numbers, NumbersColor, 17, top: 50));

            var brand = Text("share-brand", ShareCardText.Brand, BrandColor, 20, top: 30);
            brand.style.left = StyleKeyword.Auto;
            brand.style.right = 32;
            strip.Add(brand);
            return strip;
        }

        private static Label Text(string name, string text, Rgba color, int size, float top)
        {
            var label = new Label(text) { name = name, pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.left = 32;
            label.style.top = top;
            label.style.fontSize = size;
            label.style.color = Opaque(color);
            label.style.marginLeft = 0;
            label.style.paddingLeft = 0;
            return label;
        }

        /// <summary>Barva bez přepočtu alfy pro lineární míchání — proužek leží na pevném podkladu karty.</summary>
        private static Color Opaque(Rgba color) => new Color32(color.R, color.G, color.B, color.A);
    }
}
