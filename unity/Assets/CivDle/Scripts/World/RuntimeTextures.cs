using CivDle.Art;
using CivDle.Logic.Primitives;
using UnityEngine;

namespace CivDle.World
{
    /// <summary>
    /// Nahrání pixelů z kresby (<see cref="Rgba"/>, po řádcích od levého
    /// <b>horního</b> rohu) do textur Unity (řádky od levého <b>dolního</b>).
    ///
    /// <para>Převrácení řádků je tady a nikde jinde (docs/unity/02-architektura.md
    /// §7.1).</para>
    ///
    /// <para><b>Alfa:</b> kresba ukládá průsvitné pixely <b>předvynásobeně</b>
    /// (<c>PixelCanvas.Blend</c> skládá jako MonoGame, který tak míchá). Sprite
    /// materiály Unity míchají s <b>přímou</b> alfou, takže by poloprůhledné
    /// okraje vyšly dvakrát ztmavené. <see cref="ToStraight"/> to vrací zpátky
    /// — jediné místo převodu pro terén, atlas i galerii.</para>
    /// </summary>
    public static class RuntimeTextures
    {
        /// <summary>
        /// Prázdná textura pro pixel art: bodové vzorkování, bez mipmap,
        /// ořez na okraji (žádné přetékání z druhé strany).
        /// </summary>
        public static Texture2D Create(int width, int height, string name)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
        }

        /// <summary>Textura z hotového spritu kresby.</summary>
        public static Texture2D FromImage(SpriteImage image, string name)
        {
            var texture = Create(image.Width, image.Height, name);
            Upload(texture, image.Pixels, image.Width, image.Height, new Color32[image.Width * image.Height]);
            return texture;
        }

        /// <summary>
        /// Pixel kresby (předvynásobená alfa) jako barva Unity s přímou alfou.
        /// Plně krycí a plně průhledné pixely projdou beze změny.
        /// </summary>
        public static Color32 ToStraight(Rgba pixel)
        {
            int a = pixel.A;
            if (a == 255 || a == 0)
            {
                return new Color32(pixel.R, pixel.G, pixel.B, pixel.A);
            }

            return new Color32(Unmultiply(pixel.R, a), Unmultiply(pixel.G, a), Unmultiply(pixel.B, a), pixel.A);
        }

        private static byte Unmultiply(byte channel, int alpha) =>
            (byte)System.Math.Min(255, (channel * 255 + alpha / 2) / alpha);

        /// <summary>
        /// Přepíše obsah textury pixely z kresby.
        /// </summary>
        /// <param name="scratch">Pracovní pole o velikosti šířka × výška — volající ho drží, aby se nealokovalo při každém nahrání.</param>
        /// <param name="premultiplied">
        /// Nechat alfu předvynásobenou (bez <see cref="ToStraight"/>) — pro textury,
        /// které míchá aditivní shader záře stejně jako MonoGame.
        /// </param>
        public static void Upload(Texture2D texture, Rgba[] pixels, int width, int height, Color32[] scratch, bool premultiplied = false)
        {
            for (int y = 0; y < height; y++)
            {
                int source = y * width;
                int target = (height - 1 - y) * width;
                for (int x = 0; x < width; x++)
                {
                    var pixel = pixels[source + x];
                    scratch[target + x] = premultiplied ? new Color32(pixel.R, pixel.G, pixel.B, pixel.A) : ToStraight(pixel);
                }
            }

            texture.SetPixels32(scratch);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }
    }
}
