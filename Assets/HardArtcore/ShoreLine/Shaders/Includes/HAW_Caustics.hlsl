#ifndef HAW_CAUSTICS_INCLUDED
#define HAW_CAUSTICS_INCLUDED

// Part of the HardArtcore ShoreLine include contract: parameter-driven, never reads water material properties.

// One soft, world-projected caustic field. A low-frequency flow map gently bends the projection;
// mip bias and a wide remap soften the original texture so it reads as transmitted light, not hard diamonds.
half3 HAW_Caustics(float3 sceneWS, float waterDepth,
                   TEXTURE2D_PARAM(tex, smp), TEXTURE2D_PARAM(warpTex, warpSmp),
                   float tiling, float speed, float strength, float maxDepth, float time)
{
    float2 uv = sceneWS.xz * tiling;
    float warpA = SAMPLE_TEXTURE2D(warpTex, warpSmp,
        uv * 0.14 + time * speed * float2(0.11, -0.07) + float2(0.13, 0.71)).r;
    float warpB = SAMPLE_TEXTURE2D(warpTex, warpSmp,
        float2(uv.y, -uv.x) * 0.17 + time * speed * float2(-0.06, 0.09) + float2(0.63, 0.27)).r;
    float2 domainWarp = (float2(warpA, warpB) * 2.0 - 1.0) * 0.095;

    half caustic = SAMPLE_TEXTURE2D_BIAS(tex, smp,
        uv + domainWarp + time * speed * float2(0.31, 0.13), 1.15).r;
    half veins = smoothstep(0.16h, 0.86h, caustic);
    half pattern = lerp(caustic * 0.42h, veins, 0.58h);
    pattern = saturate(pattern * 0.76h + 0.045h);

    half depthFade = 1.0h - saturate(waterDepth / max(maxDepth, 1e-3));
    half shallowBoost = 1.0h - smoothstep(maxDepth * 0.20, maxDepth * 0.90, waterDepth);
    half energy = depthFade * (0.82h + 0.18h * shallowBoost);
    return (pattern * strength * energy).xxx;
}

#endif
