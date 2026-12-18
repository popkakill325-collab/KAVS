#ifndef HAW_FOAM_INCLUDED
#define HAW_FOAM_INCLUDED

// Foam uses one shared, animated field. Two low-frequency samples warp the domain;
// the final foam sample is therefore not a set of static dots or a straight scrolling sheet.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

half HAW_AnimatedFoamNoise(float2 uvWS, float tiling, float2 scroll,
                           TEXTURE2D_PARAM(foamTex, foamSampler))
{
    float2 domainUV = uvWS * (tiling * 0.18);
    float2 flowUV = float2(uvWS.y, -uvWS.x) * (tiling * 0.23);

    half warpX = SAMPLE_TEXTURE2D(foamTex, foamSampler,
        domainUV + float2(scroll.y * 2.4, -scroll.x * 2.1) + float2(0.13, 0.71)).r;
    half warpY = SAMPLE_TEXTURE2D(foamTex, foamSampler,
        flowUV + float2(-scroll.x * 1.8, scroll.y * 2.6) + float2(0.63, 0.27)).r;

    float2 domainWarp = (float2(warpX, warpY) * 2.0 - 1.0) * 0.18;
    return SAMPLE_TEXTURE2D(foamTex, foamSampler, uvWS * tiling + scroll + domainWarp).r;
}

// Broken foam line where the scene touches the water. 1 at contact, fading out by width metres of depth.
half HAW_IntersectionFoam(float waterDepth, half noise, float width, float softness)
{
    half s = max(softness, 0.01);
    half threshold = lerp(-s, 1.0 + s, saturate(waterDepth / max(width, 1e-3)));
    return smoothstep(threshold - s, threshold + s, noise);
}

// Sparse open-ocean foam, weighted by crests. It uses the same moving, domain-warped foam field as the shore.
half HAW_SurfaceFoam(half noise, half crestFactor, float amount, float crest)
{
    half threshold = 1.0 - saturate(amount + crestFactor * crest);
    return smoothstep(threshold, threshold + 0.1, noise) * step(1e-4, 1.0 - threshold);
}

// Broken foam bands moving toward shore. Noise also perturbs their phase, so the waterline is not a set of perfect rings.
half HAW_ShoreWaves(float waterDepth, half noise, float count, float speed, float width, float range, float time)
{
    float d = waterDepth / max(range, 1e-3);
    if (d >= 1.0)
        return 0.0;

    float phase = frac(d * max(count, 1.0) + time * speed + ((float)noise - 0.5) * 0.2);
    half band = 1.0 - saturate(abs(phase - 0.5) / max(width * 0.5, 1e-3));
    half breakup = lerp(0.55, 1.0, smoothstep(0.12, 0.82, noise));
    return saturate(band * breakup) * (1.0 - d);
}

// Add-on foam: the Surface Effects alpha is a density, broken up per pixel by the foam texture.
half HAW_EffectsFoam(half density, half noise)
{
    return saturate((noise - (1.0 - density)) / 0.3 + density * density * density * density);
}

#endif
