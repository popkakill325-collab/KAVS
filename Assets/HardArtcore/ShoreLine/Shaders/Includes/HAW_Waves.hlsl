#ifndef HAW_WAVES_INCLUDED
#define HAW_WAVES_INCLUDED

// GPU mirror of GerstnerWaves.cs. Each wave is (dirX, dirZ, steepness 0..1, wavelength m).
// Any change here must be mirrored in GerstnerWaves.cs (CPU height queries / buoyancy).

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

#define HAW_GRAVITY 9.8
#define HAW_MIN_WAVELENGTH 0.01
#define HAW_MIN_DIRECTION 1e-4


 #if defined(_KAVS_NOISE_WAVES)
// KAVS ocean: time-evolving, domain-warped 3D value noise. No directional sine-wave trains.
 // Each layer is (seedOffsetX, seedOffsetZ, heightAmplitude, featureSizeInMetres).
uint HAW_NoiseHash(int3 cell)
{
    uint h = (uint)cell.x * 374761393u + (uint)cell.y * 668265263u + (uint)cell.z * 2147483647u;
    h ^= 0x9E3779B9u;
    h = (h ^ (h >> 13)) * 1274126177u;
    h ^= h >> 16;
    return h;
}
float HAW_NoiseHashSigned(int3 cell)
{
    return (HAW_NoiseHash(cell) & 0x00ffffffu) * (2.0 / 16777215.0) - 1.0;
}
float HAW_NoiseFade(float t) { return t * t * (3.0 - 2.0 * t); }
float HAW_NoiseFadeDerivative(float t) { return 6.0 * t * (1.0 - t); }
void HAW_ValueNoise3(float3 p, out float value, out float3 gradient)
{
    int3 cell = (int3)floor(p);
    float3 f = frac(p);
    float3 u = float3(HAW_NoiseFade(f.x), HAW_NoiseFade(f.y), HAW_NoiseFade(f.z));
    float c000 = HAW_NoiseHashSigned(cell + int3(0,0,0));
    float c100 = HAW_NoiseHashSigned(cell + int3(1,0,0));
    float c010 = HAW_NoiseHashSigned(cell + int3(0,1,0));
    float c110 = HAW_NoiseHashSigned(cell + int3(1,1,0));
    float c001 = HAW_NoiseHashSigned(cell + int3(0,0,1));
    float c101 = HAW_NoiseHashSigned(cell + int3(1,0,1));
    float c011 = HAW_NoiseHashSigned(cell + int3(0,1,1));
    float c111 = HAW_NoiseHashSigned(cell + int3(1,1,1));
    float x00 = lerp(c000,c100,u.x), x10 = lerp(c010,c110,u.x);
    float x01 = lerp(c001,c101,u.x), x11 = lerp(c011,c111,u.x);
    float y0 = lerp(x00,x10,u.y), y1 = lerp(x01,x11,u.y);
    value = lerp(y0,y1,u.z);
    float dx0 = lerp(c100-c000,c110-c010,u.y);
    float dx1 = lerp(c101-c001,c111-c011,u.y);
    gradient.x = lerp(dx0,dx1,u.z) * HAW_NoiseFadeDerivative(f.x);
    gradient.y = lerp(x10-x00,x11-x01,u.z) * HAW_NoiseFadeDerivative(f.y);
    gradient.z = (y1-y0) * HAW_NoiseFadeDerivative(f.z);
}
float HAW_NoiseFadeSecondDerivative(float t) { return 6.0 - 12.0 * t; }
// Same noise as HAW_ValueNoise3, plus the Hessian of its XZ plane: hessian = (xx, xz, zz).
void HAW_ValueNoise3Hessian(float3 p, out float value, out float3 gradient, out float3 hessian)
{
    int3 cell = (int3)floor(p);
    float3 f = frac(p);
    float3 u = float3(HAW_NoiseFade(f.x), HAW_NoiseFade(f.y), HAW_NoiseFade(f.z));
    float c000 = HAW_NoiseHashSigned(cell + int3(0,0,0));
    float c100 = HAW_NoiseHashSigned(cell + int3(1,0,0));
    float c010 = HAW_NoiseHashSigned(cell + int3(0,1,0));
    float c110 = HAW_NoiseHashSigned(cell + int3(1,1,0));
    float c001 = HAW_NoiseHashSigned(cell + int3(0,0,1));
    float c101 = HAW_NoiseHashSigned(cell + int3(1,0,1));
    float c011 = HAW_NoiseHashSigned(cell + int3(0,1,1));
    float c111 = HAW_NoiseHashSigned(cell + int3(1,1,1));
    float x00 = lerp(c000,c100,u.x), x10 = lerp(c010,c110,u.x);
    float x01 = lerp(c001,c101,u.x), x11 = lerp(c011,c111,u.x);
    float y0 = lerp(x00,x10,u.y), y1 = lerp(x01,x11,u.y);
    value = lerp(y0,y1,u.z);
    float dx00 = c100-c000, dx10 = c110-c010, dx01 = c101-c001, dx11 = c111-c011;
    float ax = lerp(lerp(dx00,dx10,u.y),lerp(dx01,dx11,u.y),u.z);
    float ay = lerp(x10-x00,x11-x01,u.z);
    float dfx = HAW_NoiseFadeDerivative(f.x), dfy = HAW_NoiseFadeDerivative(f.y);
    gradient.x = ax * dfx;
    gradient.y = ay * dfy;
    gradient.z = (y1-y0) * HAW_NoiseFadeDerivative(f.z);
    hessian.x = ax * HAW_NoiseFadeSecondDerivative(f.x);
    hessian.y = dfx * dfy * lerp(dx10-dx00,dx11-dx01,u.z);
    hessian.z = ay * HAW_NoiseFadeSecondDerivative(f.y);
}
float HAW_NoiseOceanMaxAmplitude(float4 layers[4], int layerCount)
{
    float maximum = 0.0;
    int count = clamp(layerCount,0,4);
    for (int i=0;i<count;i++) maximum += abs(layers[i].z);
    return maximum;
}
// Wind-driven travel and gust patches (mirror of KAVSWaveStyle / KAVSNoiseWaves.SampleHeight).
// style = (windX, windZ, drift, gust). Layer i travels along the wind rotated by a fixed per-layer angle, at drift * the
// deep-water phase speed of a two-cell wave. All-zero style reproduces the original in-place ocean exactly.
static const float4 HAW_LayerWindCos = float4(1.0, 0.87758256, 0.79608380, 0.45359612);
static const float4 HAW_LayerWindSin = float4(0.0, 0.47942554, -0.60518641, 0.89120736);
#define HAW_DRIFT_SPEED_SCALE 1.77
#define HAW_MAX_GUST 0.8

