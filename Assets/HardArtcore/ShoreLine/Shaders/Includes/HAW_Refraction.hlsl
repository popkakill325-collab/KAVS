#ifndef HAW_REFRACTION_INCLUDED
#define HAW_REFRACTION_INCLUDED

// Part of the include contract: parameter-driven, never reads water material properties.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#include "HAW_Depth.hlsl"

// Set per camera by ShoreLineFeature: 1 when the camera opaque texture exists this frame, else 0.
// Read it with UNITY_BRANCH and fall back to alpha blending when 0.
float _HAW_OpaqueTextureAvailable;

// Scene color behind the water, distorted in camera space. World-space XZ is not a screen-space
// direction: using it directly makes refraction rotate incorrectly as the third-person camera orbits.
// Very shallow water fades to zero so the beach does not shimmer; Fresnel damps distortion at grazing angles.
// surfaceEyeDepth: linear eye depth of the water surface at this pixel.
half3 HAW_Refraction(float2 screenUV, half3 normalWS, float strength, float surfaceEyeDepth,
                     float waterDepth, half fresnel)
{
    float3 normalVS = TransformWorldToViewDir(normalWS);
    float2 screenNormal = normalVS.xy;
#if UNITY_UV_STARTS_AT_TOP
    screenNormal.y = -screenNormal.y;
#endif
    float depthFade = smoothstep(0.25, 1.25, max(waterDepth, 0.0));
    float angleFade = 1.0 - 0.8 * saturate(fresnel);
    float2 refractedUV = saturate(screenUV + screenNormal * strength * depthFade * angleFade);
    float sceneEyeDepth = HAW_LinearEyeDepth(SampleSceneDepth(refractedUV));
    float2 uv = sceneEyeDepth < surfaceEyeDepth ? screenUV : refractedUV;
    return SampleSceneColor(uv);
}

#endif
