#ifndef HAW_ALIVE_INCLUDED
#define HAW_ALIVE_INCLUDED

// "Alive water" shading helpers. Part of the include contract: functions take their inputs as parameters and never
// read water material properties.

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

// Hash without sine: stable in fp32 for the coordinates a world cell grid produces.
float HAW_Hash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Unit wind direction from the material's vector, (0,0) when it is unset.
float2 HAW_SafeWind(float2 wind)
{
    float len = length(wind);
    return len > 1e-4 ? wind / len : float2(0.0, 0.0);
}

// 0..1 steepness of a unit normal: rise/run divided by shadingBoost (the shading-only slope exaggeration), so the
// result describes the real wave. 0 below `threshold`, 1 from threshold + range.
half HAW_Steepness(half3 normalWS, half shadingBoost, half threshold, half range)
{
    half slope = length(normalWS.xz) / max(normalWS.y, 0.2h) / max(shadingBoost, 1.0h);
    return saturate((slope - threshold) / max(range, 1e-3h));
}

// Light through a thin crest: bright when looking toward the sun through the wave, plus a faint all-round lift,
// both scaled by the crest height (0 in troughs). `tint` carries the strength.
half3 HAW_AliveSubsurface(half3 normalWS, half3 viewDirWS, half3 lightDir, half3 lightColor, half crest01, half3 tint)
{
    float3 bent = normalize(float3(lightDir) + float3(normalWS) * 0.4);
    half back = saturate(dot(viewDirWS, -half3(bent)));
    back *= back;
    back *= back;
    return tint * lightColor * (crest01 * (back + 0.2h));
}

// Twinkling sun glitter: a grid of tiny facets, each tilted at random and wobbling at its own rate; a facet flashes
// when its mirror direction hits the eye. Only the sun's glint path lights up. Returns 0..1, multiply by sun color.
// viewDistance fades it out before the cells shrink below a pixel.
half HAW_Glitter(float3 positionWS, half3 normalWS, half3 viewDirWS, half3 lightDir, float time,
                 float cellsPerMeter, float viewDistanceSq, float fadeNear, float fadeFar)
{
    // Most ocean fragments are farther than the 90 m glitter range. Return before hashing, trigonometry and pow.
    if (viewDistanceSq >= fadeFar * fadeFar)
        return 0.0h;

    float viewDistance = viewDistanceSq <= fadeNear * fadeNear
        ? fadeNear
        : sqrt(max(viewDistanceSq, 0.0));
    float2 p = positionWS.xz * cellsPerMeter;
    float2 cell = floor(p);
    float2 local = frac(p) - 0.5;
    float h1 = HAW_Hash21(cell);
    float h2 = HAW_Hash21(cell + 17.31);

    float phase = h1 * TWO_PI + time * (1.2 + 2.0 * h2);
    float2 tilt = float2(sin(phase), cos(phase * 1.37 + h2 * TWO_PI)) * 0.16;
    float3 facet = normalize(float3(normalWS) + float3(tilt.x, 0.0, tilt.y));
    float3 halfDir = normalize(float3(lightDir) + float3(viewDirWS));

    float lobe = pow(saturate(dot(facet, halfDir)), 600.0);
    float disc = 1.0 - smoothstep(0.2, 0.5, length(local));
    float twinkle = 0.5 + 0.5 * sin(phase * 2.3 + 1.7);
    float fade = viewDistanceSq <= fadeNear * fadeNear
        ? 1.0
        : 1.0 - smoothstep(fadeNear, fadeFar, viewDistance);
    return (half)(lobe * disc * twinkle * fade);
}

#endif
