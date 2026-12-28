#ifndef KAVS_TREE_CANOPY_INCLUDED
#define KAVS_TREE_CANOPY_INCLUDED

// Volume shading of the crown. CanopyShading (C#) repeats it for the impostor bake: change both together.

#define SP_CELL float2(0.25, 0.5)        // leaf atlas: 4 columns, 2 rows
#define SP_CORE_MASK_EXTENT 0.9

// gradient of an ellipsoid: linear in p, so it can be computed per vertex and interpolated
float3 SPEllipsoidGradient(float3 p, float3 centre, float3 radii)
{
    return (p - centre) / max(radii * radii, 1e-4);
}

// card and fragment normals blended toward the clump, then toward the whole crown (world space)
float3 SPCanopyNormal(float3 card, float3 clump, float3 crown, float fragmentBlend, float crownBlend)
{
    float3 n = normalize(lerp(card, normalize(clump), fragmentBlend));
    return normalize(lerp(n, normalize(crown), crownBlend) + float3(0, 0.15, 0));
}

// raw.x = height within the clump (-1..1), raw.y = height within the crown (0..1)
float SPCanopyHeight(float2 raw, float tone)
{
    float own = saturate(raw.x * 0.5 + 0.5);
    return saturate(own * 0.78 + saturate(raw.y) * 0.42 - 0.12 + tone);
}

float SPCanopyOcclusion(float2 raw, bool core)
{
    float own = saturate(raw.x * 0.5 + 0.5);
    float ao = lerp(0.55, 1.0, saturate(own * 0.7 + saturate(raw.y) * 0.6));
    return core ? ao * 0.82 : ao;
}

// flat bands of colour with short blends between them
float SPBanded(float t, float bands, float softness)
{
    float b = t * bands;
    float k = smoothstep(0.5 - softness, 0.5 + softness, frac(b));
    return saturate((floor(b) + k) / bands);
}

float3 SPGradient(float3 shade, float3 mid, float3 light, float t)
{
    return t < 0.5 ? lerp(shade, mid, t * 2.0) : lerp(mid, light, t * 2.0 - 1.0);
}

// distance along dir at which a ray from p leaves the clump
float SPClumpExit(float3 p, float3 dir, float3 centre, float3 radii)
{
    float3 o = (p - centre) / radii, d = dir / radii;
    float a = dot(d, d), b = dot(o, d), c = dot(o, o) - 1.0;
    return max(0.0, (-b + sqrt(max(0.0, b * b - a * c))) / a);
}

// 1 when cores hide this card from the octant the light comes from
float SPBuried(float bits, float3 lightOS)
{
    float octant = (lightOS.x > 0 ? 0.0 : 1.0) + (lightOS.y > 0 ? 0.0 : 2.0) + (lightOS.z > 0 ? 0.0 : 4.0);
    return step(1.0, fmod(floor(bits / exp2(octant) + 0.001), 2.0));
}

#endif
