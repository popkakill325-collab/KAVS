#ifndef HAW_WAVES_INCLUDED
#define HAW_WAVES_INCLUDED

// GPU mirror of GerstnerWaves.cs. Each wave is (dirX, dirZ, steepness 0..1, wavelength m).
// Any change here must be mirrored in GerstnerWaves.cs (CPU height queries / buoyancy).

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

#define HAW_GRAVITY 9.8
#define HAW_MIN_WAVELENGTH 0.01
#define HAW_MIN_DIRECTION 1e-4

// Like HAW_GerstnerOffset, with wave i's displacement and slope scaled by weights[i] (generated ocean meshes). The
// steepness normalisation still counts every wave at full strength, so weights never change the near shape.
// phases[i] (radians) is added to wave i's phase: the material's _WavePhase, which WaterTuning re-bases whenever it
// changes a wave at runtime, so the surface never jumps.
float3 HAW_GerstnerOffsetWeighted(float3 positionWS, float4 waves[4], int waveCount, float speed, float time, float4 phases,
                                  float4 weights, out float3 normalWS)
{
    int count = clamp(waveCount, 0, 4);

    // When the total steepness exceeds 1 the surface would fold over itself; scale every wave down.
    float totalSteepness = 0.0;
    for (int s = 0; s < count; s++)
        totalSteepness += length(waves[s].xy) >= HAW_MIN_DIRECTION ? saturate(waves[s].z) : 0.0;
    float steepnessScale = totalSteepness > 1.0 ? 1.0 / totalSteepness : 1.0;

    float3 offset = 0.0;
    float3 tangent = float3(1.0, 0.0, 0.0);
    float3 binormal = float3(0.0, 0.0, 1.0);

    for (int i = 0; i < count; i++)
    {
        float4 w = waves[i];
        float len = length(w.xy);
        if (len < HAW_MIN_DIRECTION)
            continue;
        float2 d = w.xy / len;

        float k = TWO_PI / max(w.w, HAW_MIN_WAVELENGTH);
        float c = sqrt(HAW_GRAVITY / k) * speed;
        float q = saturate(w.z) * steepnessScale;
        float a = q / k * weights[i];
        q *= weights[i];
        float f = k * (dot(d, positionWS.xz) - c * time) + phases[i];
        float sinF, cosF;
        sincos(f, sinF, cosF);

        offset += float3(d.x * a * cosF, a * sinF, d.y * a * cosF);

        tangent += float3(-d.x * d.x * q * sinF, d.x * q * cosF, -d.x * d.y * q * sinF);
        binormal += float3(-d.x * d.y * q * sinF, d.y * q * cosF, -d.y * d.y * q * sinF);
    }

    // At a steepness-1 crest the tangent collapses to zero length; fall back to up instead of returning NaN.
    float3 n = cross(binormal, tangent);
    normalWS = dot(n, n) > 1e-8 ? normalize(n) : float3(0.0, 1.0, 0.0);
    return offset;
}

// Returns the displacement of the surface point that starts at positionWS (XZ used) and its world normal.
// phases: per-wave phase offsets in radians (the water material's _WavePhase).
float3 HAW_GerstnerOffset(float3 positionWS, float4 waves[4], int waveCount, float speed, float time, float4 phases,
                          out float3 normalWS)
{
    return HAW_GerstnerOffsetWeighted(positionWS, waves, waveCount, speed, time, phases, 1.0, normalWS);
}

// Same, with no phase offsets.
float3 HAW_GerstnerOffset(float3 positionWS, float4 waves[4], int waveCount, float speed, float time, out float3 normalWS)
{
    return HAW_GerstnerOffset(positionWS, waves, waveCount, speed, time, 0.0, normalWS);
}

// Largest possible displacement (mirror of GerstnerWaves.MaxAmplitude). Used to normalize crest height.
float HAW_GerstnerMaxAmplitude(float4 waves[4], int waveCount)
{
    int count = clamp(waveCount, 0, 4);
    float totalSteepness = 0.0;
    for (int s = 0; s < count; s++)
        totalSteepness += length(waves[s].xy) >= HAW_MIN_DIRECTION ? saturate(waves[s].z) : 0.0;
    float steepnessScale = totalSteepness > 1.0 ? 1.0 / totalSteepness : 1.0;

    float sum = 0.0;
    for (int i = 0; i < count; i++)
        if (length(waves[i].xy) >= HAW_MIN_DIRECTION)
            sum += saturate(waves[i].z) * steepnessScale / (TWO_PI / max(waves[i].w, HAW_MIN_WAVELENGTH));
    return sum;
}

// Shallow Water Damping: wave displacement multiplier for water waterDepth meters deep. 0 at the shoreline, easing
// up to 1 at dampingDepth and below (smoothstep). Mirror of GerstnerWaves.ShallowWaterDamping.
float HAW_ShallowWaterDamping(float waterDepth, float dampingDepth)
{
    float t = saturate(waterDepth / max(dampingDepth, 1e-3));
    return t * t * (3.0 - 2.0 * t);
}

