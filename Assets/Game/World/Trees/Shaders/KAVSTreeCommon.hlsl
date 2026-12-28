#ifndef SOLARPUNK_COMMON_INCLUDED
#define SOLARPUNK_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

// set by KAVSTreeWind: xyz = direction, w = strength. All zero = built in gentle breeze.
float4 _SPWind;

// wind: x = trunk sway, y = branch bend, z = branch phase, w = leaf flutter
float3 SPWindOffset(float3 positionWS, float4 wind, float amount)
{
    float3 origin = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
    float3 dir = _SPWind.w > 0 ? normalize(_SPWind.xyz + 1e-4) : float3(0.8, 0, 0.6);
    float strength = (_SPWind.w > 0 ? _SPWind.w : 0.5) * amount;
    float phase = dot(origin.xz, float2(0.13, 0.17));
    float t = _Time.y;
    float gust = 0.65 + 0.35 * sin(t * 0.7 + dot(positionWS.xz, dir.xz) * 0.15 + phase);
    float trunk = (sin(t * 1.1 + phase) * 0.5 + 0.6) * wind.x * 0.22;
    // branch motion depends only on the branch weight and phase, so joints never open
    float branch = sin(t * 2.2 + wind.z * 6.2831 + phase) * wind.y * 0.09;
    float flutter = sin(t * 6.5 + dot(positionWS, float3(2.1, 1.7, 2.6))) * wind.w * 0.025;
    float3 offset = dir * (trunk + branch) * gust;
    offset.y += branch * 0.4 + flutter;
    return offset * strength;
}

// Painted toon light: a soft step from a cool shade to the sunlit colour. The crown gradient itself is
// baked into vertex colours, so the picture stays close to the palette under any sun intensity.
float3 SPToon(float3 albedo, float3 n, float3 positionWS, float ao, bool leaf,
              float shadowStrength, float backLight)
{
    float3 v = GetWorldSpaceNormalizeViewDir(positionWS);
    Light probe = GetMainLight();
    // leaves look up their shadow well toward the sun: a crown shades itself as masses, not card by card
    float3 shadowPos = positionWS + probe.direction * (leaf ? 0.35 : 0.1);
    Light sun = GetMainLight(TransformWorldToShadowCoord(shadowPos), positionWS, half4(1, 1, 1, 1));
    float shadow = lerp(1.0, sun.shadowAttenuation, leaf ? shadowStrength : 0.85);

    // strong suns are capped so colours do not burn out; dim and tinted suns still work
    float3 tint = sun.color / max(1.0, max(sun.color.r, max(sun.color.g, sun.color.b)));
    tint *= sun.distanceAttenuation;

    float ndl = dot(n, sun.direction);
    float lit = smoothstep(leaf ? -0.5 : -0.15, leaf ? 0.75 : 0.35, ndl) * shadow;
    float3 color = albedo * lerp(float3(0.6, 0.68, 0.84), float3(1.08, 1.08, 1.08), lit) * tint;
    color += albedo * max(SampleSH(n), 0.0) * 0.12;
    color *= lerp(0.72, 1.0, ao);

    if (leaf)
    {
        // a warm glow when looking into the sun
        float back = pow(saturate(-dot(v, sun.direction)), 4.0);
        color += albedo * tint * (back * backLight * shadow * ao);
    }
    return color;
}

// URP PBR (the same model as URP Lit and the chopped wood), metallic 0.
half3 SPLit(float3 albedo, float3 n, float3 positionWS, float4 positionCS, float4 shadowCoord,
            float smoothness, float occlusion, float fog)
{
    SurfaceData surface = (SurfaceData)0;
    surface.albedo = albedo;
    surface.smoothness = smoothness;
    surface.occlusion = occlusion;
    surface.normalTS = float3(0, 0, 1);
    surface.alpha = 1;

    InputData data = (InputData)0;
    data.positionWS = positionWS;
    data.positionCS = positionCS;
    data.normalWS = n;
    data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    data.shadowCoord = shadowCoord;
    data.fogCoord = InitializeInputDataFog(float4(positionWS, 1), fog);
    data.bakedGI = SampleSH(n);
    data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    data.shadowMask = half4(1, 1, 1, 1);
    return UniversalFragmentPBR(data, surface).rgb;
}

// Foliage: PBR plus the light a thin leaf lets through (wrapped diffuse and a glow against the sun).
half3 SPLitLeaf(float3 albedo, float3 n, float3 positionWS, float4 positionCS, float ao, float fog,
                float smoothness, float wrap, float shadowStrength, float backLight)
{
    Light probe = GetMainLight();
    float4 shadowCoord = TransformWorldToShadowCoord(positionWS + probe.direction * 0.35);
    float3 color = SPLit(albedo, n, positionWS, positionCS, shadowCoord, smoothness, ao, fog);

    Light sun = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
    float shadow = lerp(1.0, sun.shadowAttenuation, shadowStrength) * sun.distanceAttenuation;
    float ndl = dot(n, sun.direction);
    float through = saturate((ndl + wrap) / (1.0 + wrap)) - saturate(ndl);
    float3 v = GetWorldSpaceNormalizeViewDir(positionWS);
    float back = pow(saturate(-dot(v, sun.direction)), 4.0) * backLight;
    color += albedo * sun.color * ((through + back) * shadow * ao);
    return color;
}

float3 SPToLinear(float3 c)
{
#if defined(UNITY_COLORSPACE_GAMMA)
    return c;
#else
    return SRGBToLinear(c);
#endif
}

#endif
