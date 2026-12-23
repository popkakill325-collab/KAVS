Shader "KAVS/Props PBR"
{
    Properties
    {
        _BaseColor ("Vertex Color Tint", Color) = (1,1,1,1)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
        _EmissionColor ("Emission", Color) = (0,0,0,1)
        _Sway ("Tree Sway (m)", Range(0,1.5)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "Lit"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        // Shared material buffer keeps every pass SRP-Batcher compatible.
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Metallic;
            half _Smoothness;
            half4 _EmissionColor;
            half _Sway;
        CBUFFER_END

        struct LPAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float2 uv : TEXCOORD0; // x = procedural material ID, y = wind sway weight
        };

        // Material IDs 5..8 are foliage; rocks and trunks remain static where their weight is zero.
        float LP_SwayW(float2 uv)
        {
            return (uv.x > 4.5 && uv.x < 8.5) ? uv.y : 0.0;
        }

        float3 LP_ApplySway(float3 posWS, float weight)
        {
            if (weight <= 0.0001)
                return posWS;

            float s = weight * _Sway;
            float t = _Time.y;
            posWS.x += sin(t * 1.7 + posWS.x * 0.21 + posWS.z * 0.17) * s;
            posWS.z += cos(t * 1.3 + posWS.z * 0.19 - posWS.x * 0.13) * s;
            return posWS;
        }

        // Inverse-transpose Jacobian of the same deformation used for vertices.
        float3 LP_ApplySwayNormal(float3 sourcePosWS, float3 normalWS, float weight)
        {
            if (weight <= 0.0001)
                return normalWS;

            float s = weight * _Sway;
            float t = _Time.y;
            float phaseX = t * 1.7 + sourcePosWS.x * 0.21 + sourcePosWS.z * 0.17;
            float phaseZ = t * 1.3 + sourcePosWS.z * 0.19 - sourcePosWS.x * 0.13;
            float cosX = cos(phaseX);
            float sinZ = sin(phaseZ);

            float dxDx = 1.0 + s * 0.21 * cosX;
            float dxDz = s * 0.17 * cosX;
            float dzDx = s * 0.13 * sinZ;
            float dzDz = 1.0 - s * 0.19 * sinZ;
            float determinant = dxDx * dzDz - dxDz * dzDx;

            float3 deformedNormal = float3(
                dzDz * normalWS.x - dzDx * normalWS.z,
                determinant * normalWS.y,
                -dxDz * normalWS.x + dxDx * normalWS.z);
            return normalize(deformedNormal);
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
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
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
                    sourcePosWS,
                    TransformObjectToWorldNormal(IN.normalOS),
                    swayWeight);
                OUT.color = IN.color;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 normalWS = LP_ResolveDeformedNormal(IN.positionWS, IN.normalWS);
                half3 albedo = IN.color.rgb * _BaseColor.rgb;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = NormalizeNormalPerPixel(normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogFactor;
                inputData.vertexLighting = VertexLighting(IN.positionWS, inputData.normalWS);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(
                    inputData,
                    albedo,
                    _Metallic,
                    half3(0, 0, 0),
                    _Smoothness,
                    1.0h,
                    _EmissionColor.rgb,
                    1.0h);

                color.rgb = MixFog(color.rgb, IN.fogFactor);
                return half4(color.rgb, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings { float4 positionCS : SV_POSITION; };

            ShadowVaryings ShadowVert(LPAttributes IN)
            {
                float3 sourcePosWS = TransformObjectToWorld(IN.positionOS.xyz);
                float swayWeight = LP_SwayW(IN.uv);
                float3 posWS = LP_ApplySway(sourcePosWS, swayWeight);
                float3 normalWS = LP_ApplySwayNormal(
                    sourcePosWS,
                    TransformObjectToWorldNormal(IN.normalOS),
                    swayWeight);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - posWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(
                    ApplyShadowBias(posWS, normalWS, lightDir));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif

                ShadowVaryings OUT;
                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 ShadowFrag(ShadowVaryings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct DepthVaryings { float4 positionCS : SV_POSITION; };

            DepthVaryings DepthVert(LPAttributes IN)
            {
                DepthVaryings OUT;
                float3 sourcePosWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(
                    LP_ApplySway(sourcePosWS, LP_SwayW(IN.uv)));
                return OUT;
            }

            half DepthFrag(DepthVaryings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex NormVert
            #pragma fragment NormFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct NormVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            NormVaryings NormVert(LPAttributes IN)
            {
                NormVaryings OUT;
                float3 sourcePosWS = TransformObjectToWorld(IN.positionOS.xyz);
                float swayWeight = LP_SwayW(IN.uv);
                float3 posWS = LP_ApplySway(sourcePosWS, swayWeight);

                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = LP_ApplySwayNormal(
                    sourcePosWS,
                    TransformObjectToWorldNormal(IN.normalOS),
                    swayWeight);
                OUT.positionWS = posWS;
                return OUT;
            }

            half4 NormFrag(NormVaryings IN) : SV_Target
            {
                float3 normalWS = LP_ResolveDeformedNormal(IN.positionWS, IN.normalWS);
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
