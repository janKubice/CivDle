#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art;
using CivDle.Logic.Primitives;
using UnityEngine;

namespace CivDle.World
{
    /// <summary>
    /// Runtime atlas procedurálních spritů (docs/unity/02-architektura.md §7.7).
    ///
    /// <para>Sprity vznikají za běhu (kresba z dat, mody), proto je nemůže
    /// zabalit Sprite Atlas editoru. Tahle třída je skládá do stránek
    /// <see cref="PageSize"/>² (řádkový packer, okraj 2 px vyplněný krajními
    /// pixely, aby bodové vzorkování nikdy nesáhlo k sousedovi) a ke každému ID
    /// vytvoří <see cref="Sprite"/>. Všechno ze stejné stránky Unity kreslí
    /// v jedné dávce.</para>
    ///
    /// <para><b>Rozměry:</b> sprite má 1 jednotku na pixel a pivot vlevo dole;
    /// pohled si ho naškáluje na cílový obdélník (<see cref="WorldDraw.Place"/>)
    /// — stejně, jako MonoGame kreslil sprite do obdélníku.</para>
    ///
    /// <para><b>Alfa:</b> pixely se při zápisu převádějí z předvynásobené alfy
    /// kresby na přímou (<see cref="RuntimeTextures.ToStraight"/>).</para>
    ///
    /// <para>Atlas se doplňuje: co knihovna přidá později (obsah kolonie,
    /// planety, mody), se při <see cref="Sync"/> dobalí, nic se nepřestavuje.
    /// K budovám, které nestojí naplocho, rovnou přibalí sněhovou čepici
    /// (<see cref="SnowCap"/>) — dopékat ji až v první zimě by znamenalo nahrát
    /// celou stránku uprostřed hry.</para>
    /// </summary>
    public sealed class RuntimeSpriteAtlas : IDisposable
    {
        /// <summary>Velikost stránky atlasu.</summary>
        public const int PageSize = 2048;

        /// <summary>Bílý pixel — barevné obdélníky (zjednodušený pohled, lešení, ukazatele).</summary>
        public const string PixelId = FxImages.PixelId;

        /// <summary>
        /// Kolik výšky spritu pokryje sníh (MonoGame <c>DrawSnowPass</c>):
        /// necelá třetina — sníh drží na střeše, ne na stěnách.
        /// </summary>
        public const float SnowCapFraction = 0.34f;

        private const string BuildingPrefix = "building.";
        private const string SnowCapPrefix = "snowcap:";
        private const int Padding = 2;

        private readonly SpriteCatalog _catalog;
        private readonly List<Page> _pages = new List<Page>();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<(string Id, int Rows), Sprite> _crops = new Dictionary<(string Id, int Rows), Sprite>();
        private readonly List<Texture2D> _smoothTextures = new List<Texture2D>();
        private int _catalogRevision = -1;

        public RuntimeSpriteAtlas(SpriteCatalog catalog)
        {
            _catalog = catalog;
            var white = new Rgba[4 * 4];
            for (int i = 0; i < white.Length; i++)
            {
                white[i] = Rgba.White;
            }

            Place(PixelId, new SpriteImage(4, 4, white, Array.Empty<RectI>(), isFlat: true), insetPixel: true);
            Place(SoftShadowImage.Id, SoftShadowImage.Build(), insetPixel: false);
            foreach (var (id, image) in FxImages.Smooth())
            {
                PlaceSmooth(id, image);
            }

            Sync();
        }

        /// <summary>Počet stránek (diagnostika).</summary>
        public int PageCount => _pages.Count;

        /// <summary>
        /// Zvedne se, kdykoli se nějaký sprite přidá nebo nahradí. Pohledy si
        /// podle ní obnoví předem vyhledané sprity (bez hledání podle řetězce
        /// v každém snímku).
        /// </summary>
        public int Revision { get; private set; }

        /// <summary>Doplní sprity, které knihovna přidala nebo nahradila od minula.</summary>
        public void Sync()
        {
            if (_catalogRevision == _catalog.Revision)
            {
                return;
            }

            bool replaced = false;
            foreach (string id in _catalog.Ids)
            {
                var image = _catalog.Get(id);
                if (image == null)
                {
                    continue;
                }

                bool known = _entries.TryGetValue(id, out var entry);
                if (known && ReferenceEquals(entry.Image, image))
                {
                    continue;
                }

                replaced |= known;
                Place(id, image, insetPixel: false);
                if (id.StartsWith(BuildingPrefix, StringComparison.Ordinal) && !image.IsFlat)
                {
                    Place(SnowCapPrefix + id, BuildSnowCap(image), insetPixel: false);
                }
            }

            if (replaced)
            {
                // Výřezy staveniště ukazují do starého místa stránky.
                foreach (var crop in _crops.Values)
                {
                    UnityObjects.Release(crop);
                }

                _crops.Clear();
            }

            foreach (var page in _pages)
            {
                page.ApplyIfDirty();
            }

            _catalogRevision = _catalog.Revision;
            Revision++;
        }

