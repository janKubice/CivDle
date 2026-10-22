#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Primitives;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Hvězdné nebe mapy galaxie a přeletu (převod <c>DrawSky</c> z MonoGame
    /// <c>GalaxyScreen</c> a hvězd z <c>WarpScreen</c>).
    ///
    /// <list type="bullet">
    /// <item><description><b>Pole</b> — tři vrstvy hvězd, každá pluje jinou
    /// rychlostí (paralaxa) a mihotá; pod nimi pár měkkých skvrn mlhoviny
    /// v barvách světů.</description></item>
    /// <item><description><b>Přelet</b> — hvězdy se natahují od středu do čar;
    /// rychlost <see cref="WarpSpeed"/> řídí obrazovka přeletu.</description></item>
    /// </list>
    ///
    /// <para>Poloha hvězd je hash pořadí, takže se nic neukládá; kreslí se
    /// přes <c>Painter2D</c> jednou za snímek, dokud je prvek vidět. Mlhovina
    /// je měkká radiální textura (jedna na prvek) — soustředné kruhy štětcem
    /// dělaly pruhy a v lineárním míchání příliš svítily.</para>
    /// </summary>
    public sealed class StarfieldElement : VisualElement, IDisposable
    {
        private const int StarsPerLayer = 180;
        private const int WarpStars = 260;

        /// <summary>Krytí skvrny mlhoviny ve středu (MonoGame 0,10 v gammě; lineární míchání barvu zesiluje).</summary>
        private const float NebulaAlpha = 0.07f;

        private readonly List<VisualElement> _nebula = new List<VisualElement>();
        private readonly VisualElement _nebulaLayer;
        private readonly VisualElement _starLayer;
        private readonly bool _warp;
        private Texture2D? _blob;
        private float _time;

        /// <param name="warp">Hvězdy přeletu (čáry od středu) místo klidného pole.</param>
        public StarfieldElement(bool warp = false)
        {
            _warp = warp;
            pickingMode = PickingMode.Ignore;
            Fill(this);
            _nebulaLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            Fill(_nebulaLayer);
            Add(_nebulaLayer);
            _starLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            Fill(_starLayer);
            _starLayer.generateVisualContent += Draw;
            Add(_starLayer);
        }

        /// <summary>Rychlost přeletu 0–1 (natažení čar); jen pro <c>warp</c>.</summary>
        public float WarpSpeed { get; set; }

        /// <summary>Skvrna mlhoviny v barvě světa — galaxie má barvu toho, co v ní je.</summary>
        public void AddNebula(Rgba color)
        {
            _blob ??= SoftBlob();
            var blob = new VisualElement { pickingMode = PickingMode.Ignore };
            blob.style.position = Position.Absolute;
            blob.style.backgroundImage = new StyleBackground(_blob);
            blob.style.unityBackgroundImageTintColor = new Color(color.R / 255f, color.G / 255f, color.B / 255f, NebulaAlpha);
            _nebula.Add(blob);
            _nebulaLayer.Add(blob);
        }

        /// <summary>Posune čas (pluje, mihotá) a vyžádá překreslení.</summary>
        public void Tick(float deltaTime)
        {
            _time += deltaTime;
            var size = contentRect.size;
            if (size.x >= 2f && size.y >= 2f)
            {
                for (int i = 0; i < _nebula.Count; i++)
                {
                    float diameter = size.y * 0.9f;
                    float drift = Mathf.Sin(_time * 0.05f + i) * 30f;
                    var style = _nebula[i].style;
                    style.width = diameter;
                    style.height = diameter;
                    style.left = size.x * (0.1f + 0.14f * i) - diameter / 2f + drift;
                    style.top = size.y * (i % 2 == 0 ? 0.3f : 0.7f) - diameter / 2f;
                }
            }

            _starLayer.MarkDirtyRepaint();
        }

        public void Dispose() => World.UnityObjects.Release(_blob);

        private void Draw(MeshGenerationContext context)
        {
            var size = _starLayer.contentRect.size;
            if (size.x < 2f || size.y < 2f)
            {
                return;
            }

            var painter = context.painter2D;
            if (_warp)
            {
                DrawWarp(painter, size);
                return;
            }

            for (int layer = 0; layer < 3; layer++)
            {
                float speed = 2f + layer * 5f;
                for (int i = 0; i < StarsPerLayer; i++)
                {
                    uint hash = (uint)((i + layer * 1000) * 2654435761u);
                    float x = ((hash % (uint)Math.Max(1f, size.x)) + _time * speed) % size.x;
                    float y = (hash >> 11) % (uint)Math.Max(1f, size.y);
                    float twinkle = 0.75f + 0.25f * Mathf.Sin(_time * (1f + (hash & 7)) + i);
                    float brightness = (0.2f + layer * 0.22f + ((hash >> 24) & 0x1F) / 200f) * twinkle;
                    float dot = layer == 2 && (hash & 3) == 0 ? 2f : 1f;
                    Rect(painter, x, y, dot, dot, new Color(1f, 1f, 1f, Mathf.Clamp01(brightness)));
                }
            }
        }

        /// <summary>
        /// Hvězdy se natahují od středu — rychlost roste v první polovině
        /// přeletu a v druhé klesá, jak loď brzdí u cíle.
        /// </summary>
        private void DrawWarp(Painter2D painter, Vector2 size)
        {
            var center = size * 0.5f;
            float reach = Mathf.Max(size.x, size.y) * 0.7f;
            painter.lineWidth = 1f;
            for (int i = 0; i < WarpStars; i++)
            {
                uint hash = (uint)(i * 2654435761u);
                float angle = (hash % 6283) / 1000f;
                float distance = ((hash >> 12) % 1000) / 1000f;
                float travel = (distance + _time * (0.3f + WarpSpeed * 1.6f)) % 1f;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var start = center + dir * (travel * travel * reach);
                float length = 2f + WarpSpeed * 40f * travel;
                painter.strokeColor = new Color(1f, 1f, 1f, 0.25f + travel * 0.7f);
                painter.BeginPath();
                painter.MoveTo(start);
                painter.LineTo(start + dir * length);
                painter.Stroke();
            }
        }

        /// <summary>Bílá skvrna s měkkým okrajem (alfa klesá ke kraji s druhou mocninou); barvu dává tint.</summary>
        private static Texture2D SoftBlob()
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            float radius = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - radius) / radius;
                    float dy = (y + 0.5f - radius) / radius;
                    float fall = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(fall * fall * 255f));
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "nebula",
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false);
            return texture;
        }

        private static void Fill(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = 0;
            element.style.top = 0;
            element.style.right = 0;
            element.style.bottom = 0;
        }

        private static void Rect(Painter2D painter, float x, float y, float w, float h, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + w, y));
            painter.LineTo(new Vector2(x + w, y + h));
            painter.LineTo(new Vector2(x, y + h));
            painter.ClosePath();
            painter.Fill();
        }
    }
}
