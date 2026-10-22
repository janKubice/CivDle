#nullable enable
using System;
using CivDle.Art.Galaxy;
using CivDle.Logic.Primitives;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Otáčející se planeta v UI (mapa galaxie, přelet): kotouč maluje
    /// <see cref="PlanetDiskPainter"/> do pole pixelů a tenhle prvek ho nahraje
    /// do vlastní textury. Překresluje se dvanáctkrát za sekundu, ne každý
    /// snímek — pomalé otáčení to nepozná a procesor to ušetří.
    ///
    /// <para>Texturu vlastní prvek; kdo ho založil, volá <see cref="Dispose"/>.</para>
    /// </summary>
    public sealed class PlanetView : VisualElement, IDisposable
    {
        private const float RefreshPerSecond = 12f;

        private readonly PlanetDiskPainter _painter;
        private readonly Rgba[] _pixels;
        private readonly Color32[] _upload;
        private readonly Texture2D _texture;
        private float _sinceRefresh = float.MaxValue;

        /// <param name="smooth">Vyhlazené zvětšení (přelet planetu zvětšuje přes celou obrazovku).</param>
        public PlanetView(PlanetSurface surface, int diameter, Rgba atmosphere, bool smooth = false)
        {
            _painter = new PlanetDiskPainter(surface, diameter, atmosphere);
            int size = _painter.Diameter;
            _pixels = new Rgba[size * size];
            _upload = new Color32[size * size];
            _texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "planet",
            };
            pickingMode = PickingMode.Ignore;
            style.width = size;
            style.height = size;
            style.backgroundImage = new StyleBackground(_texture);
            Refresh();
        }

        /// <summary>Průměr kotouče v pixelech.</summary>
        public int Diameter => _painter.Diameter;

        /// <summary>Otočí planetu a podle potřeby ji překreslí.</summary>
        public void Tick(float deltaTime, float turnsPerSecond)
        {
            _painter.Turn(deltaTime, turnsPerSecond);
            _sinceRefresh += deltaTime;
            if (_sinceRefresh >= 1f / RefreshPerSecond)
            {
                Refresh();
            }
        }

        public void Dispose() => World.UnityObjects.Release(_texture);

        private void Refresh()
        {
            _sinceRefresh = 0f;
            _painter.Paint(_pixels);

            // Textura má první řádek dole, malíř nahoře.
            int size = _painter.Diameter;
            for (int y = 0; y < size; y++)
            {
                int from = y * size;
                int to = (size - 1 - y) * size;
                for (int x = 0; x < size; x++)
                {
                    var c = _pixels[from + x];
                    _upload[to + x] = new Color32(c.R, c.G, c.B, c.A);
                }
            }

            _texture.SetPixels32(_upload);
            _texture.Apply(updateMipmaps: false);
            MarkDirtyRepaint();
        }
    }
}
