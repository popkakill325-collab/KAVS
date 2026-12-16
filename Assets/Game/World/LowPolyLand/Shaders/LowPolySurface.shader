Shader "LowPoly/Surface"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _Ambient ("Extra ambient", Range(0,1)) = 0.12
        _Sway ("Tree sway (m)", Range(0,1.5)) = 0.35
        _DetailTex ("Detail texture (RGB noise)", 2D) = "gray" {}
        _DetailStrength ("Detail strength", Range(0,1)) = 1
        _DetailScale ("Detail scale", Range(0.2,4)) = 1
        _CaveDark ("Cave ambient (0 = pitch dark)", Range(0,1)) = 0.35
        _OreGlow ("Ore glow", Range(0,2)) = 0.6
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
            #include "LowPolyCommon.hlsl"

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
                float3 posWS = LP_ApplySway(TransformObjectToWorld(IN.positionOS.xyz), LP_SwayW(IN.uv));
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color = IN.color;
                OUT.uvm = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 n = normalize(IN.normalWS);
                half mat = IN.uvm.x;
                half isProp = step(4.5h, mat) * step(mat, 8.5h);
                half dark = (1.0h - isProp) * IN.uvm.y;   // глубина под землёй

                half d = lerp(1.0h, LP_Detail(mat, IN.positionWS, n), _DetailStrength);
                half3 albedo = IN.color.rgb * _BaseColor.rgb * d;

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light l = GetMainLight(shadowCoord);
                half3 diffuse = l.color * (saturate(dot(n, l.direction)) * l.shadowAttenuation);
                half3 ambient = (SampleSH(n) + _Ambient) * lerp(1.0h, _CaveDark, dark);
                half3 col = albedo * (diffuse + ambient);

                // руды слегка светятся, в темноте заметнее
                half ore = step(8.5h, mat);
                half sparkle = LP_Tri(IN.positionWS, n, 2.1 * _DetailScale).r;
                col += IN.color.rgb * ore * _OreGlow * (0.35h + 0.65h * dark) * (0.5h + sparkle);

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
            #include "LowPolyCommon.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings { float4 positionCS : SV_POSITION; };

            ShadowVaryings ShadowVert(LPAttributes IN)
            {
                float3 posWS = LP_ApplySway(TransformObjectToWorld(IN.positionOS.xyz), LP_SwayW(IN.uv));
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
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
            #include "LowPolyCommon.hlsl"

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
            #include "LowPolyCommon.hlsl"

            struct NormVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            NormVaryings NormVert(LPAttributes IN)
            {
                NormVaryings o;
                o.positionCS = TransformWorldToHClip(LP_ApplySway(TransformObjectToWorld(IN.positionOS.xyz), LP_SwayW(IN.uv)));
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return o;
            }

            half4 NormFrag(NormVaryings i) : SV_Target
            {
            #if defined(_GBUFFER_NORMALS_OCT)
                float3 normalWS = normalize(i.normalWS);
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                return half4(packedNormalWS, 0.0);
            #else
                return half4(NormalizeNormalPerPixel(i.normalWS), 0.0);
            #endif
            }
            ENDHLSL
        }
    }
}
