// Násobení obrazu (MonoGame DayNightCycle.MultiplyBlend): cíl × (textura ×
// barva vrcholu). Bílá nechá obraz být, tmavší ho „ušpiní" — papír z výšky
// (ParchmentOverlay) leží na mapě jako povrch, ne jako průsvitná fólie.
//
// Násobení v lineárním prostoru je totéž co v gama (mocnina je
// multiplikativní), takže vyjde jako v MonoGame.
//
// Bez LightMode tagu (SRPDefaultUnlit) a bez světla 2D: násobí se už
// osvětlená zem, a protože násobení je komutativní, je to totéž, jako kdyby
// papír ležel pod světlem.
Shader "CivDle/SpriteMultiply"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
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

        Blend DstColor Zero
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
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }
    }
}
