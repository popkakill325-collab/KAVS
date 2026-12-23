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
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"

        // A single, stable material layout is shared by every pass (SRP Batcher).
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
            float2 uv : TEXCOORD0; // x = procedural material ID, y = wind weight
            float2 staticLightmapUV : TEXCOORD1;
            float2 dynamicLightmapUV : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // KAVS material IDs 5..8 are foliage; rocks and trunks stay still.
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

        // Derivatives keep normals consistent with the final, wind-deformed triangles.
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

        // The PC renderer is Deferred. Props deliberately render through URP's
        // forward-only path so they receive the same Lit/PBR lighting as other objects.
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PropsVertex
            #pragma fragment PropsFragment

            // URP lighting and renderer features used by the PC pipeline.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOW_RECEIVER_NORMAL_BIAS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SHADOWS_PCSS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _EXPOSURE

            // Baked/mixed lighting, light probes and current URP 17 probe-volume path.
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #pragma multi_compile_fragment _ _RENDER_PASS_ENABLED
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct PropsVaryings
            {
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half4 color : COLOR;

                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    URP_LIGHT_ACCUM4 fogFactorAndVertexLight : TEXCOORD5;
                #else
                    half fogFactor : TEXCOORD5;
                #endif

                #if USE_LIGHTMAP_UV_INTERPOLATOR
                    float2 staticLightmapUV : LIGHTMAPUV;
                #endif
                #if USE_VERTEX_SH_INTERPOLATOR
                    half3 vertexSH : VERTEXSH;
                #endif
                #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
                    float2 dynamicLightmapUV : DYNLIGHTMAPUV;
                #endif
                #ifdef USE_APV_PROBE_OCCLUSION
                    float4 probeOcclusion : PROBEOCCLUSION;
                #endif

                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            PropsVaryings PropsVertex(LPAttributes input)
            {
                PropsVaryings output = (PropsVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 sourcePosWS = TransformObjectToWorld(input.positionOS.xyz);
                float swayWeight = LP_SwayW(input.uv);
                float3 positionWS = LP_ApplySway(sourcePosWS, swayWeight);
                float3 normalWS = LP_ApplySwayNormal(
                    sourcePosWS,
                    TransformObjectToWorldNormal(input.normalOS),
                    swayWeight);

                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = input.color;

                #if USE_LIGHTMAP_UV_INTERPOLATOR
                    output.staticLightmapUV = LightmapAvailable()
                        ? TransformLightmapUV(input.staticLightmapUV, unity_LightmapST)
                        : float2(0, 0);
                #endif

                #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
                    output.dynamicLightmapUV = DynamicLightmapAvailable()
                        ? TransformLightmapUV(input.dynamicLightmapUV, unity_DynamicLightmapST)
                        : float2(0, 0);
                #endif

                #if USE_VERTEX_SH_INTERPOLATOR
                    if (!LightmapAvailable() && !DynamicLightmapAvailable())
                    {
                        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
                        #ifdef USE_APV_PROBE_OCCLUSION
                            output.vertexSH = SampleProbeSHVertex(
                                GetAbsolutePositionWS(positionWS),
                                normalWS,
                                viewDirWS,
                                output.probeOcclusion);
                        #else
                            output.vertexSH = SampleProbeSHVertex(
                                GetAbsolutePositionWS(positionWS),
                                normalWS,
                                viewDirWS);
                        #endif
                    }
                    else
                    {
                        output.vertexSH = half3(0, 0, 0);
                    }
                #endif

                half fogFactor = ComputeFogFactor(output.positionCS.z);
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    URP_LIGHT_ACCUM3 vertexLight = VertexLighting(positionWS, normalWS);
                    output.fogFactorAndVertexLight = URP_LIGHT_ACCUM4(fogFactor, vertexLight);
                #else
                    output.fogFactor = fogFactor;
                #endif

                return output;
            }

            void PropsFragment(
                PropsVaryings input
                , out half4 outColor : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                LODFadeCrossFade(input.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = input.color.rgb * _BaseColor.rgb;
                surfaceData.specular = half3(0, 0, 0);
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.emission = _EmissionColor.rgb;
                surfaceData.occlusion = 1.0h;
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = 0.0h;
                surfaceData.clearCoatSmoothness = 0.0h;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.geometricNormalWS = normalize(input.normalWS);
                inputData.normalWS = NormalizeNormalPerPixel(
                    LP_ResolveDeformedNormal(input.positionWS, input.normalWS));
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = MainLightShadowsAvailable()
                    ? TransformWorldToShadowCoord(
                        input.positionWS,
                        false,
                        inputData.geometricNormalWS)
                    : float4(0, 0, 0, 0);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
                #endif

                // Match URP Lit: this samples lightmaps, shadow masks, SH probes or APV,
                // depending on the active renderer keywords and available per-renderer data.
                GIParams giParams = (GIParams)0;
                #if USE_LIGHTMAP_UV_INTERPOLATOR
                    giParams.staticLightmapUV = input.staticLightmapUV;
                #endif
                #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
                    giParams.dynamicLightmapUV = input.dynamicLightmapUV;
                #endif
                #if USE_VERTEX_SH_INTERPOLATOR
                    giParams.vertexSH = input.vertexSH;
                #endif
                #ifdef USE_APV_PROBE_OCCLUSION
                    giParams.vertexProbeOcclusion = input.probeOcclusion;
                #endif
                giParams.positionWS = inputData.positionWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                #if defined(DEBUG_DISPLAY)
                    #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
                        inputData.dynamicLightmapUV = input.dynamicLightmapUV;
                    #endif
                    #if USE_LIGHTMAP_UV_INTERPOLATOR
                        inputData.staticLightmapUV = input.staticLightmapUV;
                    #endif
                    #if USE_VERTEX_SH_INTERPOLATOR
                        inputData.vertexSH = input.vertexSH;
                    #endif
                    #ifdef USE_APV_PROBE_OCCLUSION
                        inputData.probeOcclusion = input.probeOcclusion;
                    #endif
                #endif

                // Explicit Lit feature policy for opaque procedural meshes:
                // metallic workflow, specular and environment reflections enabled,
                // no alpha premultiplication, clear coat or transparent surface.
                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData,
                    surfaceData,
                    false, // metallic workflow
                    true,  // specular highlights
                    false, // alpha premultiply
                    false, // clear coat
                    true,  // receive shadows
                    false, // opaque
                    true); // reflection probes / environment reflections

                color.rgb = ClampExposed(
                    inputData.preExposureMultiplier *
                    BlendDistanceFog(color.rgb, input.positionCS));
                color.a = 1.0h;
                outColor = color;

                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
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
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings { float4 positionCS : SV_POSITION; };

            ShadowVaryings ShadowVert(LPAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 sourcePosWS = TransformObjectToWorld(input.positionOS.xyz);
                float swayWeight = LP_SwayW(input.uv);
                float3 positionWS = LP_ApplySway(sourcePosWS, swayWeight);
                float3 normalWS = LP_ApplySwayNormal(
                    sourcePosWS,
                    TransformObjectToWorldNormal(input.normalOS),
                    swayWeight);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(
                    ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif

                ShadowVaryings output;
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                LODFadeCrossFade(input.positionCS);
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
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct DepthVaryings { float4 positionCS : SV_POSITION; };

            DepthVaryings DepthVert(LPAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                DepthVaryings output;
                float3 sourcePosWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(
                    LP_ApplySway(sourcePosWS, LP_SwayW(input.uv)));
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                LODFadeCrossFade(input.positionCS);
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
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            struct NormVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            NormVaryings NormVert(LPAttributes input)
            {
                NormVaryings output = (NormVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 sourcePosWS = TransformObjectToWorld(input.positionOS.xyz);
                float swayWeight = LP_SwayW(input.uv);
                float3 positionWS = LP_ApplySway(sourcePosWS, swayWeight);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = LP_ApplySwayNormal(
                    sourcePosWS,
                    TransformObjectToWorldNormal(input.normalOS),
                    swayWeight);
                output.positionWS = positionWS;
                return output;
            }

            void NormFrag(
                NormVaryings input
                , out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                LODFadeCrossFade(input.positionCS);

                half3 normalWS = LP_ResolveDeformedNormal(
                    input.positionWS,
                    input.normalWS);
                outNormalWS = half4(
                    PackNormalWSToTexture(NormalizeNormalPerPixel(normalWS)),
                    0.0h);

                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
