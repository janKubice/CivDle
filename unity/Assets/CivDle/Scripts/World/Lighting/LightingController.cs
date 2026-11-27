#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CivDle.World.Lighting
{
    /// <summary>
    /// Denní světlo a záře scény (docs/unity/02-architektura.md §7.5) — obdoba
    /// MonoGame <c>SceneComposer</c>: scéna se násobí barvou světla
    /// (<see cref="DayNightCycle.LightColor"/>), světlá místa se rozlijí
    /// (Bloom) a okraje se jemně sevřou (vinětace).
    ///
    /// <para><b>Global Light 2D místo násobícího obdélníku.</b> Všechno ve
    /// světě kreslí výchozí lit materiál 2D rendereru (terén, budovy, sítě),
    /// takže je globální světlo vynásobí stejně jako MonoGame. Záře (aditivní
    /// shader) a popisky UI světlo neovlivní — v noci tak svítí, co svítit má.
    /// Násobení barev je v lineárním prostoru totéž co v gama (mocnina je
    /// multiplikativní), takže den, zlatá hodina i noc vyjdou jako dřív —
    /// barva světla se jen musí převést do lineárního prostoru.</para>
    ///
    /// <para><b>Bloom</b> je URP efekt, ne čtvrtá mocnina zmenšeniny jako
    /// v MonoGame — síla jde dál z <see cref="DayNightCycle.BloomStrength"/>,
    /// práh a rozptyl jsou první nastavení ke kontrolnímu bodu vzhledu A.</para>
    /// </summary>
    public sealed class LightingController : IDisposable
    {
        /// <summary>Kolikrát se síla záře z MonoGame (0,10–0,26) násobí pro URP Bloom.</summary>
        public const float BloomScale = 3f;

        /// <summary>Práh záře (lineární jas) — září jen světlá místa: sníh, voda na slunci, okna.</summary>
        public const float BloomThreshold = 0.8f;

        /// <summary>
        /// Práh záře v hluboké noci: okna a lampy na tmavé zemi mají lineární
        /// jas kolem 0,7–0,9 a s denním prahem by se nerozlila jen ta
        /// nejjasnější. Níž ne — louže světla by se rozlily do mlhy přes celé
        /// město. Ve dne zůstává vysoký, ať nezáří tráva.
        /// </summary>
        public const float NightBloomThreshold = 0.68f;

        /// <summary>Jemné sevření okraje (MonoGame <c>VignetteRenderer</c>).</summary>
        public const float VignetteIntensity = 0.22f;

        /// <summary>
        /// Kontrast barevného ladění (URP Color Adjustments, −100 až 100).
        /// Paleta pixel artu je měkká a pod násobením světlem dne zešedne —
        /// trocha kontrastu vrátí stínům hloubku a střechám tvar.
        /// </summary>
        public const float GradeContrast = 14f;

        /// <summary>Sytost barevného ladění (−100 až 100): tráva zelená, ne olivová; noc modrá, ne šedá.</summary>
        public const float GradeSaturation = 16f;

        /// <summary>
        /// Expozice (EV). Scéna násobená světlem dne vychází spíš tmavá (průměrný
        /// jas kolem čtvrtiny); o desetinu clony světlejší působí jako slunný den.
        /// </summary>
        public const float GradeExposure = 0.12f;

        private readonly GameObject _root;
        private readonly Light2D _sun;
        private readonly Volume _volume;
        private readonly VolumeProfile _profile;
        private readonly Bloom _bloom;
        private readonly ColorAdjustments _grade;

        public LightingController(Transform parent, Camera camera)
        {
            _root = new GameObject("Lighting");
            _root.transform.SetParent(parent, worldPositionStays: false);

            _sun = _root.AddComponent<Light2D>();
            _sun.lightType = Light2D.LightType.Global;
            _sun.intensity = 1f;
            _sun.color = Color.white;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "CivDle lighting (runtime)";
            _profile.hideFlags = HideFlags.DontSave;
            _bloom = _profile.Add<Bloom>(overrides: true);
            _bloom.threshold.Override(BloomThreshold);
            _bloom.scatter.Override(0.6f);
            _bloom.intensity.Override(0f);
            var vignette = _profile.Add<Vignette>(overrides: true);
            vignette.intensity.Override(VignetteIntensity);
            vignette.smoothness.Override(0.5f);

            // Barevné ladění: stejné pro celou hru i fotky (data řídí světlo
            // dne, tohle je „film", přes který se na svět díváme).
            _grade = _profile.Add<ColorAdjustments>(overrides: true);
            _grade.contrast.Override(GradeContrast);
            _grade.saturation.Override(GradeSaturation);
            _grade.postExposure.Override(GradeExposure);

            _volume = _root.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.sharedProfile = _profile;

            // Bez zapnutého post-processingu kamery by Bloom ani vinětace nebyly vidět.
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }

        /// <summary>Barva světla, která se právě použila (testy).</summary>
        public Color32 LightColor { get; private set; } = new Color32(255, 255, 255, 255);

        /// <summary>Síla záře, která se právě použila (testy).</summary>
        public float BloomIntensity => _bloom.intensity.value;

        /// <summary>
        /// Barevné ladění zapnuté (výchozí). Testy světla ho vypínají, aby
        /// měřily jen násobení barvou dne.
        /// </summary>
        public bool Grading
        {
            get => _grade.active;
            set => _grade.active = value;
        }

        /// <summary>Srovná světlo s denní dobou simulace (jednou za snímek).</summary>
        /// <param name="timeOfDay01">Denní doba pro kreslení (průlet po bráně kreslí noc).</param>
        public void Present(Simulation simulation, GameContent content, double timeOfDay01)
        {
            var light = DayNightCycle.LightColor(timeOfDay01, content.Gameplay.DayNight, simulation.CurrentSeason, content.Atmosphere);
            var color = new Color32(light.R, light.G, light.B, 255);
            var shown = LightColor;
            if (color.r != shown.r || color.g != shown.g || color.b != shown.b)
            {
                LightColor = color;

                // Light2D násobí barvou tak, jak je — v lineárním prostoru. Barva
                // z DayNightCycle je gama (jako v MonoGame), proto se převede:
                // bez převodu vyšla noc na 75 % jasu místo 56 %.
                _sun.color = ((Color)color).linear;
            }

            _bloom.intensity.value = DayNightCycle.BloomStrength(timeOfDay01) * BloomScale;
            _bloom.threshold.value = Mathf.Lerp(BloomThreshold, NightBloomThreshold, DayNightCycle.NightFactor(timeOfDay01));
        }

        public void Dispose()
        {
            UnityObjects.Release(_root);
            UnityObjects.Release(_profile);
        }
    }
}
