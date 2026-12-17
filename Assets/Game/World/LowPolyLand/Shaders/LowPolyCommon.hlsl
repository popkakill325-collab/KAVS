#ifndef LOWPOLY_COMMON_INCLUDED
#define LOWPOLY_COMMON_INCLUDED

// Подключать после Core.hlsl. Один и тот же cbuffer во всех проходах = совместимость с SRP Batcher.

TEXTURE2D(_DetailTex);
SAMPLER(sampler_DetailTex);

CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    half _Ambient;
    half _Sway;
    half _DetailStrength;
    half _DetailScale;
    half _CaveDark;
    half _OreGlow;
    float4 _DetailTex_ST;
CBUFFER_END

struct LPAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    half4 color : COLOR;
    float2 uv : TEXCOORD0; // x = материал, y = вес качания на ветру
};

// uv.x = материал, uv.y = раскачивание (деревья, мат. 5–8) или глубина/темнота (рельеф).
float LP_SwayW(float2 uv)
{
    return (uv.x > 4.5 && uv.x < 8.5) ? uv.y : 0.0;
}

float3 LP_ApplySway(float3 posWS, float weight)
{
    // Terrain and cave vertices have zero sway weight; avoid two trigonometric evaluations.
    if (weight <= 0.0001) return posWS;

    float s = weight * _Sway;
    float t = _Time.y;
    posWS.x += sin(t * 1.7 + posWS.x * 0.21 + posWS.z * 0.17) * s;
    posWS.z += cos(t * 1.3 + posWS.z * 0.19 - posWS.x * 0.13) * s;
    return posWS;
}

// Текстура по мировым координатам с выбором проекции по нормали (без UV у мешей).
half3 LP_Tri(float3 p, half3 n, float s)
{
    // Most terrain faces are close to horizontal: the XZ projection is sufficient there.
    // Keep full triplanar blending for cliffs, cave walls, and steep slopes.
    if (abs(n.y) > 0.85h)
        return SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p.xz * s).rgb;

    half3 w = pow(abs(n), 4);
    w /= (w.x + w.y + w.z + 1e-4h);
    half3 tx = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p.zy * s).rgb;
    half3 ty = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p.xz * s).rgb;
    half3 tz = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p.xy * s).rgb;
    return tx * w.x + ty * w.y + tz * w.z;
}

// Множитель яркости по материалу: 0 дёрн, 1 грунт, 2 камень, 3 песок, 4 снег, 5 кора, 6 берёза, 7 листва, 8 хвоя
half LP_Detail(half mat, float3 p, half3 n)
{
    float k = _DetailScale;
    half m = 1.0h;
    if (mat < 0.5h)
    {
        half3 t = LP_Tri(p, n, 1.2 * k);
        m = 0.80h + 0.40h * (t.r * 0.6h + t.g * 0.4h);
    }
    else if (mat < 1.5h)
    {
        half3 t = LP_Tri(p, n, 0.9 * k);
        m = 0.75h + 0.5h * t.g;
    }
    else if (mat < 2.5h)
    {
        half3 t = LP_Tri(p, n, 0.22 * k);
        half strata = sin(p.y * 2.4 + t.g * 5.0) * 0.5h + 0.5h;
        half crack = smoothstep(0.62h, 0.72h, t.b);
        m = (0.78h + 0.32h * strata) * (1.0h - 0.35h * crack) * (0.9h + 0.2h * t.r);
    }
    else if (mat < 3.5h)
    {
        half3 t = LP_Tri(p, n, 0.7 * k);
        half ripple = sin((p.x * 0.9 + p.z * 0.6) * 2.0 + t.g * 4.0) * 0.5h + 0.5h;
        m = 0.94h + 0.10h * ripple + 0.08h * (t.r - 0.5h);
    }
    else if (mat < 4.5h)
    {
        half3 t = LP_Tri(p, n, 1.0 * k);
        m = 0.96h + 0.08h * t.r;
    }
    else if (mat < 5.5h)
    {
        half3 t = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, float2((p.x + p.z) * 2.2 * k, p.y * 0.35 * k)).rgb;
        m = 0.55h + 0.7h * t.r;
    }
    else if (mat < 6.5h)
    {
        half3 t = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, float2((p.x + p.z) * 1.6 * k, p.y * 1.3 * k)).rgb;
        half patch = smoothstep(0.60h, 0.68h, t.g);
        m = 1.0h - 0.78h * patch + 0.10h * (t.r - 0.5h);
    }
    else if (mat < 7.5h)
    {
        half3 t = LP_Tri(p, n, 2.3 * k);
        m = 0.70h + 0.6h * t.r;
    }
    else if (mat < 8.5h)
    {
        half3 t = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, float2((p.x + p.z) * 2.0 * k, p.y * 2.6 * k)).rgb;
        m = 0.75h + 0.5h * t.g;
    }
    else
    {
        // руды 9–12: зернистый металл по камню
        half3 t = LP_Tri(p, n, 0.9 * k);
        half crack = smoothstep(0.62h, 0.72h, t.b);
        m = (0.72h + 0.7h * t.r) * (1.0h - 0.25h * crack);
    }
    return m;
}

#endif
