#ifndef KAVS_PROPS_COMMON_INCLUDED
#define KAVS_PROPS_COMMON_INCLUDED

// Подключать после Core.hlsl. Один и тот же cbuffer во всех проходах = совместимость с SRP Batcher.

CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    half _Ambient;
    half _Sway;
CBUFFER_END

struct LPAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    half4 color : COLOR;
    float2 uv : TEXCOORD0; // x = материал, y = вес качания на ветру
};

// uv.x = ID материала; uv.y = вес покачивания деревьев и кустов (ID 5–8).
float LP_SwayW(float2 uv)
{
    return (uv.x > 4.5 && uv.x < 8.5) ? uv.y : 0.0;
}

float3 LP_ApplySway(float3 posWS, float weight)
{
    // Static rocks have zero sway weight; avoid two trigonometric evaluations.
    if (weight <= 0.0001) return posWS;

    float s = weight * _Sway;
    float t = _Time.y;
    posWS.x += sin(t * 1.7 + posWS.x * 0.21 + posWS.z * 0.17) * s;
    posWS.z += cos(t * 1.3 + posWS.z * 0.19 - posWS.x * 0.13) * s;
    return posWS;
}

// The sway field changes the world-space XZ basis. Transform normals by the
// inverse-transpose Jacobian of that same field so lighting, depth normals and
// shadow bias follow the deformed geometry instead of the undeformed mesh.
float3 LP_ApplySwayNormal(float3 sourcePosWS, float3 normalWS, float weight)
{
    if (weight <= 0.0001) return normalWS;

    float s = weight * _Sway;
    float t = _Time.y;
    float phaseX = t * 1.7 + sourcePosWS.x * 0.21 + sourcePosWS.z * 0.17;
    float phaseZ = t * 1.3 + sourcePosWS.z * 0.19 - sourcePosWS.x * 0.13;
    float cosX = cos(phaseX);
    float sinZ = sin(phaseZ);

    float dxDx = 1.0 + s * 0.21 * cosX;
    float dxDz = s * 0.17 * cosX;
    float dzDx = s * 0.13 * sinZ;
    float dzDz = 1.0 - s * 0.19 * sinZ;
    float determinant = dxDx * dzDz - dxDz * dzDx;

    float3 deformedNormal = float3(
        dzDz * normalWS.x - dzDx * normalWS.z,
        determinant * normalWS.y,
        -dxDz * normalWS.x + dxDx * normalWS.z);
    return normalize(deformedNormal);
}

#endif
