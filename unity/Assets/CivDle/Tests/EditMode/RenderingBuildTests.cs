#nullable enable
using CivDle.World.Meshes;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Shadery, které svět hledá podle jména, musí být i v hotové hře. V editoru
    /// jsou vždycky, takže chybu pozná až build — 3. 11. 2026 v něm chyběl
    /// osvětlený sprite URP a hotová hra neměla noc ani zlatou hodinu, zatímco
    /// v editoru všechno sedělo. Tenhle test ji chytí bez buildu.
    /// </summary>
    public sealed class RenderingBuildTests
    {
        [TestCase(LitSprites.ShaderName)]
        [TestCase(LitSprites.TerrainShaderName)]
        [TestCase(WorldMaterials.AdditiveShader)]
        [TestCase(WorldMaterials.MultiplyShader)]
        public void AShaderLookedUpByNameShipsWithTheBuild(string name)
        {
            var shader = Shader.Find(name);
            Assert.IsNotNull(shader, name);

            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var list = graphics.FindProperty("m_AlwaysIncludedShaders");
            bool present = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                present |= list.GetArrayElementAtIndex(i).objectReferenceValue == shader;
            }

            Assert.IsTrue(present, $"{name} není mezi vždy přibalenými shadery — v hotové hře by chyběl");
        }

        [Test]
        public void WorldMeshesAndSpritesAreLitByTheDaylight()
        {
            using var materials = new WorldMaterials();

            Assert.AreEqual(LitSprites.ShaderName, LitSprites.Material.shader.name);
            Assert.AreEqual(LitSprites.ShaderName, materials.Sprite.shader.name, "sítě (silnice, porost) se nasvítí jako sprity");
        }
    }
}
