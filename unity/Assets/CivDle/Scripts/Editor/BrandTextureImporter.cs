#nullable enable
using UnityEditor;
using UnityEngine;

namespace CivDle.Editor
{
    /// <summary>
    /// Import obrázků značky (<c>Resources/Brand</c>: znak hry, logo studia):
    /// bez komprese a v původní velikosti, s mipmapami pro zmenšení. Výchozí
    /// import by je zkomprimoval (DXT) a zaokrouhlil na mocninu dvou - logo na
    /// úvodní obrazovce by mělo rozmazané hrany a artefakty.
    /// </summary>
    public sealed class BrandTextureImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Brand/"))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 4096;
        }
    }
}
