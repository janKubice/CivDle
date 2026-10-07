#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CivDle.World.Meshes
{
    /// <summary>
    /// Materiály pro sítě světa (silnice, porost, překryvy): výchozí sprite
    /// materiál 2D rendereru s texturou stránky atlasu.
    ///
    /// <para>Proč výchozí sprite materiál a ne vlastní shader: sítě se pak
    /// chovají jako <see cref="SpriteRenderer"/> — míchají stejně, ve F4 je
    /// stejně nasvítí Global Light 2D, a v buildu nic nechybí (materiál
    /// používá každý sprite, takže ho build vždycky obsahuje). Výchozí
    /// materiál se zjistí z dočasného <see cref="SpriteRenderer"/>, ne podle
    /// jména shaderu.</para>
    /// </summary>
    public sealed class WorldMaterials : IDisposable
    {
        /// <summary>Jméno shaderu záře (Assets/CivDle/Shaders/SpriteAdditive.shader).</summary>
        public const string AdditiveShader = "CivDle/SpriteAdditive";

        /// <summary>Jméno shaderu násobení (Assets/CivDle/Shaders/SpriteMultiply.shader).</summary>
        public const string MultiplyShader = "CivDle/SpriteMultiply";

        private readonly Dictionary<Texture, Material> _byTexture = new Dictionary<Texture, Material>();
        private readonly Dictionary<Texture, Material> _additiveByTexture = new Dictionary<Texture, Material>();
        private Material? _base;
        private Material? _additive;
        private Material? _multiply;

        /// <summary>
        /// Výchozí sprite materiál bez vlastní textury — pro kusy, které dostávají
        /// texturu přes <see cref="MaterialPropertyBlock"/> (pohled z výšky).
        /// </summary>
        public Material Sprite => Base;

        /// <summary>
        /// Aditivní záře nad předvynásobenými daty (MonoGame <c>BlendState.Additive</c>).
        /// Shader drží build v seznamu vždy přibalených (nastavení projektu).
        /// </summary>
        public Material Additive
        {
            get
            {
                if (_additive == null)
                {
                    var shader = Shader.Find(AdditiveShader)
                        ?? throw new InvalidOperationException($"Chybí shader {AdditiveShader} — spusť CivDle ▸ Nastavit projekt.");
                    _additive = new Material(shader) { name = "CivDle additive", hideFlags = HideFlags.DontSave };
                }

                return _additive;
            }
        }

        /// <summary>
        /// Násobení obrazu (MonoGame <c>MultiplyBlend</c>) — papír z výšky.
        /// Textura jde přes <see cref="MaterialPropertyBlock"/>.
        /// </summary>
        public Material Multiply
        {
            get
            {
                if (_multiply == null)
                {
                    var shader = Shader.Find(MultiplyShader)
                        ?? throw new InvalidOperationException($"Chybí shader {MultiplyShader} — spusť CivDle ▸ Nastavit projekt.");
                    _multiply = new Material(shader) { name = "CivDle multiply", hideFlags = HideFlags.DontSave };
                }

                return _multiply;
            }
        }

        /// <summary>Materiál s danou texturou (jeden na texturu, sdílený všemi sítěmi).</summary>
        public Material For(Texture texture)
        {
            if (_byTexture.TryGetValue(texture, out var material))
            {
                return material;
            }

            material = new Material(Base) { name = "CivDle " + texture.name, mainTexture = texture, hideFlags = HideFlags.DontSave };
            _byTexture[texture] = material;
            return material;
        }

        /// <summary>Aditivní materiál s danou texturou (světla, záře) — jeden na texturu.</summary>
        public Material AdditiveFor(Texture texture)
        {
            if (_additiveByTexture.TryGetValue(texture, out var material))
            {
                return material;
            }

            material = new Material(Additive) { name = "CivDle additive " + texture.name, mainTexture = texture, hideFlags = HideFlags.DontSave };
            _additiveByTexture[texture] = material;
            return material;
        }

        public void Dispose()
        {
            foreach (var material in _byTexture.Values)
            {
                UnityObjects.Release(material);
            }

            foreach (var material in _additiveByTexture.Values)
            {
                UnityObjects.Release(material);
            }

            _byTexture.Clear();
            _additiveByTexture.Clear();
            UnityObjects.Release(_additive);
            _additive = null;
            UnityObjects.Release(_multiply);
            _multiply = null;
        }

        private Material Base
        {
            get
            {
                if (_base == null)
                {
                    var probe = new GameObject("CivDle material probe") { hideFlags = HideFlags.HideAndDontSave };
                    _base = probe.AddComponent<SpriteRenderer>().sharedMaterial;
                    UnityObjects.Release(probe);
                }

                return _base;
            }
        }
    }
}
