#nullable enable
using System;
using CivDle.Art;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Přehrávka časosběru (převod MonoGame <c>HistoryPlayback</c> + kamery
    /// <c>TimelapseScreen</c>): skutečný terén světa, nad ním zástavba v daném
    /// snímku. Terén se rekonstruuje ze seedu a upeče jednou (1 pixel na
    /// dlaždici, jen výřez kolem města — <see cref="TerrainChunkBaker"/>
    /// stejně jako svět ve hře); zástavbu maluje
    /// <see cref="HistoryFramePainter"/> při změně snímku.
    ///
    /// <para>Kamera je vlastní: tažení pravým či prostředním tlačítkem, kolečko
    /// a WASD/šipky jako ve hře, ale nezávislá na herní — prohlížení
    /// časosběru nehne s pohledem rozehrané hry.</para>
    ///
    /// <para>Oproti MonoGame má terén vzhled mapy (bez textur dlaždic):
    /// přehrávka je pohled zdálky, ne druhý svět ve hře.</para>
    /// </summary>
    public sealed class TimelapseView : VisualElement, IDisposable
    {
        /// <summary>Rychlost posunu kamery klávesnicí (pixely obrazovky za sekundu).</summary>
        private const float PanSpeed = 900f;

        /// <summary>Největší strana textury zástavby.</summary>
        private const int MaxCitySide = 2048;

        private readonly CityHistory _history;
        private readonly VisualElement _stage;
        private readonly Texture2D? _terrain;
        private readonly Texture2D? _city;
        private readonly HistoryFramePainter? _painter;
        private readonly Rgba[] _cityPixels = Array.Empty<Rgba>();
        private readonly Color32[] _upload = Array.Empty<Color32>();
        private readonly int _tilesWide;
        private readonly int _tilesHigh;
        private float _zoom = -1f;
        private Vector2 _offset;
        private int _shownFrame = -1;
        private bool _dragging;

        /// <param name="content">Obsah světa, ve kterém kronika vznikla (biomy, barva silnic).</param>
        /// <param name="terrain">Terén světa (ze seedu).</param>
        /// <param name="seed">Seed světa — odstíny terénu se z něj odvozují.</param>
        public TimelapseView(GameContent content, CityHistory history, ITerrain terrain, long seed)
        {
            _history = history;
            style.flexGrow = 1f;
            style.overflow = Overflow.Hidden;
            _stage = new VisualElement { pickingMode = PickingMode.Ignore };
            _stage.style.position = Position.Absolute;
            Add(_stage);

            if (HistoryFramePainter.CityWindow(history, marginCells: 12) is not { } window)
            {
                return; // prázdná kronika — obrazovka to řekne textem
            }

            _tilesWide = window.Width * CityHistory.TilesPerCell;
            _tilesHigh = window.Height * CityHistory.TilesPerCell;
            _terrain = BakeTerrain(content, terrain, seed, window);
            var terrainImage = Layer(_terrain);
            _stage.Add(terrainImage);

            int pixelsPerCell = Math.Max(4, Math.Min(8, MaxCitySide / Math.Max(window.Width, window.Height)));
            var road = content.Gameplay.Roads.MapColor;
            _painter = new HistoryFramePainter(window, pixelsPerCell, new Rgba(road.R, road.G, road.B));
            _cityPixels = new Rgba[_painter.Width * _painter.Height];
            _upload = new Color32[_cityPixels.Length];
            _city = new Texture2D(_painter.Width, _painter.Height, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "timelapse-city",
            };
            _stage.Add(Layer(_city));

            RegisterCallback<GeometryChangedEvent>(_ => Place());
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<PointerDownEvent>(evt =>
            {
                // Levé tlačítko patří ovládání přehrávače; mapu táhne pravé a prostřední.
                if (evt.button is 1 or 2)
                {
                    _dragging = true;
                    this.CapturePointer(evt.pointerId);
                }
            });
            RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_dragging)
                {
                    _offset += (Vector2)evt.deltaPosition;
                    Place();
                }
            });
            RegisterCallback<PointerUpEvent>(evt =>
            {
                _dragging = false;
                this.ReleasePointer(evt.pointerId);
            });
        }

        /// <summary>Je co přehrávat?</summary>
        public bool HasCity => _painter != null;

        /// <summary>Ukáže snímek (překreslí zástavbu, jen když se snímek změnil).</summary>
        public void ShowFrame(int frame)
        {
            if (_painter == null || _city == null || frame == _shownFrame)
            {
                return;
            }

            _shownFrame = frame;
            _painter.Paint(_history, frame, _cityPixels);
            int width = _painter.Width;
            int height = _painter.Height;
            for (int y = 0; y < height; y++)
            {
                int from = y * width;
                int to = (height - 1 - y) * width;
                for (int x = 0; x < width; x++)
                {
                    var c = _cityPixels[from + x];
                    _upload[to + x] = new Color32(c.R, c.G, c.B, c.A);
                }
            }

            _city.SetPixels32(_upload);
            _city.Apply(updateMipmaps: false);
            MarkDirtyRepaint();
        }

        /// <summary>WASD a šipky posouvají mapu — stejné klávesy jako ve hře.</summary>
        public void Pan(IKeyboardInput keyboard, float deltaTime)
        {
            var move = Vector2.zero;
            if (keyboard.IsDown(GameKey.W) || keyboard.IsDown(GameKey.Up)) move.y += 1f;
            if (keyboard.IsDown(GameKey.S) || keyboard.IsDown(GameKey.Down)) move.y -= 1f;
            if (keyboard.IsDown(GameKey.A) || keyboard.IsDown(GameKey.Left)) move.x += 1f;
            if (keyboard.IsDown(GameKey.D) || keyboard.IsDown(GameKey.Right)) move.x -= 1f;
            if (move != Vector2.zero)
            {
                _offset += move.normalized * PanSpeed * deltaTime;
                Place();
            }
        }

        public void Dispose()
        {
            World.UnityObjects.Release(_terrain);
            World.UnityObjects.Release(_city);
        }

        private void OnWheel(WheelEvent evt)
        {
            if (_zoom <= 0f)
            {
                return;
            }

            // Zoom ke kurzoru: bod pod myší zůstane na místě.
            float factor = evt.delta.y < 0 ? 1.15f : 1f / 1.15f;
            var pointer = (Vector2)evt.localMousePosition;
            var center = contentRect.size * 0.5f;
            var stageOrigin = center + _offset - new Vector2(_tilesWide, _tilesHigh) * _zoom * 0.5f;
            var world = (pointer - stageOrigin) / _zoom;
            _zoom = Mathf.Clamp(_zoom * factor, 0.25f, 64f);
            var newOrigin = pointer - world * _zoom;
            _offset = newOrigin - center + new Vector2(_tilesWide, _tilesHigh) * _zoom * 0.5f;
            Place();
            evt.StopPropagation();
        }

        /// <summary>Rozmístí plátno podle kamery; poprvé srovná celé město do záběru.</summary>
        private void Place()
        {
            var size = contentRect.size;
            if (_painter == null || float.IsNaN(size.x) || size.x < 2f)
            {
                return;
            }

            if (_zoom <= 0f)
            {
                _zoom = Mathf.Min(size.x / _tilesWide, size.y / _tilesHigh);
            }

            float width = _tilesWide * _zoom;
            float height = _tilesHigh * _zoom;
            _stage.style.width = width;
            _stage.style.height = height;
            _stage.style.left = size.x * 0.5f + _offset.x - width * 0.5f;
            _stage.style.top = size.y * 0.5f + _offset.y - height * 0.5f;
        }

        private static Image Layer(Texture2D texture)
        {
            var image = new Image { image = texture, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            image.style.position = Position.Absolute;
            image.style.left = 0;
            image.style.top = 0;
            image.style.right = 0;
            image.style.bottom = 0;
            return image;
        }

        /// <summary>Terén výřezu po chuncích, stejně jako svět ve hře (bez přepisů — kronika je nenese).</summary>
        private static Texture2D BakeTerrain(GameContent content, ITerrain terrain, long seed, RectI window)
        {
            int tilesWide = window.Width * CityHistory.TilesPerCell;
            int tilesHigh = window.Height * CityHistory.TilesPerCell;
            var (left, top) = HistoryFramePainter.TileOf(window.X, window.Y);
            const int chunk = TerrainChunkBaker.ChunkTiles;
            var baker = new TerrainChunkBaker(content.Biomes, seed);
            var scratch = new Rgba[chunk * chunk];
            var pixels = new Color32[tilesWide * tilesHigh];
            int firstChunkX = FloorDiv(left, chunk);
            int firstChunkY = FloorDiv(top, chunk);
            int lastChunkX = FloorDiv(left + tilesWide - 1, chunk);
            int lastChunkY = FloorDiv(top + tilesHigh - 1, chunk);
            for (int cy = firstChunkY; cy <= lastChunkY; cy++)
            {
                for (int cx = firstChunkX; cx <= lastChunkX; cx++)
                {
                    baker.Bake(terrain, null, cx, cy, SeasonGround.None, scratch);
                    for (int ty = 0; ty < chunk; ty++)
                    {
                        int y = cy * chunk + ty - top;
                        if (y < 0 || y >= tilesHigh)
                        {
                            continue;
                        }

                        for (int tx = 0; tx < chunk; tx++)
                        {
                            int x = cx * chunk + tx - left;
                            if (x < 0 || x >= tilesWide)
                            {
                                continue;
                            }

                            var c = scratch[ty * chunk + tx];
                            pixels[(tilesHigh - 1 - y) * tilesWide + x] = new Color32(c.R, c.G, c.B, 255);
                        }
                    }
                }
            }

            var texture = new Texture2D(tilesWide, tilesHigh, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "timelapse-terrain",
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false);
            return texture;
        }

        private static int FloorDiv(int value, int divisor) => value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
    }
}