        /// <summary>Sprite podle ID; <c>null</c>, když knihovna nic takového nemá.</summary>
        public Sprite? Get(string id) => _entries.TryGetValue(id, out var entry) ? entry.Sprite : null;

        /// <summary>Hotový obrázek ke spritu (okna, „leží na zemi").</summary>
        public SpriteImage? ImageOf(string id) => _entries.TryGetValue(id, out var entry) ? entry.Image : null;

        /// <summary>
        /// Sněhová čepice spritu: bílá silueta jeho horní části
        /// (<see cref="SnowCapFraction"/>); <c>null</c> u spritů, které leží na
        /// zemi (pole), a u všeho, co není budova.
        /// </summary>
        public Sprite? SnowCap(string id) => Get(SnowCapPrefix + id);

        /// <summary>
        /// Spodních <paramref name="rows"/> řádků spritu — budova na staveništi
        /// „roste ze země" (MonoGame kreslil výřez zdrojového obdélníku).
        ///
        /// <para>Výřezy se pamatují: řádků je nejvýš tolik, kolik je sprite
        /// vysoký, a staveniště je na obrazovce pár, takže sprite navíc vznikne
        /// jen při posunu stavby o řádek, ne v každém snímku.</para>
        /// </summary>
        public Sprite? CropBottom(string id, int rows)
        {
            if (!_entries.TryGetValue(id, out var entry))
            {
                return null;
            }

            var full = entry.Sprite;
            rows = Mathf.Clamp(rows, 1, (int)full.rect.height);
            if (rows == (int)full.rect.height)
            {
                return full;
            }

            if (_crops.TryGetValue((id, rows), out var cached))
            {
                return cached;
            }

            var rect = new Rect(full.rect.x, full.rect.y, full.rect.width, rows);
            var crop = Sprite.Create(full.texture, rect, Vector2.zero, pixelsPerUnit: 1f, extrude: 0, SpriteMeshType.FullRect);
            crop.name = id + "#" + rows;
            _crops[(id, rows)] = crop;
            return crop;
        }

        /// <summary>Bílý pixel pro barevné obdélníky.</summary>
        public Sprite Pixel => _entries[PixelId].Sprite;

        /// <summary>Měkká skvrna stínu.</summary>
        public Sprite SoftShadow => _entries[SoftShadowImage.Id].Sprite;

        public void Dispose()
        {
            foreach (var crop in _crops.Values)
            {
                UnityObjects.Release(crop);
            }

            foreach (var entry in _entries.Values)
            {
                UnityObjects.Release(entry.Sprite);
            }

            foreach (var page in _pages)
            {
                UnityObjects.Release(page.Texture);
            }

            foreach (var texture in _smoothTextures)
            {
                UnityObjects.Release(texture);
            }

            _smoothTextures.Clear();
            _crops.Clear();
            _entries.Clear();
            _pages.Clear();
        }

        /// <summary>
        /// Horní část bílé siluety (MonoGame <c>SpriteLibrary.Mask</c> + výřez
        /// v <c>DrawSnowPass</c>): tvar střechy, bílé RGB, původní průhlednost.
        /// </summary>
        private static SpriteImage BuildSnowCap(SpriteImage source)
        {
            int rows = Math.Max(1, (int)MathF.Round(source.Height * SnowCapFraction));
            var pixels = new Rgba[source.Width * rows];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte alpha = source.Pixels[i].A;
                pixels[i] = new Rgba(alpha, alpha, alpha, alpha);
            }

            return new SpriteImage(source.Width, rows, pixels, Array.Empty<RectI>(), isFlat: false);
        }

        /// <summary>
        /// Efekt, který není pixel art (mlha, paprsek): vlastní textura s bilineárním
        /// vzorkováním — natažená z atlasu s bodovým vzorkováním by vyšla schodovitá.
        /// Každá je samostatná stránka (vlastní podsíť), je jich pár.
        /// </summary>
        private void PlaceSmooth(string id, SpriteImage image)
        {
            var texture = RuntimeTextures.Create(image.Width, image.Height, "CivDle " + id);
            texture.filterMode = FilterMode.Bilinear;
            RuntimeTextures.Upload(texture, image.Pixels, image.Width, image.Height, new Color32[image.Width * image.Height]);
            _smoothTextures.Add(texture);
            var sprite = Sprite.Create(texture, new Rect(0, 0, image.Width, image.Height), Vector2.zero, pixelsPerUnit: 1f, extrude: 0, SpriteMeshType.FullRect);
            sprite.name = id;
            _entries[id] = new Entry(image, sprite);
        }

