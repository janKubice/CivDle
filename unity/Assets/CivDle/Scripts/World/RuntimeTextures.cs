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
    /// §7.1). Alfa se nepředvynásobuje — sprite materiály Unity míchají
    /// s přímou alfou a kresba ji tak i ukládá.</para>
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
        /// Přepíše obsah textury pixely z kresby.
        /// </summary>
        /// <param name="scratch">Pracovní pole o velikosti šířka × výška — volající ho drží, aby se nealokovalo při každém nahrání.</param>
        public static void Upload(Texture2D texture, Rgba[] pixels, int width, int height, Color32[] scratch)
        {
            for (int y = 0; y < height; y++)
            {
                int source = y * width;
                int target = (height - 1 - y) * width;
                for (int x = 0; x < width; x++)
                {
                    var pixel = pixels[source + x];
                    scratch[target + x] = new Color32(pixel.R, pixel.G, pixel.B, pixel.A);
                }
            }

            texture.SetPixels32(scratch);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }
    }
}
