Shader "KAVS/UnderwaterCaustics"
{
    Properties
    {
        [NoScaleOffset] _CausticsTexture ("Caustics", 2D) = "white" {}
        _UnderwaterBlend ("Underwater Blend", Range(0,1)) = 0
        _WaterHeight ("Water Mean Height", Float) = 0
        _MaxDepth ("Maximum Projection Depth", Float) = 18
        _CausticsIntensity ("Intensity", Range(0,1)) = 0.22
        _CausticsTiling ("Tiling (per metre)", Float) = 0.24
        _CausticsSpeed ("Animation Speed", Float) = 0.045
        _CausticsTint ("Tint", Color) = (0.28, 0.85, 0.86, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+100"
            "RenderType" = "Transparent"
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
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_CausticsTexture);
            SAMPLER(sampler_CausticsTexture);

            CBUFFER_START(UnityPerMaterial)
                float _UnderwaterBlend;
                float _WaterHeight;
                float _MaxDepth;
                float _CausticsIntensity;
                float _CausticsTiling;
                float _CausticsSpeed;
                half4 _CausticsTint;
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

            half4 Frag(Varyings input) : SV_Target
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

                float2 worldUV = sceneWS.xz * _CausticsTiling;
                float time = _Time.y * _CausticsSpeed;
                float2 rotatedUV = float2(
                    worldUV.x * 0.8 - worldUV.y * 0.6,
                    worldUV.x * 0.6 + worldUV.y * 0.8) * 1.17;
                float2 warpedUV = worldUV + 0.18 * float2(
                    sin(dot(worldUV, float2(0.31, 0.57)) + time * 0.23),
                    sin(dot(worldUV, float2(-0.49, 0.28)) - time * 0.19));

                float a = SAMPLE_TEXTURE2D(_CausticsTexture, sampler_CausticsTexture,
                    warpedUV + time * float2(0.19, 0.11)).r;
                float b = SAMPLE_TEXTURE2D(_CausticsTexture, sampler_CausticsTexture,
                    rotatedUV - time * float2(0.13, 0.21) + 0.37).r;
                float c = SAMPLE_TEXTURE2D(_CausticsTexture, sampler_CausticsTexture,
                    warpedUV * 1.73 + time * float2(-0.08, 0.17) + 0.61).r;

                // min(a,b) hid most of the filaments. Keep the brighter strands from crossing layers.
                float pattern = max(a, max(b * 0.82, c * 0.62));
                pattern = smoothstep(0.18, 0.68, pattern);
                pattern = pow(pattern, 1.35);

                float depthFade = 1.0 - saturate(depthBelowSurface / _MaxDepth);
                float viewDistance = distance(_WorldSpaceCameraPos, sceneWS);
                float viewFade = exp(-viewDistance / max(_MaxDepth * 3.5, 1.0));
                float amount = pattern * depthFade * viewFade * _UnderwaterBlend * _CausticsIntensity * 1.1;

                return half4(_CausticsTint.rgb * amount, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
