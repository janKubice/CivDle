using CivDle.Logic.Primitives;
using UnityEngine;

namespace CivDle.World
{
    /// <summary>
    /// Drobnosti, které potřebuje každý pohled ve světě: barvy a umístění
    /// spritu na obdélník.
    ///
    /// <para><b>Barvy:</b> MonoGame míchal s předvynásobenou alfou a průsvitnou
    /// barvu psal jako <c>barva * krytí</c> (ztmavené RGB). Sprite materiály
    /// Unity míchají s <b>přímou</b> alfou, takže se z toho stává „stejné RGB,
    /// alfa = krytí" — <see cref="Faded"/>.</para>
    ///
    /// <para><b>Obdélníky:</b> renderery hry počítají ve world pixelech s Y dolů
    /// (<c>RectI</c>). <see cref="Place"/> převede obdélník na pozici a měřítko
    /// transformu se spritem s pivotem vlevo dole (atlas), relativně k rodiči.</para>
    /// </summary>
    public static class WorldDraw
    {
        /// <summary>Neprůhledná barva hry → Unity.</summary>
        public static Color32 ToUnity(Rgba color) => new Color32(color.R, color.G, color.B, color.A);

        /// <summary>Průsvitná barva (MonoGame <c>barva * krytí</c>) jako přímá alfa.</summary>
        public static Color32 Faded(Rgba color, float alpha) =>
            new Color32(color.R, color.G, color.B, (byte)Mathf.Clamp((int)(color.A * alpha), 0, 255));

        /// <summary>
        /// Barva pro vrcholy sítě. Projekt kreslí v lineárním prostoru: textury
        /// (sRGB) i <c>SpriteRenderer.color</c> převádí Unity sám, barvy vrcholů
        /// ne — barva z kresby (sRGB) se musí převést tady. Krytí zůstává.
        /// </summary>
        public static Color Linear(Color32 color)
        {
            Color gamma = color;
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? gamma.linear : gamma;
        }

        /// <summary>
        /// Postaví sprite (pivot vlevo dole, 1 jednotka = 1 pixel spritu) na
        /// obdélník ve world pixelech. <paramref name="parentOrigin"/> je pozice
        /// rodiče v Unity, ke které je transform relativní.
        /// </summary>
        public static void Place(Transform target, Sprite sprite, RectI worldPixels, Vector2 parentOrigin, float z = 0f)
        {
            float x = worldPixels.X / TileSpace.PixelsPerTile;
            float bottom = -worldPixels.Bottom / TileSpace.PixelsPerTile;
            target.localPosition = new Vector3(x - parentOrigin.x, bottom - parentOrigin.y, z);
            var size = sprite.rect.size;
            target.localScale = new Vector3(
                worldPixels.Width / TileSpace.PixelsPerTile / size.x,
                worldPixels.Height / TileSpace.PixelsPerTile / size.y,
                1f);
        }
    }
}
