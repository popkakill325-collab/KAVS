Shader "FlowerForge/Flower"
{
    Properties
    {
        _BaseMap ("Атлас (только импостеры)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.35
        _GrassColor ("Цвет низа (под траву)", Color) = (0.28, 0.45, 0.16, 1)
        _GrassBlend ("Высота смешивания", Range(0.01, 1)) = 0.3
        _Wind ("Сила ветра", Range(0, 0.3)) = 0.06
        _WindSpeed ("Скорость ветра", Range(0, 6)) = 1.7
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _GrassColor;
            float _Cutoff, _GrassBlend, _Wind, _WindSpeed;
        CBUFFER_END

        float4 _FlowerPusher; // xyz — кто раздвигает цветы, w — радиус (0 = выключено)

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;       // rgb — цвет, a — вес ветра
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float fog : TEXCOORD3;
            float4 color : COLOR;
        };

        float3 Bend(float3 positionOS, float weight)
        {
            float3 root = TransformObjectToWorld(float3(0, 0, 0));
            float3 p = TransformObjectToWorld(positionOS);
            float phase = dot(root.xz, float2(0.8, 0.6));
            float t = _Time.y * _WindSpeed;
            float gust = sin(t - phase * 1.4) + 0.35 * sin(t * 2.3 - phase * 3.1) + 0.45;
            float w = weight * weight;
            p.xz += float2(0.8, 0.6) * gust * _Wind * w;

            float3 away = root - _FlowerPusher.xyz;
            float k = saturate(1 - length(away.xz) / max(_FlowerPusher.w, 0.001))
                      * step(abs(away.y), 2) * step(0.001, _FlowerPusher.w);
            p.xz += normalize(away.xz + 0.0001) * k * 0.3 * w;
            p.y -= k * 0.18 * w;
            return p;
        }

        Varyings Vert(Attributes input)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(input);
            o.positionWS = Bend(input.positionOS.xyz, input.color.a);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(input.normalOS);
            o.uv = input.uv;
            o.fog = ComputeFogFactor(o.positionCS.z);
            float3 c = input.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            c = SRGBToLinear(c);
            #endif
            o.color = float4(c, input.color.a);
            return o;
        }

        float3 SoftNormal(float3 normalWS, float side)
        {
            return normalize(lerp(normalize(normalWS) * side, float3(0, 1, 0), 0.65));
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                clip(tex.a - _Cutoff);
                float3 albedo = lerp(_GrassColor.rgb, tex.rgb * i.color.rgb, saturate(i.color.a / _GrassBlend));
                float3 n = SoftNormal(i.normalWS, IS_FRONT_VFACE(face, 1.0, -1.0));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float diffuse = saturate(dot(n, sun.direction)) * 0.6 + 0.4;
                float shadow = lerp(0.4, 1.0, sun.shadowAttenuation) * sun.distanceAttenuation;
                float3 color = albedo * (sun.color * diffuse * shadow + SampleSH(n));
                return float4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            float4 Frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            float4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return float4(SoftNormal(i.normalWS, IS_FRONT_VFACE(face, 1.0, -1.0)), 0);
            }
            ENDHLSL
        }
    }
}
