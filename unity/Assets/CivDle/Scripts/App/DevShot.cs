#nullable enable
using System.Collections;
using System.IO;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Kontrolní snímek obrazovky (<c>--shot soubor</c>): po zadaném počtu
    /// snímků vyfotí, co je na obrazovce, uloží PNG a ukončí hru.
    ///
    /// <para>Slouží k vizuální kontrole převodu (porovnání s MonoGame verzí,
    /// kontrolní body vzhledu). Plné focení do obchodu s vlastním rozlišením
    /// a bez HUD přijde ve fázi F7 (<c>--capture</c>).</para>
    /// </summary>
    public static class DevShot
    {
        public static IEnumerator Take(string path, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                yield return null;
            }

            yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(path, texture.EncodeToPNG());
                Debug.Log($"CivDle: snímek {texture.width}×{texture.height} → {path}");
            }
            finally
            {
                Object.Destroy(texture);
            }

            yield return null;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(0);
#endif
        }
    }
}
