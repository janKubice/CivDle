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
Shader "CivDle/SpriteAdditive"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        _Intensity ("Intensity", Float) = 1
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
            CBUFFER_END

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color;
                output.uv = input.uv;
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
