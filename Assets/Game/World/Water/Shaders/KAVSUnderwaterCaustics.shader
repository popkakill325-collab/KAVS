Shader "KAVS/UnderwaterCaustics"
{
    Properties
    {
        [NoScaleOffset] _CausticsTexture ("Caustics", 2D) = "white" {}
        [NoScaleOffset] _WarpTexture ("Flow Noise", 2D) = "gray" {}
        _UnderwaterBlend ("Underwater Blend", Range(0,1)) = 0
        _WaterHeight ("Water Mean Height", Float) = 0
        _MaxDepth ("Maximum Projection Depth", Float) = 22
        _CausticsIntensity ("Intensity", Range(0,1)) = 0.30
        _CausticsTiling ("Tiling (per metre)", Float) = 0.28
        _CausticsSpeed ("Animation Speed", Float) = 0.055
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

                // Warp one caustic image with a slow, crossed flow-noise field.
                // There is one final caustic lookup: no stacked rotated grids or duplicated diamond cells.
                float warpA = SAMPLE_TEXTURE2D(_WarpTexture, sampler_WarpTexture,
                    worldUV * 0.19 + time * float2(0.13, -0.09) + float2(0.13, 0.71)).r;
                float warpB = SAMPLE_TEXTURE2D(_WarpTexture, sampler_WarpTexture,
                    float2(worldUV.y, -worldUV.x) * 0.23 + time * float2(-0.08, 0.12) + float2(0.63, 0.27)).r;
                float2 domainWarp = (float2(warpA, warpB) * 2.0 - 1.0) * 0.16;
                float caustic = SAMPLE_TEXTURE2D(_CausticsTexture, sampler_CausticsTexture,
                    worldUV + domainWarp + time * float2(0.025, -0.018)).r;
                float pattern = smoothstep(0.30, 0.76, caustic);
                pattern = pow(pattern, 1.35);

                // Reconstructed depth derivatives provide a screen-space surface normal.
                // Caustics should light the seabed and upward-facing surfaces, not paint equally onto every vertical wall.
                float3 sceneDx = ddx(sceneWS);
                float3 sceneDy = ddy(sceneWS);
                float3 normalUnnormalized = cross(sceneDx, sceneDy);
                float normalLengthSquared = dot(normalUnnormalized, normalUnnormalized);
                if (normalLengthSquared < 1e-8)
                    return half4(0, 0, 0, 0);
                float3 sceneNormal = normalUnnormalized * rsqrt(normalLengthSquared);
                float3 viewDirection = normalize(_WorldSpaceCameraPos - sceneWS);
                if (dot(sceneNormal, viewDirection) < 0.0)
                    sceneNormal = -sceneNormal;

                Light mainLight = GetMainLight();
                float upwardFacing = smoothstep(-0.12, 0.62, sceneNormal.y);
                float lightFacing = saturate(dot(sceneNormal, normalize(mainLight.direction)));
                float surfaceLighting = lerp(0.07, 1.0, upwardFacing * lightFacing);

                // Keep the projection attached to the underwater world, not to the moving camera.
                // A camera-distance fade made the caustics visibly disappear behind a walking first-person player.
                // Vertical water depth remains the physical range limit for the effect.
                float depthFade = 1.0 - saturate(depthBelowSurface / _MaxDepth);
                float amount = pattern * depthFade * surfaceLighting *
                    _UnderwaterBlend * _CausticsIntensity;

                return half4(_CausticsTint.rgb * amount, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
