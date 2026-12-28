// Flat toon shading for the leaves on dropped twigs and branches. It lives in Resources so that
// Shader.Find also works in player builds.
Shader "KAVS/World/Trees/Chopping/Leaf"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        // copied from the material of the tree's crown when it is felled; 0 = flat toon
        _LeafPBR ("Leaf PBR", Range(0, 1)) = 0
        _LeafSmoothness ("Leaf smoothness", Range(0, 1)) = 0.22
        _LeafWrap ("Light through leaves", Range(0, 1)) = 0.5
        _ShadowStrength ("Shadow strength", Range(0, 1)) = 0.5
        _Translucency ("Back light", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float _LeafPBR, _LeafSmoothness, _LeafWrap, _ShadowStrength, _Translucency;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float4 color : COLOR;
            float fog : TEXCOORD3;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(input.normalOS);
            o.color = input.color;
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            // the same lighting as the standing crown: URP PBR plus light through the leaf
            half3 Lit(Varyings input, float3 albedo, float3 n)
            {
                // blades carry a mean shade of 0.91 that the crown does not have; 1.33 brings their albedo to the crown's
                albedo = saturate(albedo * 1.33);
                // crown normals are rounded and lean upward; flat blades follow them part of the way
                n = normalize(n + float3(0, 0.8, 0));
                Light probe = GetMainLight();
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS + probe.direction * 0.3);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = _LeafSmoothness;
                surface.occlusion = 1;
                surface.normalTS = float3(0, 0, 1);
                surface.alpha = 1;
                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.positionCS = input.positionCS;
                data.normalWS = n;
                data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                data.shadowCoord = shadowCoord;
                data.bakedGI = SampleSH(n);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);
                half3 color = UniversalFragmentPBR(data, surface).rgb;

                Light sun = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
                float shadow = lerp(1.0, sun.shadowAttenuation, _ShadowStrength) * sun.distanceAttenuation;
                float ndl = dot(n, sun.direction);
                float through = saturate((ndl + _LeafWrap) / (1.0 + _LeafWrap)) - saturate(ndl);
                float back = pow(saturate(-dot(data.viewDirectionWS, sun.direction)), 4.0) * _Translucency;
                return color + albedo * sun.color * ((through + back) * shadow);
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 srgb = saturate(input.color.rgb);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    float3 albedo = srgb * _Tint.rgb;
                #else
                    float3 albedo = SRGBToLinear(srgb) * _Tint.rgb;
                #endif
                float3 n = normalize(input.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS + n * 0.05), input.positionWS, half4(1, 1, 1, 1));
                float3 tint = sun.color / max(1.0, max(sun.color.r, max(sun.color.g, sun.color.b)));
                float lit = smoothstep(-0.15, 0.35, dot(n, sun.direction)) * lerp(1.0, sun.shadowAttenuation, 0.85);
                float3 color = albedo * lerp(float3(0.6, 0.68, 0.84), float3(1.08, 1.08, 1.08), lit) * tint * sun.distanceAttenuation;
                color += albedo * max(SampleSH(n), 0.0) * 0.12;
                if (_LeafPBR > 0.001) color = lerp(color, Lit(input, albedo, n), _LeafPBR);
                return half4(MixFog(color, InitializeInputDataFog(float4(input.positionWS, 1), input.fog)), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            Varyings ShadowVert(Attributes input)
            {
                Varyings o = Vert(input);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDir = normalize(_LightPosition - o.positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            float DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment NormalFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            half4 NormalFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 n = normalize(input.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
                #else
                    return half4(n, 0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
