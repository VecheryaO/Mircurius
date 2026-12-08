// Неосвещённый шейдер карты: цвет вершин с множителем яркости (для свечения через Bloom),
// суша по маске побережья, бумага для светлых стилей и украшения (роза ветров и т. п.).
Shader "Mircurius/Unlit Vertex Color"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 1
        _LandRelief ("Land relief", 2D) = "white" {}
        _CoastDistance ("Coast distance", 2D) = "white" {}
        _WorldWidth ("Projected world width", Float) = 1
        _Paper ("Paper", 2D) = "white" {}
        _PaperTiles ("Paper tiles across the world", Float) = 8
        _PaperAmount ("Paper amount", Float) = 1
        _MainTex ("Decor", 2D) = "white" {}
        _Style ("Land style (0 night, 1 paper)", Float) = 0
        _LandTint ("Land tint", Color) = (1,1,1,1)
        _Ink ("Coast ink", Color) = (0,0,0,1)
        _Shallow ("Shallow water tint", Color) = (0,0,0,0)
        _ShallowWidth ("Shallow band width", Float) = 0.2
        _Ripples ("Water lines (amount, count)", Vector) = (0,0,0,0)
        _ReliefAmount ("Relief shading", Float) = 1
        _ReliefBase ("Relief base brightness", Float) = 0.3
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst blend", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ LAND_RELIEF PAPER DECOR
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _WorldWidth;
                float _PaperTiles;
                float _PaperAmount;
                float _Style;
                half4 _LandTint;
                half4 _Ink;
                half4 _Shallow;
                float _ShallowWidth;
                float4 _Ripples;
                float _ReliefAmount;
                float _ReliefBase;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            TEXTURE2D(_LandRelief);
            SAMPLER(sampler_LandRelief);
            TEXTURE2D(_CoastDistance);
            SAMPLER(sampler_CoastDistance);
            TEXTURE2D(_Paper);
            SAMPLER(sampler_Paper);
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 atlasUV : TEXCOORD0;
                float2 paperUV : TEXCOORD1;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color;
                #if defined(DECOR)
                    o.atlasUV = i.uv;
                #else
                    o.atlasUV = i.positionOS.xy * float2(1.0, 2.0) / _WorldWidth + 0.5;
                #endif
                // Бумага привязана к миру: целое число плиток на оборот, поэтому копии карты стыкуются без шва.
                o.paperUV = i.positionOS.xy / _WorldWidth * _PaperTiles;
                return o;
            }

            half3 PaperAt(float2 uv)
            {
                // Два масштаба одной бумаги (текстура зеркалится) — повтор пятен незаметен.
                // Крупный масштаб тоже кратен обороту мира, так что шва на 180-м меридиане нет.
                half3 a = SAMPLE_TEXTURE2D(_Paper, sampler_Paper, uv).rgb;
                half3 b = SAMPLE_TEXTURE2D(_Paper, sampler_Paper, uv * 0.25 + float2(0.37, 0.11)).rgb;
                half3 p = sqrt(a * b);
                return lerp(half3(1, 1, 1), p, _PaperAmount);
            }

            half4 frag(Varyings i) : SV_Target
            {
                #if defined(LAND_RELIEF)
                    float coast = SAMPLE_TEXTURE2D(_CoastDistance, sampler_CoastDistance, i.atlasUV).r - 0.502;
                    float aa = clamp(fwidth(coast), 0.012, 0.16);
                    half3 relief = SAMPLE_TEXTURE2D(_LandRelief, sampler_LandRelief, i.atlasUV).rgb;
                    if (_Style < 0.5)
                    {
                        // «Ночная» карта: как раньше.
                        float coverage = smoothstep(-0.22 - aa, -0.045 + aa, coast);
                        half3 surface = lerp(i.color.rgb * 0.46, relief, smoothstep(-aa, aa, coast));
                        float shore = 1.0 - smoothstep(0.015, 0.11 + aa, abs(coast));
                        return half4(lerp(surface, i.color.rgb, shore * 0.8), coverage);
                    }

                    // Бумажные стили: суша — тонированная бумага с отмывкой рельефа, у берега — тушь,
                    // в море вдоль берега — полоса мелководья и «водяные линии» старинных карт.
                    half3 paper = PaperAt(i.paperUV);
                    float land = smoothstep(-aa, aa, coast);
                    float shade = dot(relief, half3(0.333, 0.333, 0.334)) / max(0.01, _ReliefBase);
                    shade = lerp(1.0, clamp(shade, 0.55, 1.35), _ReliefAmount);
                    half3 landCol = _LandTint.rgb * paper * shade;

                    float sea = max(0.0, -coast);
                    float shallow = (1.0 - smoothstep(_ShallowWidth * 0.7, _ShallowWidth, sea)) * _Shallow.a;
                    // Водяные линии: несколько тонких изолиний расстояния до берега, гаснут вдали и при отдалении.
                    float lines = 0.0;
                    float k = sea * _Ripples.y;
                    float w = fwidth(k);
                    if (_Ripples.x > 0.0)
                    {
                        float band = frac(k);
                        float lineMask = 1.0 - smoothstep(0.0, max(w * 1.2, 0.08), min(band, 1.0 - band));
                        float fade = (1.0 - smoothstep(0.05, 0.3, sea)) * saturate(1.6 - w * 2.5);
                        lines = lineMask * fade * _Ripples.x * step(0.004, sea);
                    }
                    half3 seaCol = lerp(_Shallow.rgb, _Ink.rgb, saturate(lines / max(0.001, shallow + lines)));
                    float seaA = saturate(shallow + lines);

                    half3 col = lerp(seaCol, landCol, land);
                    float a = land + seaA * (1.0 - land);
                    // Линия берега тушью.
                    float ink = (1.0 - smoothstep(0.004, 0.02 + aa * 1.2, abs(coast))) * _Ink.a;
                    col = lerp(col, _Ink.rgb, ink);
                    a = max(a, ink);
                    return half4(col, a);
                #elif defined(PAPER)
                    return half4(i.color.rgb * PaperAt(i.paperUV), i.color.a);
                #elif defined(DECOR)
                    // Украшение умножается на карту (Blend DstColor Zero): белый фон картинки исчезает.
                    half3 d = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.atlasUV).rgb;
                    return half4(lerp(half3(1, 1, 1), d * i.color.rgb, i.color.a), 1);
                #else
                    return half4(i.color.rgb * _Intensity, i.color.a);
                #endif
            }
            ENDHLSL
        }
    }
}
