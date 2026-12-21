#ifndef HAW_CAUSTICS_INCLUDED
#define HAW_CAUSTICS_INCLUDED

// Part of the include contract: parameter-driven, never reads water material properties.

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

// Caustic light on shallow geometry. Low-frequency self-warp breaks the texture's repetition;
// a sharp remap restores bright, narrow light veins after the two warp samples have softened them.
half3 HAW_Caustics(float3 sceneWS, float waterDepth, TEXTURE2D_PARAM(tex, smp),
                   float tiling, float speed, float strength, float maxDepth, float time)
{
    float2 uv = sceneWS.xz * tiling;

    float warpA = SAMPLE_TEXTURE2D(tex, smp,
        uv * 0.17 + time * speed * float2(0.13, -0.09) + float2(0.13, 0.71)).r;
    float warpB = SAMPLE_TEXTURE2D(tex, smp,
        float2(uv.y, -uv.x) * 0.21 + time * speed * float2(-0.08, 0.12) + float2(0.63, 0.27)).r;
    float2 domainWarp = (float2(warpA, warpB) * 2.0 - 1.0) * 0.22;

    half caustic = SAMPLE_TEXTURE2D(tex, smp,
        uv + domainWarp + time * speed * float2(1.0, 0.4)).r;
    half pattern = smoothstep(0.28h, 0.68h, caustic);
    pattern = pow(saturate(pattern), 0.72h);

    half depthFade = 1.0h - saturate(waterDepth / max(maxDepth, 1e-3));
    half shallowBoost = 1.0h - smoothstep(maxDepth * 0.22, maxDepth * 0.88, waterDepth);
    half energy = depthFade * (0.78h + 0.62h * shallowBoost);
    return (pattern * strength * energy).xxx;
}

#endif
