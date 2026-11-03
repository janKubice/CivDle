#nullable enable
using CivDle.Logic.Primitives;
using UnityEngine;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Jeden díl pohledu (tělo, stín, komín, lešení, ukazatel postupu…):
    /// sprite na obdélníku ve world pixelech.
    ///
    /// <para><b>Líně:</b> renderer vzniká až při prvním použití — většina budov
    /// většinu dílů nikdy nepotřebuje.</para>
    ///
    /// <para><b>Jen změny</b> (docs/unity/02-architektura.md §7.2): díl si pamatuje,
    /// co naposled ukázal, a do <see cref="SpriteRenderer"/> ani transformu
    /// nesahá, když se nic nezměnilo. Snímek pohledu běží jako
    /// <see cref="Begin"/> → <see cref="Show"/> u použitých dílů →
    /// <see cref="End"/>, které schová, co se tentokrát neukázalo — stálé díly
    /// tak nebliknou vypnutím a zapnutím.</para>
    /// </summary>
    internal sealed class PixelPart
    {
        private readonly Transform _parent;
        private readonly string _name;
        private readonly int _order;
        private readonly string? _sortingLayer;
        private SpriteRenderer? _renderer;

        private Sprite? _sprite;
        private RectI _rect;
        private Color32 _color;
        private Vector2 _origin;
        private bool _flipX;
        private bool _flipY;
        private bool _used;

        /// <param name="sortingLayer">Vrstva řazení; <c>null</c> = převezme ji SortingGroup rodiče.</param>
        public PixelPart(Transform parent, string name, int order, string? sortingLayer = null)
        {
            _parent = parent;
            _name = name;
            _order = order;
            _sortingLayer = sortingLayer;
        }

        /// <summary>Ukazuje díl teď něco?</summary>
        public bool Visible => _renderer != null && _renderer.enabled;

        /// <summary>Renderer dílu (testy, diagnostika); <c>null</c>, dokud nebyl potřeba.</summary>
        public SpriteRenderer? Renderer => _renderer;

        /// <summary>Začátek snímku pohledu: zatím nic není použité.</summary>
        public void Begin() => _used = false;

        /// <summary>Konec snímku pohledu: schová díl, který se neukázal.</summary>
        public void End()
        {
            if (!_used && _renderer != null && _renderer.enabled)
            {
                _renderer.enabled = false;
            }
        }

        /// <summary>
        /// Ukáže sprite na obdélníku; <paramref name="origin"/> je pozice rodiče
        /// v Unity (jednotky = dlaždice, Y nahoru).
        /// </summary>
        public void Show(Sprite sprite, RectI rect, Color32 color, Vector2 origin, bool flipX = false, bool flipY = false)
        {
            _used = true;
            var renderer = Ensure();

            if (_sprite != sprite)
            {
                renderer.sprite = sprite;
                _sprite = sprite;
                _rect = default; // jiný sprite = jiné měřítko
            }

            if (!SameColor(_color, color))
            {
                renderer.color = color;
                _color = color;
            }

            if (_rect != rect || _origin != origin || _flipX != flipX || _flipY != flipY)
            {
                renderer.flipX = flipX;
                renderer.flipY = flipY;
                WorldDraw.Place(renderer.transform, sprite, rect, origin);

                // Převrácení jde kolem pivotu (levý dolní roh) — posunout zpátky
                // do obdélníku.
                if (flipX || flipY)
                {
                    var position = renderer.transform.localPosition;
                    renderer.transform.localPosition = new Vector3(
                        position.x + (flipX ? rect.Width / TileSpace.PixelsPerTile : 0f),
                        position.y + (flipY ? rect.Height / TileSpace.PixelsPerTile : 0f),
                        position.z);
                }

                _rect = rect;
                _origin = origin;
                _flipX = flipX;
                _flipY = flipY;
            }

            if (!renderer.enabled)
            {
                renderer.enabled = true;
            }
        }

        private static bool SameColor(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private SpriteRenderer Ensure()
        {
            if (_renderer == null)
            {
                var child = new GameObject(_name);
                child.transform.SetParent(_parent, worldPositionStays: false);
                _renderer = child.AddComponent<SpriteRenderer>();
                _renderer.sharedMaterial = Meshes.LitSprites.Material; // výchozí je v buildu neosvětlený
                _renderer.sortingOrder = _order;
                if (_sortingLayer != null)
                {
                    _renderer.sortingLayerName = _sortingLayer;
                }

                _renderer.spriteSortPoint = SpriteSortPoint.Pivot;
                _color = new Color32(255, 255, 255, 255);
            }

            return _renderer;
        }
    }
}
