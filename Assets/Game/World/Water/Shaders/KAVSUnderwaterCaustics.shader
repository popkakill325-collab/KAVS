Shader "KAVS/UnderwaterCaustics"
{
    Properties
    {
        [NoScaleOffset] _CausticsTexture ("Caustics", 2D) = "white" {}
        [NoScaleOffset] _WarpTexture ("Flow Noise", 2D) = "gray" {}
        _UnderwaterBlend ("Underwater Blend", Range(0,1)) = 0
        _WaterHeight ("Water Mean Height", Float) = 0
        _MaxDepth ("Maximum Projection Depth", Float) = 22
        _ViewDistance ("View Distance", Float) = 16
        _CausticsIntensity ("Intensity", Range(0,1)) = 0.56
        _CausticsTiling ("Tiling (per metre)", Float) = 0.31
        _CausticsSpeed ("Animation Speed", Float) = 0.055
        _CausticsTint ("Tint", Color) = (0.42, 0.86, 0.88, 1)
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
                float _ViewDistance;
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

                Light mainLight = GetMainLight();
                float3 lightDirection = normalize(mainLight.direction);
                float sunElevation = smoothstep(0.015, 0.24, lightDirection.y);

                // A shallow seabed is lit from a slightly shifted point on the moving water surface.
                // Clamping the projection prevents low sun angles from sending the pattern far off-screen.
                float projectedDepth = min(depthBelowSurface, 6.0);
                float2 lightShift = lightDirection.xz * (projectedDepth * 0.22 / max(lightDirection.y, 0.35));
                float2 worldUV = (sceneWS.xz - lightShift) * _CausticsTiling;
                float time = _Time.y * _CausticsSpeed;

                // One caustic image, warped by the separate flow-noise texture.
                // A crisp threshold keeps the light veins defined without layering a second ghost pattern.
                float warpA = SAMPLE_TEXTURE2D(_WarpTexture, sampler_WarpTexture,
                    worldUV * 0.17 + time * float2(0.11, -0.07) + float2(0.13, 0.71)).r;
                float warpB = SAMPLE_TEXTURE2D(_WarpTexture, sampler_WarpTexture,
                    float2(worldUV.y, -worldUV.x) * 0.20 + time * float2(-0.06, 0.09) + float2(0.63, 0.27)).r;
                float2 domainWarp = (float2(warpA, warpB) * 2.0 - 1.0) * 0.11;
                float caustic = SAMPLE_TEXTURE2D(_CausticsTexture, sampler_CausticsTexture,
                    worldUV + domainWarp + time * float2(0.025, -0.018)).r;
                // Feather the veins and keep a restrained diffuse wash so they inherit the seabed's colour.
                float pattern = smoothstep(0.20, 0.86, caustic);
                pattern = lerp(pattern, caustic, 0.22);
                pattern = saturate(pattern * 0.78 + 0.035);

                // Reconstructed depth derivatives provide a screen-space surface normal.
                // Caustics should light the seabed and upward-facing surfaces, not paint equally onto every vertical wall.
                float3 sceneDx = ddx(sceneWS);
                float3 sceneDy = ddy(sceneWS);
                float3 normalUnnormalized = cross(sceneDx, sceneDy);
                float normalLengthSquared = dot(normalUnnormalized, normalUnnormalized);
                if (normalLengthSquared < 1e-8)
                    return half4(0, 0, 0, 0);
                float3 sceneNormal = normalUnnormalized * rsqrt(normalLengthSquared);
                float3 cameraToSurface = _WorldSpaceCameraPos - sceneWS;
                float viewDistance = length(cameraToSurface);
                float3 viewDirection = cameraToSurface / max(viewDistance, 1e-4);
                if (dot(sceneNormal, viewDirection) < 0.0)
                    sceneNormal = -sceneNormal;

                float upwardFacing = smoothstep(-0.12, 0.62, sceneNormal.y);
                float lightFacing = pow(saturate(dot(sceneNormal, lightDirection)), 0.68);
                float surfaceLighting = lerp(0.055, 1.0, upwardFacing * lightFacing);

                // Preserve visible caustics at depth, but deliberately concentrate the strongest transmitted
                // sunlight on the first metres of water where the sand and shallow terrain should light up.
                float depthFade = 1.0 - saturate(depthBelowSurface / _MaxDepth);
                float shallowTransmission = 1.0 - smoothstep(1.5, 9.0, depthBelowSurface);
                float shallowEnergy = 0.82 + 0.18 * shallowTransmission;
                half3 sunlight = mainLight.color *
                    (mainLight.distanceAttenuation * mainLight.shadowAttenuation);
                // Keep the expensive-looking light pattern local to the player: full strength nearby,
                // smoothly fading before the underwater fog makes distant detail unreadable.
                float viewFade = 1.0 - smoothstep(_ViewDistance * 0.55, _ViewDistance, viewDistance);
                float amount = pattern * depthFade * surfaceLighting * sunElevation * shallowEnergy *
                    viewFade * _UnderwaterBlend * _CausticsIntensity;

                // Caustics carry the main light's colour and energy: they should fade with the sun,
                // rather than remain a self-lit cyan overlay under every lighting condition.
                return half4(_CausticsTint.rgb * sunlight * amount, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