        private void Place(string id, SpriteImage image, bool insetPixel)
        {
            int width = image.Width + 2 * Padding;
            int height = image.Height + 2 * Padding;
            if (width > PageSize || height > PageSize)
            {
                throw new InvalidOperationException($"Sprite '{id}' ({image.Width}×{image.Height}) se nevejde do stránky atlasu.");
            }

            Page? page = null;
            RectInt slot = default;
            foreach (var candidate in _pages)
            {
                if (candidate.TryAllocate(width, height, out slot))
                {
                    page = candidate;
                    break;
                }
            }

            if (page == null)
            {
                page = new Page(_pages.Count);
                _pages.Add(page);
                if (!page.TryAllocate(width, height, out slot))
                {
                    throw new InvalidOperationException($"Sprite '{id}' se nevejde ani do prázdné stránky atlasu.");
                }
            }

            page.Write(image, slot.x + Padding, slot.y + Padding);

            var rect = new Rect(slot.x + Padding, PageSize - (slot.y + Padding) - image.Height, image.Width, image.Height);
            if (insetPixel)
            {
                // Bílý pixel: vzorkovat jen střed, ať ani bilineární filtr nesáhne na okraj.
                rect = new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
            }

            var sprite = Sprite.Create(page.Texture, rect, Vector2.zero, pixelsPerUnit: 1f, extrude: 0, SpriteMeshType.FullRect);
            sprite.name = id;

            if (_entries.TryGetValue(id, out var old))
            {
                UnityObjects.Release(old.Sprite);
            }

            // Textura se nahrává až jednou na konci Sync — stránka má 16 MB
            // a nahrávat ji po každém spritu by start zdržel o vteřiny.
            _entries[id] = new Entry(image, sprite);
        }

        private readonly struct Entry
        {
            public Entry(SpriteImage image, Sprite sprite)
            {
                Image = image;
                Sprite = sprite;
            }

            public SpriteImage Image { get; }

            public Sprite Sprite { get; }
        }

        /// <summary>Jedna stránka atlasu: textura + řádkový packer (souřadnice shora).</summary>
        private sealed class Page
        {
            private readonly Color32[] _pixels = new Color32[PageSize * PageSize];
            private int _shelfY;
            private int _shelfHeight;
            private int _cursorX;
            private bool _dirty;

            public Page(int index)
            {
                Texture = RuntimeTextures.Create(PageSize, PageSize, $"CivDleAtlas{index}");
            }

            public Texture2D Texture { get; }

            /// <summary>Najde místo w×h (řádek po řádku, shora); vrací obdélník ve „shora" souřadnicích.</summary>
            public bool TryAllocate(int width, int height, out RectInt slot)
            {
                if (_cursorX + width > PageSize)
                {
                    _shelfY += _shelfHeight;
                    _shelfHeight = 0;
                    _cursorX = 0;
                }

                if (_shelfY + height > PageSize)
                {
                    slot = default;
                    return false;
                }

                slot = new RectInt(_cursorX, _shelfY, width, height);
                _cursorX += width;
                _shelfHeight = Math.Max(_shelfHeight, height);
                return true;
            }

            /// <summary>
            /// Zapíše obrázek na (x, y) shora a jeho okraj do paddingu okolo
            /// (krajní pixely protažené ven).
            /// </summary>
            public void Write(SpriteImage image, int x, int y)
            {
                for (int py = -Padding; py < image.Height + Padding; py++)
                {
                    int sourceY = Mathf.Clamp(py, 0, image.Height - 1);
                    int targetRow = PageSize - 1 - (y + py);
                    for (int px = -Padding; px < image.Width + Padding; px++)
                    {
                        int sourceX = Mathf.Clamp(px, 0, image.Width - 1);
                        _pixels[targetRow * PageSize + x + px] = RuntimeTextures.ToStraight(image.Pixels[sourceY * image.Width + sourceX]);
                    }
                }

                _dirty = true;
            }

            public void ApplyIfDirty()
            {
                if (!_dirty)
                {
                    return;
                }

                Texture.SetPixels32(_pixels);
                Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                _dirty = false;
            }
        }
    }
}