// Ocean Wave Distance. Mirror of OceanLod.cs (any change must be mirrored there).
// lod = (fine spacing, max snap offset, ring count, 0). halfSizes0/1 = the layout's HalfSizes[0..7]: [0] is the centre grid's
// half-size, [k] ring k's outer half-size. ring is the vertex's ring index (0 = centre grid).
float HAW_OceanHalfSize(int index, float4 halfSizes0, float4 halfSizes1)
{
    // HLSL evaluates both arms of ?:, so index only in range: an out-of-range read is undefined on GLES, Vulkan and Metal.
    int i = clamp(index, 0, 7);
    float halfSize = i < 4 ? halfSizes0[i & 3] : halfSizes1[i & 3];
    return index < 0 ? 0.0 : halfSize;
}

// 0 at the ring's inner edge, 1 at its outer edge, for any snap offset. cameraDistance = Chebyshev distance (max of |dx|, |dz|)
// from the camera to the vertex.
float HAW_OceanMorph(float ring, float cameraDistance, float4 lod, float4 halfSizes0, float4 halfSizes1)
{
    int k = (int)round(ring);
    float outer = HAW_OceanHalfSize(k, halfSizes0, halfSizes1);
    float band = 0.25 * (outer - HAW_OceanHalfSize(k - 1, halfSizes0, halfSizes1));
    return saturate((cameraDistance - (outer - lod.y - band)) / band);
}

// 1 while the spacing is under a third of the wavelength, 0 from half the wavelength.
float HAW_OceanSpacingWeight(float wavelength, float spacing)
{
    float wl = max(wavelength, HAW_MIN_WAVELENGTH);
    return 1.0 - smoothstep(wl / 3.0, wl / 2.0, spacing);
}

// Weight 0..1 of a wave for a vertex in this ring, blending to the next ring's spacing across the morph band.
float HAW_OceanWaveWeight(float wavelength, float ring, float cameraDistance, float4 lod, float4 halfSizes0, float4 halfSizes1)
{
    int k = (int)round(ring);
    float spacing = lod.x * exp2((float)k);
    // Beyond the last ring the next spacing counts as infinite.
    float next = k < (int)round(lod.z) ? HAW_OceanSpacingWeight(wavelength, spacing * 2.0) : 0.0;
    return lerp(HAW_OceanSpacingWeight(wavelength, spacing), next, HAW_OceanMorph(ring, cameraDistance, lod, halfSizes0, halfSizes1));
}

// A vertex of a generated ocean mesh, before waves. Moves positionOS (object space) toward the coarser ring's lattice by the
// ring's morph and returns the four waves' weights. ring = the mesh's UV1.x; cameraOS = the camera in object space;
// objectScale = world metres per object unit (wavelengths are in world metres, the layout in object units).
float4 HAW_OceanVertex(inout float3 positionOS, float ring, float3 cameraOS, float objectScale, float4 wavelengths,
                       float4 lod, float4 halfSizes0, float4 halfSizes1)
{
    // The skirt's outer corners (ring = Rings + 1): flat and fixed.
    if (ring > lod.z + 0.5)
        return 0.0;
    // Odd vertices slide onto their even neighbour, so a ring's outer edge has the coarser ring's shape. Not the last ring:
    // the snap step is its own spacing, so its odd vertices change every snap (a pop), and the skirt fans onto all of them.
    if (ring < lod.z - 0.5)
    {
        float distance0 = max(abs(cameraOS.x - positionOS.x), abs(cameraOS.z - positionOS.z));
        float spacing = lod.x * exp2(round(ring));
        float2 index = round(positionOS.xz / spacing);
        float2 odd = index - 2.0 * floor(index * 0.5);
        positionOS.xz -= odd * spacing * HAW_OceanMorph(ring, distance0, lod, halfSizes0, halfSizes1);
    }
    // Weights from where the vertex ended up: a collapsed vertex then gets exactly its neighbour's, so they draw as one point.
    float cameraDistance = max(abs(cameraOS.x - positionOS.x), abs(cameraOS.z - positionOS.z));
    // HAW_OceanWaveWeight for all four waves at once: one morph, two vector smoothsteps (it runs on every ocean vertex).
    float spacing = lod.x * objectScale * exp2(round(ring));
    float4 wl = max(wavelengths, HAW_MIN_WAVELENGTH);
    float4 here = 1.0 - smoothstep(wl / 3.0, wl / 2.0, spacing);
    float4 next = ring < lod.z - 0.5 ? 1.0 - smoothstep(wl / 3.0, wl / 2.0, spacing * 2.0) : 0.0;
    return lerp(here, next, HAW_OceanMorph(ring, cameraDistance, lod, halfSizes0, halfSizes1));
}

#endif
