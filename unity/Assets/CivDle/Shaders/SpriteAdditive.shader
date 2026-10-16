// Aditivní sprite pro záři (noční město z výšky, později lampy a ohně).
//
// Počítá jako MonoGame BlendState.Additive nad předvynásobenými daty:
// barva = textura × barva vrcholu (po složkách, včetně alfy), k obrazu se
// přičte rgb × a. Textury a barvy, které sem jdou, se proto NEpřevádějí na
// přímou alfu — zůstávají předvynásobené jako v kresbě.
//
// Bez LightMode tagu (SRPDefaultUnlit): vykreslí ho 2D renderer URP i běžný
// renderer. Světlo 2D na záři nepůsobí — záře je zdroj světla, ne povrch.
//
// _Intensity násobí přičítané světlo: sítě upečené jednou na plnou noc
// (okna, lampy) tak dostanou hloubku noci bez překreslení
// (MaterialPropertyBlock na rendereru, viz ChunkMeshLayer.SetIntensity).
//
// Mihotání oken: obdélník s fází v TEXCOORD1 (x = fáze, y = 1) mění jas
// vlnami NightLightsPainter.Flicker podle globálního času animací
// _CivDleTime. Upečený je stálý jas 0,78; vrchol se násobí poměrem
// (jas / 0,78) převedeným do lineárního prostoru (^2,2), stejně jako
// QuadBatch.AdditiveColor převádí alfu. _Flicker (0–1) mihotání zapíná —
// z dálky ho nejde poznat.
Shader "CivDle/SpriteAdditive"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        _Intensity ("Intensity", Float) = 1
        _Flicker ("Flicker", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend One One
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 flicker : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half _Intensity;
                half _Flicker;
            CBUFFER_END

            // Čas animací (jako dřív mihotání: běží i při pauze) — nastavuje NightLightsSync.
            float _CivDleTime;

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color;
                output.uv = input.uv;

                // Vzorec NightLightsPainter.Flicker (při změně upravit obojí).
                float phase = input.flicker.x;
                float wave = 0.78 + 0.16 * sin(_CivDleTime * 0.35 + phase)
                    + 0.06 * sin(_CivDleTime * 1.9 + phase * 2.3);
                float ratio = pow(saturate(wave) / 0.78, 2.2);
                output.color.a *= lerp(1.0, ratio, input.flicker.y * _Flicker);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                return half4(color.rgb * (color.a * _Intensity), 0);
            }
            ENDHLSL
        }
    }
}