#define HAW_MIN_JACOBIAN 0.15

// normalBoost exaggerates the SHADING slope only (the displacement, and so buoyancy, is unchanged): the sea's real
// slopes are ~2 degrees, which light barely sees.
// chop > 0 also moves the surface points sideways along the wave slope (offset = chop * layer amplitude * noise gradient)
// so crests pinch and troughs widen. The returned offset is (dx, height, dz); `jacobian` is the determinant of the
// sideways mapping (1 = undisturbed, < 1 = points bunched up, a pinched crest, <= 0 = folded over) and the normal is that
// of the displaced surface. Mirror of KAVSNoiseWaves.Evaluate; chop 0 is the surface without chop.
float3 HAW_NoiseOceanOffset(float3 positionWS, float4 layers[4], int layerCount, float speed, float time,
                            float4 phases, float4 weights, float4 style, float chop, float normalBoost,
                            out float3 normalWS, out float jacobian)
{
    jacobian=1.0;
    int count = clamp(layerCount,0,4);
    if (count==0) { normalWS=float3(0,1,0); return 0.0; }
    const float warpScale=0.0065, warpAmount=8.0;
    float warpTime=time*speed/120.0, warpX, warpZ;
    float3 gradX,gradZ;
    HAW_ValueNoise3(float3(positionWS.x*warpScale+layers[0].x+17.17,
        positionWS.z*warpScale+layers[0].y-31.7,warpTime+phases.x*0.1),warpX,gradX);
    HAW_ValueNoise3(float3(positionWS.x*warpScale+layers[0].x-53.1,
        positionWS.z*warpScale+layers[0].y+79.3,warpTime+phases.x*0.1+19.7),warpZ,gradZ);
    float2 warp=float2(warpX,warpZ)*warpAmount;
    float2 warpDx=float2(gradX.x,gradZ.x)*(warpScale*warpAmount);
    float2 warpDz=float2(gradX.y,gradZ.y)*(warpScale*warpAmount);

    float drift=max(style.z,0.0);
    float gust=clamp(style.w,0.0,HAW_MAX_GUST);
    float gustScale=1.0+gust*warpX;
    float2 gustGradient=float2(gradX.x,gradX.y)*(gust*warpScale);
    float windLength=length(style.xy);
    float2 wind=windLength>1e-4 ? style.xy/windLength : float2(0.0,0.0);
    float chopStrength=clamp(chop,0.0,3.0);

    float displacement=0.0;
    float2 slope=0.0;
    float2 chopOffset=0.0;
    float3 chopM=0.0; // sum of k/featureSize * Hessian: (xx, xz, zz)
    for(int i=0;i<count;i++)
    {
        float4 layer=layers[i];
        float featureSize=max(abs(layer.w),0.25);
        float inv=1.0/featureSize;
        float cs=HAW_LayerWindCos[i], sn=HAW_LayerWindSin[i];
        float travel=drift*speed*HAW_DRIFT_SPEED_SCALE*sqrt(featureSize)*time;
        float2 advect=float2(wind.x*cs-wind.y*sn, wind.x*sn+wind.y*cs)*travel;
        float3 q=float3((positionWS.x+warp.x-advect.x)*inv+layer.x,
            (positionWS.z+warp.y-advect.y)*inv+layer.y,time*speed*inv+phases[i]);
        float n; float3 g;
        float amplitude=layer.z*weights[i];
        if(chopStrength>0.0)
        {
            float3 hess;
            HAW_ValueNoise3Hessian(q,n,g,hess);
            float k=chopStrength*amplitude*gustScale;
            chopOffset+=k*g.xy;
            chopM+=(k*inv)*hess;
        }
        else
        {
            HAW_ValueNoise3(q,n,g);
        }
        displacement+=n*amplitude*gustScale;
        slope.x+=amplitude*(gustScale*inv*(g.x*(1.0+warpDx.x)+g.y*warpDx.y)+gustGradient.x*n);
        slope.y+=amplitude*(gustScale*inv*(g.x*warpDz.x+g.y*(1.0+warpDz.y))+gustGradient.y*n);
    }
    float2 sideways=0.0;
    if(chopStrength>0.0)
    {
        sideways=chopOffset;
        float mxx=1.0+chopM.x, mxz=chopM.y, mzz=1.0+chopM.z;
        jacobian=mxx*mzz-mxz*mxz;
        float inverseDet=1.0/max(jacobian,HAW_MIN_JACOBIAN);
        slope=float2((mzz*slope.x-mxz*slope.y)*inverseDet,(mxx*slope.y-mxz*slope.x)*inverseDet);
    }
    float shadeSlope=1.0+max(normalBoost,0.0);
    normalWS=normalize(float3(-slope.x*shadeSlope,1.0,-slope.y*shadeSlope));
    return float3(sideways.x,displacement,sideways.y);
}
float3 HAW_NoiseOceanOffset(float3 positionWS, float4 layers[4], int layerCount, float speed, float time,
                            float4 phases, float4 weights, float4 style, float normalBoost, out float3 normalWS)
{
    float jacobian;
    float3 offset=HAW_NoiseOceanOffset(positionWS,layers,layerCount,speed,time,phases,weights,style,0.0,normalBoost,normalWS,jacobian);
    return float3(0.0,offset.y,0.0);
}
float3 HAW_NoiseOceanOffset(float3 positionWS, float4 layers[4], int layerCount, float speed, float time,
                            float4 phases, float4 weights, out float3 normalWS)
{
    return HAW_NoiseOceanOffset(positionWS,layers,layerCount,speed,time,phases,weights,0.0,0.0,normalWS);
}

// Like HAW_GerstnerOffset, with wave i's displacement and slope scaled by weights[i] (generated ocean meshes). The
// steepness normalisation still counts every wave at full strength, so weights never change the near shape.
// phases[i] (radians) is added to wave i's phase: the material's _WavePhase, which WaterTuning re-bases whenever it
// changes a wave at runtime, so the surface never jumps.
#endif // _KAVS_NOISE_WAVES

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

