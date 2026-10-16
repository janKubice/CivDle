#nullable enable
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace CivDle.World.Lighting
{
    /// <summary>
    /// Tilt-shift fotorežimu (docs/unity/04-roadmapa.md, F4 bod 8; MonoGame
    /// <c>TiltShift</c>) jako renderer feature 2D rendereru: celoobrazovkový
    /// průchod se shaderem <c>CivDle/TiltShift</c> po post-processingu. Mimo
    /// fotorežim se průchod <b>vůbec nezařadí</b> — žádný blit navíc.
    ///
    /// <para><b>Proč statický stav (<see cref="Active"/>):</b> renderer feature
    /// vyrábí URP z assetu rendereru, ne hra — nedá se jí nic předat
    /// konstruktorem. Zapíná ho jediné místo (herní scéna podle fotorežimu)
    /// a čte jen tahle třída.</para>
    ///
    /// <para>Do assetu <c>Renderer2D</c> ji přidá <c>CivDle ▸ Nastavit projekt</c>.</para>
    /// </summary>
    public sealed class TiltShiftFeature : ScriptableRendererFeature
    {
        /// <summary>Jméno shaderu (Assets/CivDle/Shaders/TiltShift.shader).</summary>
        public const string ShaderName = "CivDle/TiltShift";

        [SerializeField]
        private Shader? _shader;

        private Material? _material;
        private TiltShiftPass? _pass;

        /// <summary>Nastavení tilt-shiftu; <c>null</c> = vypnuto (mimo fotorežim).</summary>
        public static TiltShiftOptions? Active { get; set; }

        /// <summary>Shader průchodu (nastavuje nastavení projektu).</summary>
        public Shader? Shader
        {
            get => _shader;
            set => _shader = value;
        }

        /// <inheritdoc />
        public override void Create()
        {
            _pass = new TiltShiftPass();
            if (_shader == null)
            {
                _shader = Shader.Find(ShaderName);
            }

            if (_material == null && _shader != null)
            {
                _material = CoreUtils.CreateEngineMaterial(_shader);
            }
        }

        /// <inheritdoc />
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (Active is not { HasEffect: true } options || _material == null || _pass == null
                || renderingData.cameraData.cameraType != CameraType.Game)
            {
                return;
            }

            _pass.Setup(_material, options);
            renderer.EnqueuePass(_pass);
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        /// <summary>Jeden blit hotového obrazu přes shader tilt-shiftu.</summary>
        private sealed class TiltShiftPass : ScriptableRenderPass
        {
            /// <summary>Poloměr rozostření při plné síle (podíl výšky obrazu) — zhruba osmina rozlišení MonoGame.</summary>
            private const float Radius = 0.0065f;

            private static readonly int TiltShiftId = Shader.PropertyToID("_TiltShift");
            private static readonly int PunchId = Shader.PropertyToID("_TiltPunch");
            private static readonly int RadiusId = Shader.PropertyToID("_TiltRadius");

            private Material? _material;

            public TiltShiftPass()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material, TiltShiftOptions options)
            {
                _material = material;
                material.SetVector(TiltShiftId, new Vector4(options.FocusCenter, options.FocusHalfHeight, options.Falloff, options.Strength));
                material.SetFloat(PunchId, options.Punch);
                material.SetFloat(RadiusId, Radius);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (_material == null || resources.isActiveTargetBackBuffer)
                {
                    return;
                }

                var source = resources.activeColorTexture;
                var description = renderGraph.GetTextureDesc(source);
                description.name = "CivDle tilt-shift";
                description.clearBuffer = false;
                var destination = renderGraph.CreateTexture(description);
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0), "CivDle tilt-shift");
                resources.cameraColor = destination;
            }
        }
    }
}
