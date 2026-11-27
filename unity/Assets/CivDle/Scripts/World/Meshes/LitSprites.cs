#nullable enable
using System;
using UnityEngine;

namespace CivDle.World.Meshes
{
    /// <summary>
    /// Osvětlený sprite materiál 2D rendereru pro všechno, co svět vytváří za
    /// běhu (terén, budovy, sítě).
    ///
    /// <para><b>Proč ne výchozí materiál <see cref="SpriteRenderer"/>:</b>
    /// v editoru je jím Sprite-Lit-Default z URP, v hotové hře ale v buildu
    /// chybí — žádný asset ho neodkazuje, protože sprity i sítě vznikají až za
    /// běhu — a nový <see cref="SpriteRenderer"/> dostane neosvětlený
    /// Sprites-Default. Global Light 2D pak nic nenasvítí: hotová hra neměla
    /// noc, zlatou hodinu ani atmosféru světů, v editoru přitom všechno sedělo
    /// (nalezeno 3. 11. 2026 na fotkách do obchodu). Shader drží build
    /// v seznamu vždy přibalených (CivDle ▸ Nastavit projekt).</para>
    ///
    /// <para>Jeden sdílený materiál pro celou hru, jako výchozí materiál
    /// Unity — textura jde přes sprite nebo kopii materiálu
    /// (<see cref="WorldMaterials.For"/>), tenhle se nikdy nemění.</para>
    /// </summary>
    public static class LitSprites
    {
        /// <summary>Jméno shaderu (URP, Shaders/2D/Sprite-Lit-Default.shader).</summary>
        public const string ShaderName = "Universal Render Pipeline/2D/Sprite-Lit-Default";

        /// <summary>
        /// Shader terénu (Assets/CivDle/Shaders/TerrainLit.shader): totéž světlo,
        /// ale dlaždice se kreslí s organickými hranicemi místo ostrých čtverců.
        /// </summary>
        public const string TerrainShaderName = "CivDle/TerrainLit";

        private static Material? _material;
        private static Material? _terrain;

        /// <summary>
        /// Sdílený materiál chunků terénu. Chce texturu s prstencem sousedních
        /// dlaždic (<c>TerrainChunkBaker.BakePadded</c>).
        /// </summary>
        public static Material Terrain
        {
            get
            {
                if (_terrain == null)
                {
                    var shader = Shader.Find(TerrainShaderName)
                        ?? throw new InvalidOperationException($"Chybí shader {TerrainShaderName} — spusť CivDle ▸ Nastavit projekt.");
                    _terrain = new Material(shader) { name = "CivDle terrain", hideFlags = HideFlags.DontSave };
                }

                return _terrain;
            }
        }

        /// <summary>Sdílený osvětlený materiál (založí se při prvním použití).</summary>
        public static Material Material
        {
            get
            {
                if (_material == null)
                {
                    var shader = Shader.Find(ShaderName)
                        ?? throw new InvalidOperationException($"Chybí shader {ShaderName} — spusť CivDle ▸ Nastavit projekt.");
                    _material = new Material(shader) { name = "CivDle lit sprite", hideFlags = HideFlags.DontSave };
                }

                return _material;
            }
        }
    }
}
