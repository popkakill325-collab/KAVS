Shader "KAVS/UnderwaterCaustics"
{
    Properties
    {
        [NoScaleOffset] _CausticsTexture ("Caustics", 2D) = "white" {}
        [NoScaleOffset] _WarpTexture ("Flow Noise", 2D) = "gray" {}
        _UnderwaterBlend ("Underwater Blend", Range(0,1)) = 0
        _WaterHeight ("Water Mean Height", Float) = 0
        _MaxDepth ("Maximum Projection Depth", Float) = 22
        _CausticsIntensity ("Intensity", Range(0,1)) = 0.56
        _CausticsTiling ("Tiling (per metre)", Float) = 0.31
        _CausticsSpeed ("Animation Speed", Float) = 0.055
        _CausticsTint ("Tint", Color) = (0.42, 0.86, 0.88, 1)
        _UnderwaterFogColor ("Underwater Fog Color", Color) = (0.035, 0.30, 0.38, 1)
        _UnderwaterFogDensity ("Underwater Fog Density", Float) = 0.018
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+100"
            "RenderType" = "Transparent"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_CausticsTexture);
        SAMPLER(sampler_CausticsTexture);
        TEXTURE2D(_WarpTexture);
        SAMPLER(sampler_WarpTexture);

        CBUFFER_START(UnityPerMaterial)
            float _UnderwaterBlend;
            float _WaterHeight;
            float _MaxDepth;
            float _CausticsIntensity;
            float _CausticsTiling;
            float _CausticsSpeed;
            half4 _CausticsTint;
            half4 _UnderwaterFogColor;
            float _UnderwaterFogDensity;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float4 screenPos : TEXCOORD0;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.screenPos = ComputeScreenPos(output.positionCS);
            return output;
        }

        bool IsFarPlane(float rawDepth)
        {
        #if UNITY_REVERSED_Z
            return rawDepth <= 1e-7;
        #else
            return rawDepth >= 1.0 - 1e-7;
        #endif
        }

        float3 ReconstructWorldPosition(float2 uv, float rawDepth)
        {
        #if !UNITY_REVERSED_Z
            rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
        #endif
            return ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
        }

        half4 UnderwaterFogFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            if (_UnderwaterBlend <= 0.001 || _UnderwaterFogDensity <= 0.0001)
                return half4(0, 0, 0, 0);

            float2 screenUV = input.screenPos.xy / input.screenPos.w;
            screenUV = UnityStereoTransformScreenSpaceTex(screenUV);
            float rawDepth = SampleSceneDepth(screenUV);

            // The cleared far plane represents open water/sky. Give it a finite optical path too,
            // so looking through the underside never turns the ocean into a dry, unfiltered view.
            float viewDistance = min(_ProjectionParams.z, 40.0);
            if (!IsFarPlane(rawDepth))
            {
                float3 sceneWS = ReconstructWorldPosition(screenUV, rawDepth);
                viewDistance = distance(_WorldSpaceCameraPos, sceneWS);
            }

            // Beer-Lambert attenuation: distant seabed detail gradually dissolves into blue-green water.
            float fogAmount = 1.0 - exp(-max(viewDistance, 0.0) * max(_UnderwaterFogDensity, 0.0));
            fogAmount = saturate(fogAmount * _UnderwaterBlend);
            return half4(_UnderwaterFogColor.rgb, fogAmount);
        }

        half4 UnderwaterCausticsFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            if (_UnderwaterBlend <= 0.001 || _CausticsIntensity <= 0.001)
                return half4(0, 0, 0, 0);

            float2 screenUV = input.screenPos.xy / input.screenPos.w;
            screenUV = UnityStereoTransformScreenSpaceTex(screenUV);
            float rawDepth = SampleSceneDepth(screenUV);
            if (IsFarPlane(rawDepth))
                return half4(0, 0, 0, 0);

            float3 sceneWS = ReconstructWorldPosition(screenUV, rawDepth);
            float depthBelowSurface = _WaterHeight - sceneWS.y;
            if (depthBelowSurface <= 0.02 || depthBelowSurface >= _MaxDepth)
                return half4(0, 0, 0, 0);

            Light mainLight = GetMainLight();
            float3 lightDirection = normalize(mainLight.direction);
            float sunElevation = smoothstep(0.015, 0.24, lightDirection.y);

            // Directional sunlight projected onto all visible underwater geometry.
            // There is deliberately no screen-normal or camera-distance mask: characters must not cut holes in it.
            float projectedDepth = min(depthBelowSurface, 6.0);
            float2 lightShift = lightDirection.xz *
                (projectedDepth * 0.22 / max(lightDirection.y, 0.35));
            float2 worldUV = (sceneWS.xz - lightShift) * _CausticsTiling;
            float time = _Time.y * _CausticsSpeed;

            // One soft caustic image, gently bent by a low-frequency flow field.
            float warpA = SAMPLE_TEXTURE2D(_WarpTexture, sampler_WarpTexture,
                worldUV * 0.14 + time * float2(0.11, -0.07) + float2(0.13, 0.71)).r;
            float warpB = SAMPLE_TEXTURE2D(_WarpTexture, sampler_WarpTexture,
                float2(worldUV.y, -worldUV.x) * 0.17 +
                time * float2(-0.06, 0.09) + float2(0.63, 0.27)).r;
            float2 domainWarp = (float2(warpA, warpB) * 2.0 - 1.0) * 0.095;

            float caustic = SAMPLE_TEXTURE2D_BIAS(_CausticsTexture, sampler_CausticsTexture,
                worldUV + domainWarp + time * float2(0.025, -0.018), 1.15).r;
            float veins = smoothstep(0.16, 0.86, caustic);
            float pattern = lerp(caustic * 0.42, veins, 0.58);
            pattern = saturate(pattern * 0.76 + 0.045);

            float depthFade = 1.0 - saturate(depthBelowSurface / _MaxDepth);
            float shallowTransmission = 1.0 - smoothstep(1.5, 9.0, depthBelowSurface);
            float shallowEnergy = 0.82 + 0.18 * shallowTransmission;
            half3 sunlight = mainLight.color *
                (mainLight.distanceAttenuation * mainLight.shadowAttenuation);
            float amount = pattern * depthFade * sunElevation * shallowEnergy *
                _UnderwaterBlend * _CausticsIntensity;

            return half4(_CausticsTint.rgb * sunlight * amount, 1);
        }
        ENDHLSL

        Pass
        {
            Name "KAVS_Underwater_Fog"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment UnderwaterFogFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "KAVS_Underwater_Caustics"
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment UnderwaterCausticsFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    FallBack Off
}
