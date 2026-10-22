#nullable enable
using System.IO;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Snímky z textur: přečtení render textury do obrázku, složení vrstvy UI
    /// přes scénu a uložení PNG. Společné pro sdílecí kartu, fotky do obchodu
    /// a video (F7).
    ///
    /// <para>Čte se synchronně (<c>ReadPixels</c>) — snímek je jednorázová
    /// akce hráče nebo nástroje, ne smyčka, a čekání na GPU o snímek dýl by
    /// jen přidalo stav.</para>
    /// </summary>
    public static class FrameImage
    {
        /// <summary>Barva pod scénou i pod proužkem — obloha, než se něco nakreslí (MonoGame <c>ShareCard</c>).</summary>
        public static readonly Color32 Background = new Color32(16, 22, 28, 255);

        /// <summary>Nová render textura v sRGB (bajty v PNG = to, co je vidět na obrazovce).</summary>
        public static RenderTexture NewTarget(int width, int height, bool depth = true) =>
            new RenderTexture(width, height, depth ? 24 : 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);

        /// <summary>Uvolní render texturu (i rozpracovanou, i null).</summary>
        public static void Release(RenderTexture? target)
        {
            if (target == null)
            {
                return;
            }

            target.Release();
            World.UnityObjects.Release(target);
        }

        /// <summary>Přečte render texturu do pixelů (řádek 0 = spodní, jako v Unity).</summary>
        public static Color32[] Read(RenderTexture source)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = source;
            var image = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                image.Apply();
                return image.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                World.UnityObjects.Release(image);
            }
        }

        /// <summary>
        /// Karta: scéna nahoře (výška <paramref name="sceneHeight"/>), pod ní pás
        /// pozadí, přes všechno vrstva UI s předvynásobenou alfou (tak ji kreslí
        /// panel do textury). Rozměry vrstvy = rozměry karty.
        /// </summary>
        public static Color32[] Compose(Color32[] scene, int width, int sceneHeight, Color32[]? overlay, int height)
        {
            var card = new Color32[width * height];
            int band = height - sceneHeight; // řádky pod scénou (řádek 0 je spodní)
            for (int i = 0; i < band * width; i++)
            {
                card[i] = Background;
            }

            System.Array.Copy(scene, 0, card, band * width, System.Math.Min(scene.Length, sceneHeight * width));
            if (overlay != null)
            {
                for (int i = 0; i < card.Length && i < overlay.Length; i++)
                {
                    var top = overlay[i];
                    if (top.a == 0)
                    {
                        continue;
                    }

                    float keep = 1f - top.a / 255f;
                    var bottom = card[i];
                    card[i] = new Color32(
                        (byte)System.Math.Min(255f, top.r + bottom.r * keep),
                        (byte)System.Math.Min(255f, top.g + bottom.g * keep),
                        (byte)System.Math.Min(255f, top.b + bottom.b * keep),
                        255);
                }
            }

            return card;
        }

        /// <summary>Uloží pixely jako PNG (složku založí); vrací cestu.</summary>
        public static string SavePng(Color32[] pixels, int width, int height, string path)
        {
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                image.SetPixels32(pixels);
                image.Apply();
                string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(path, image.EncodeToPNG());
                return path;
            }
            finally
            {
                World.UnityObjects.Release(image);
            }
        }
    }
}
