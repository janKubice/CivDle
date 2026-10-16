// Tilt-shift fotorežimu (MonoGame TiltShift): pruh ostrosti napříč obrazem,
// nad ním a pod ním rozostření — město jako model na stole — a „punch",
// jemné zesílení kontrastu jako lak na modelu.
//
// Celoobrazovkový průchod (Blitter): _BlitTexture je hotový obraz kamery.
// Křivka rozostření je táž jako TiltShiftOptions.BlurAt v CivDle.Logic
// (hladký nástup za pruhem); MonoGame míchal zmenšeniny po pruzích, tady
// se vzorkuje dvěma kruhy kolem pixelu. Punch = lerp(c, c², síla) v gama
// prostoru, jako MonoGame „částečné násobení" nad hotovou scénou.
Shader "CivDle/TiltShift"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        Cull Off
        ZTest Always

        Pass
        {
            Name "TiltShift"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // x = střed pruhu (0 nahoře), y = půl výšky pruhu, z = náběh, w = síla.
            float4 _TiltShift;
            float _TiltPunch;
            // Poloměr rozostření při plné síle (podíl výšky obrazu).
            float _TiltRadius;

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                float distance = abs((1.0 - uv.y) - _TiltShift.x) - _TiltShift.y;
                float t = saturate(distance / max(0.0001, _TiltShift.z));
                float blur = distance > 0.0 ? t * t * (3.0 - 2.0 * t) * _TiltShift.w : 0.0;
                if (blur > 0.002)
                {
                    float2 radius = float2(_TiltRadius * _ScreenParams.y / _ScreenParams.x, _TiltRadius) * blur;
                    half4 sum = color;
                    [unroll]
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * 0.78539816;
                        float2 direction = float2(cos(angle), sin(angle));
                        sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + direction * radius);
                        sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + direction * radius * 0.5);
                    }

                    color = sum / 17.0;
                }

                half3 gamma = LinearToSRGB(color.rgb);
                gamma = lerp(gamma, gamma * gamma, _TiltPunch);
                color.rgb = SRGBToLinear(gamma);
                return color;
            }
            ENDHLSL
        }
    }
}
