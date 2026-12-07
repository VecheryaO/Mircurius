// Неосвещённый шейдер с цветом вершин и множителем яркости (для свечения через Bloom).
Shader "Mircurius/Unlit Vertex Color"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 1
        _LandRelief ("Land relief", 2D) = "white" {}
        _CoastDistance ("Coast distance", 2D) = "white" {}
        _WorldWidth ("Projected world width", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ LAND_RELIEF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _WorldWidth;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; };
            TEXTURE2D(_LandRelief);
            SAMPLER(sampler_LandRelief);
            TEXTURE2D(_CoastDistance);
            SAMPLER(sampler_CoastDistance);
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                #if defined(LAND_RELIEF)
                    float2 atlasUV : TEXCOORD0;
                #endif
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color;
                #if defined(LAND_RELIEF)
                    o.atlasUV = i.positionOS.xy * float2(1.0, 2.0) / _WorldWidth + 0.5;
                #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                #if defined(LAND_RELIEF)
                    float coast = SAMPLE_TEXTURE2D(_CoastDistance, sampler_CoastDistance, i.atlasUV).r - 0.502;
                    float aa = clamp(fwidth(coast), 0.012, 0.16);
                    float coverage = smoothstep(-0.22 - aa, -0.045 + aa, coast);
                    half3 relief = SAMPLE_TEXTURE2D(_LandRelief, sampler_LandRelief, i.atlasUV).rgb;
                    half3 surface = lerp(i.color.rgb * 0.46, relief, smoothstep(-aa, aa, coast));
                    float shore = 1.0 - smoothstep(0.015, 0.11 + aa, abs(coast));
                    return half4(lerp(surface, i.color.rgb, shore * 0.8), coverage);
                #else
                    return half4(i.color.rgb * _Intensity, i.color.a);
                #endif
            }
            ENDHLSL
        }
    }
}
