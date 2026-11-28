// Terén s organickými hranicemi (vizuál 2026-11, „hra hezčí").
//
// Chunk terénu je textura 1 texel = 1 dlaždice (TerrainChunkBaker) a dřív se
// kreslila bodově: každá dlaždice byl ostrý čtverec, hranice biomů i pobřeží
// šly po mřížce. Tady se dlaždice dál nekreslí jako čtverec, ale jako „pixel
// art" o _Subdiv × _Subdiv bodech: každý bod si vybere barvu nejbližší
// dlaždice po zvlnění (domain warp) šumem ze souřadnic světa. Hranice se
// zvlní do organických tvarů, vnitřek dlaždice zůstane její barvou, paleta
// se nemíchá (žádné rozmazání) a k tomu jemné zrno.
//
// Textura má prstenec sousedních dlaždic (TerrainChunkBaker.BakePadded),
// sprite ukazuje jen vnitřek — zvlnění tak sahá k sousedům i přes šev chunku.
//
// Z dálky (dlaždice pod pár pixely obrazovky) by šum jen mihotal, proto se
// zvlnění i zrno podle velikosti dlaždice na obrazovce plynule vypne.
//
// Voda (alfa TerrainChunkBaker.WaterAlpha): hladina je vždy plynulé prolnutí
// vodních texelů (hloubka a pěna bez čtverců) a tvar pobřeží dává prolnutá
// maska vody s prahem — břeh jde šikmo a oble, ne po schodech dlaždic.
//
// Osvětlení je stejné jako u Sprite-Lit-Default (Global Light 2D: den, noc,
// zlatá hodina), jen místo jednoho vzorku textury se počítá barva výše.
Shader "CivDle/TerrainLit"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _Subdiv("Body na dlaždici", Float) = 8
        _Warp("Zvlnění hranic", Float) = 0.6
        _Grain("Zrno", Float) = 0.045

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex Vertex
            #pragma fragment Fragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                float2 world : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_TexelSize;
                float _Subdiv;
                float _Warp;
                float _Grain;
            CBUFFER_END

            // Hash bez textury (stejný výsledek na každé grafice, žádný asset navíc).
            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings Vertex(Attributes input)
            {
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.world = TransformObjectToWorld(input.positionOS).xy;
                return o;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 size = _MainTex_TexelSize.zw;
                float2 t = input.uv * size;

                // Kolik pixelů obrazovky má dlaždice: pod ~6 px detail vypnout (mihotal by).
                float2 dt = fwidth(t);
                float tilePixels = 1.0 / max(max(dt.x, dt.y), 1e-5);
                float detail = saturate((tilePixels - 6.0) / 10.0);

                // Bod pixel artu (světové souřadnice: 1 jednotka = 1 dlaždice) a jeho
                // střed v souřadnicích textury — stejná mřížka bodů přes všechny chunky.
                float2 cell = floor(input.world * _Subdiv);
                float2 tq = (floor(t * _Subdiv) + 0.5) / _Subdiv;
                float2 sub = (cell + 0.5) / _Subdiv;

                // Zvlnění: plynulý šum (tvary hranic) + trocha šumu po bodech (zubatost pixel artu).
                float2 warp = float2(ValueNoise(sub * 1.7 + 17.0), ValueNoise(sub * 1.7 + 51.0)) - 0.5;
                warp += (float2(Hash(cell), Hash(cell + 91.0)) - 0.5) * 0.3;
                float2 p = tq + warp * (_Warp * detail);

                // Čtyři texely kolem zvlněného bodu: z nich se skládá voda i pobřeží.
                float2 b = p - 0.5;
                float2 b0 = floor(b);
                float2 bf = b - b0;
                float2 lo = clamp(b0, 0.0, size - 1.0);
                float2 hi = clamp(b0 + 1.0, 0.0, size - 1.0);
                half4 c00 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (lo + 0.5) / size);
                half4 c10 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (float2(hi.x, lo.y) + 0.5) / size);
                half4 c01 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (float2(lo.x, hi.y) + 0.5) / size);
                half4 c11 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (hi + 0.5) / size);

                // Váhy prolnutí a které z texelů jsou voda (značka v alfě).
                float4 w = float4((1.0 - bf.x) * (1.0 - bf.y), bf.x * (1.0 - bf.y), (1.0 - bf.x) * bf.y, bf.x * bf.y);
                float4 wet = step(float4(c00.a, c10.a, c01.a, c11.a), 0.999);
                float water = dot(w, wet);

                // Pobřeží: plynulá maska vody s prahem — hrana jde šikmo a oble
                // (jako marching squares), ne po schodech celých dlaždic. Práh
                // se trochu chvěje šumem, ať břeh není rýsovaný pravítkem.
                float shore = 0.5 + (ValueNoise(sub * 3.1 + 7.0) - 0.5) * 0.22 * detail;
                bool isWater = water > shore;

                half4 c;
                if (isWater)
                {
                    // Hladina: prolnutí jen vodních texelů — hloubka i pěna
                    // u břehu přejdou plynule, bez čtverců světlejší vody.
                    float4 ww = w * wet;
                    c = (c00 * ww.x + c10 * ww.y + c01 * ww.z + c11 * ww.w) / max(dot(ww, float4(1.0, 1.0, 1.0, 1.0)), 1e-4);
                }
                else
                {
                    // Souš: dlaždice nejbližší ke zvlněnému bodu (organické hranice
                    // biomů, ostrý pixel art). Padne-li na vodu, vezme se nejbližší souš.
                    float2 texel = clamp(floor(p), 0.0, size - 1.0);
                    c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (texel + 0.5) / size);
                    if (c.a < 0.999)
                    {
                        float4 dry = w * (1.0 - wet);
                        float best = max(max(dry.x, dry.y), max(dry.z, dry.w));
                        c = dry.x >= best ? c00 : dry.y >= best ? c10 : dry.z >= best ? c01 : c11;
                    }
                }

                // Zrno: drobné světlejší a tmavší body, jako ručně kreslená zem
                // (na hladině slabší). Alfa nese jen značku vody — kreslí se neprůhledně.
                c.rgb *= 1.0 + (Hash(cell + 7.0) - 0.5) * (_Grain * detail * (isWater ? 0.4 : 1.0));
                c.a = 1.0;

                const half4 main = input.color * c;
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);
                return CombinedShapeLightShared(surfaceData, inputData);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/2D/Sprite-Lit-Default"
}
