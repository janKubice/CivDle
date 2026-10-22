#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Capture
{
    /// <summary>
    /// Vykreslí prvek UI do PNG — pro obrázky, které hra skládá z UI (stránka
    /// kroniky). Kreslí se na některém z příštích snímků; výsledek (cesta, nebo
    /// chyba) přijde zpětným voláním. Implementace je v kompozičním kořeni
    /// (panel do textury); bez ní (testy UI) se obrázky nenabízejí.
    /// </summary>
    public interface IImageExporter
    {
        void Export(VisualElement page, int width, int height, string path, Action<string?, Exception?> done);
    }

    /// <summary>
    /// Stránka kroniky jako obrázek (převod kresby MonoGame <c>ChroniclePage</c>):
    /// papír, jméno města zlatě, půdorys z posledního snímku časosběru a pod
    /// ním věty kroniky — tytéž, které hráč četl (<see cref="ChronicleText"/>).
    /// Rozměry a výřez plánu počítá <see cref="ChroniclePageLayout"/>.
    /// </summary>
    public static class ChroniclePageView
    {
        /// <summary>Sestaví stránku (1200×1500 jednotek panelu s měřítkem 1); textura plánu se uvolní s odpojením.</summary>
        public static VisualElement Build(CityHistory history, IReadOnlyList<ChronicleLine> lines, string cityName, Localization loc, GameContent content)
        {
            var page = new VisualElement { name = "chronicle-page", pickingMode = PickingMode.Ignore };
            page.style.width = ChroniclePageLayout.Width;
            page.style.height = ChroniclePageLayout.Height;
            page.style.backgroundColor = Opaque(ChroniclePageLayout.Paper);

            page.Add(Text(cityName, ChroniclePageLayout.Gold, 40, ChroniclePageLayout.Padding, 44));
            page.Add(Text(loc["chronicle.page.title"], ChroniclePageLayout.InkDim, 20, ChroniclePageLayout.Padding, 110));

            var plan = new VisualElement { pickingMode = PickingMode.Ignore };
            plan.style.position = Position.Absolute;
            plan.style.left = ChroniclePageLayout.Padding;
            plan.style.top = ChroniclePageLayout.PlanTop;
            plan.style.width = ChroniclePageLayout.Width - 2 * ChroniclePageLayout.Padding;
            plan.style.height = ChroniclePageLayout.PlanHeight;
            plan.style.backgroundColor = Opaque(ChroniclePageLayout.PlanBackground);
            plan.style.alignItems = Align.Center;
            plan.style.justifyContent = Justify.Center;
            page.Add(plan);
            if (PlanTexture(history, out int scale) is { } texture)
            {
                var image = new VisualElement { pickingMode = PickingMode.Ignore };
                image.style.width = texture.width * scale;
                image.style.height = texture.height * scale;
                image.style.backgroundImage = new StyleBackground(texture);
                plan.Add(image);
                page.RegisterCallback<DetachFromPanelEvent>(_ => World.UnityObjects.Release(texture));
            }

            int y = ChroniclePageLayout.PlanTop + ChroniclePageLayout.PlanHeight + 56;
            var rule = new VisualElement { pickingMode = PickingMode.Ignore };
            rule.style.position = Position.Absolute;
            rule.style.left = ChroniclePageLayout.Padding;
            rule.style.top = y - 28;
            rule.style.width = ChroniclePageLayout.Width - 2 * ChroniclePageLayout.Padding;
            rule.style.height = 2;
            rule.style.backgroundColor = Opaque(new Rgba(ChroniclePageLayout.Gold, 128));
            page.Add(rule);

            for (int i = 0; i < lines.Count && i < ChroniclePageLayout.MaxLines; i++)
            {
                var line = Text(ChronicleText.Of(lines[i], loc, content), ChroniclePageLayout.Ink, 21, ChroniclePageLayout.Padding, y);
                line.style.right = ChroniclePageLayout.Padding;
                line.style.whiteSpace = WhiteSpace.Normal;
                page.Add(line);
                y += 54;
            }

            var brand = Text(ShareCardText.Brand, ChroniclePageLayout.InkDim, 20, 0, ChroniclePageLayout.Height - 56);
            brand.style.left = StyleKeyword.Auto;
            brand.style.right = ChroniclePageLayout.Padding;
            page.Add(brand);
            return page;
        }

        /// <summary>Půdorys jako textura: buňka = texel, ostré zvětšení (bez vyhlazení); <c>null</c> bez zástavby.</summary>
        private static Texture2D? PlanTexture(CityHistory history, out int scale)
        {
            scale = 1;
            if (history.Count == 0)
            {
                return null;
            }

            var cells = history.CellsAt(history.Count - 1);
            if (!ChroniclePageLayout.TryBounds(cells, out int bx, out int by, out int width, out int height))
            {
                return null;
            }

            scale = ChroniclePageLayout.PlanScale(width, height);
            var palette = history.Palette;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    byte value = cells[(by + y) * CityHistory.GridSize + bx + x];
                    if (value == 0 || value > palette.Count)
                    {
                        continue;
                    }

                    var color = palette[value - 1];
                    pixels[(height - 1 - y) * width + x] = new Color32(color.R, color.G, color.B, 255); // textura má řádek 0 dole
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Chronicle plan",
            };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static Label Text(string text, Rgba color, int size, float left, float top)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.left = left;
            label.style.top = top;
            label.style.fontSize = size;
            label.style.color = Opaque(color);
            label.style.marginLeft = 0;
            label.style.paddingLeft = 0;
            return label;
        }

        private static Color Opaque(Rgba color) => new Color32(color.R, color.G, color.B, color.A);
    }
}
