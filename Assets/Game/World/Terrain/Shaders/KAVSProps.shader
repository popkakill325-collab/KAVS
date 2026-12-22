Shader "KAVS/Props"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _Ambient ("Extra ambient", Range(0,1)) = 0.12
        _Sway ("Tree sway (m)", Range(0,1.5)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "KAVSPropsCommon.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                float2 uvm : TEXCOORD2;
                half fogFactor : TEXCOORD3;
            };

            Varyings vert(LPAttributes IN)
            {
                Varyings OUT;
                float3 sourcePosWS = TransformObjectToWorld(IN.positionOS.xyz);
                float swayWeight = LP_SwayW(IN.uv);
                float3 posWS = LP_ApplySway(sourcePosWS, swayWeight);
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = LP_ApplySwayNormal(
                    sourcePosWS, TransformObjectToWorldNormal(IN.normalOS), swayWeight);
                OUT.color = IN.color;
                OUT.uvm = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half3 LP_ResolveDeformedNormal(float3 positionWS, float3 referenceNormalWS)
            {
                float3 derivativeNormal = cross(ddx(positionWS), ddy(positionWS));
                float normalLengthSq = dot(derivativeNormal, derivativeNormal);
                if (normalLengthSq <= 1e-12)
                    return normalize(referenceNormalWS);

                derivativeNormal *= rsqrt(normalLengthSq);
                return dot(derivativeNormal, referenceNormalWS) < 0.0
                    ? -derivativeNormal
                    : derivativeNormal;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 n = LP_ResolveDeformedNormal(IN.positionWS, IN.normalWS);
                half3 albedo = IN.color.rgb * _BaseColor.rgb;

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light l = GetMainLight(shadowCoord);
                half3 diffuse = l.color * (saturate(dot(n, l.direction)) * l.shadowAttenuation);
                half3 ambient = SampleSH(n) + _Ambient;
                half3 col = albedo * (diffuse + ambient);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "KAVSPropsCommon.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings { float4 positionCS : SV_POSITION; };

            ShadowVaryings ShadowVert(LPAttributes IN)
            {
                float3 sourcePosWS = TransformObjectToWorld(IN.positionOS.xyz);
                float swayWeight = LP_SwayW(IN.uv);
                float3 posWS = LP_ApplySway(sourcePosWS, swayWeight);
                float3 normalWS = LP_ApplySwayNormal(
                    sourcePosWS, TransformObjectToWorldNormal(IN.normalOS), swayWeight);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - posWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, lightDir));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                ShadowVaryings o;
                o.positionCS = positionCS;
                return o;
            }

            half4 ShadowFrag(ShadowVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "KAVSPropsCommon.hlsl"

            struct DepthVaryings { float4 positionCS : SV_POSITION; };

            DepthVaryings DepthVert(LPAttributes IN)
            {
                DepthVaryings o;
                o.positionCS = TransformWorldToHClip(LP_ApplySway(TransformObjectToWorld(IN.positionOS.xyz), LP_SwayW(IN.uv)));
                return o;
            }

            half DepthFrag(DepthVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex NormVert
            #pragma fragment NormFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "KAVSPropsCommon.hlsl"

            struct NormVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            NormVaryings NormVert(LPAttributes IN)
            {
                NormVaryings o;
                float3 sourcePosWS = TransformObjectToWorld(IN.positionOS.xyz);
                float swayWeight = LP_SwayW(IN.uv);
                float3 posWS = LP_ApplySway(sourcePosWS, swayWeight);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = LP_ApplySwayNormal(
                    sourcePosWS, TransformObjectToWorldNormal(IN.normalOS), swayWeight);
                o.positionWS = posWS;
                return o;
            }

            half3 LP_ResolveDeformedNormal(float3 positionWS, float3 referenceNormalWS)
            {
                float3 derivativeNormal = cross(ddx(positionWS), ddy(positionWS));
                float normalLengthSq = dot(derivativeNormal, derivativeNormal);
                if (normalLengthSq <= 1e-12)
                    return normalize(referenceNormalWS);

                derivativeNormal *= rsqrt(normalLengthSq);
                return dot(derivativeNormal, referenceNormalWS) < 0.0
                    ? -derivativeNormal
                    : derivativeNormal;
            }

            half4 NormFrag(NormVaryings i) : SV_Target
            {
                float3 normalWS = LP_ResolveDeformedNormal(i.positionWS, i.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                return half4(packedNormalWS, 0.0);
            #else
                return half4(NormalizeNormalPerPixel(normalWS), 0.0);
            #endif
            }
            ENDHLSL
        }
    }
}
