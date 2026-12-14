using System;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>
    /// Настройки рельефа в стиле Minecraft 1.18: материки, «эрозия» (равнины ↔ горы), пики, холмы,
    /// а также настоящие реки: русло, берега и собственный уровень воды, который растёт вглубь суши.
    /// Уровень моря = 0 м (палитра: Water Level оставь 0).
    /// </summary>
    [Serializable]
    public class TerrainNoise
    {
        [Header("Материки")]
        [Tooltip("Размер материков и морей, метры")]
        [Min(200f)] public float continentSize = 4500f;
        [Tooltip("Больше = больше суши, меньше = больше моря")]
        [Range(-0.5f, 0.5f)] public float landAmount = 0.05f;
        [Min(10f)] public float oceanDepth = 34f;

        [Header("Равнины")]
        public float plainsHeight = 7f;
        [Tooltip("Насколько равнины волнистые, метры")]
        public float plainsRoll = 2.5f;

        [Header("Холмы и горы")]
        [Min(200f)] public float erosionSize = 2300f;
        [Tooltip("Больше = больше гор")]
        [Range(-0.6f, 0.6f)] public float mountainAmount = 0.15f;
        public float hillHeight = 20f;
        public float mountainHeight = 120f;

        [Header("Детали")]
        [Min(20f)] public float terrainScale = 160f;
        [Range(1, 6)] public int octaves = 4;
        [Range(1.5f, 3f)] public float lacunarity = 2f;
        [Range(0.2f, 0.8f)] public float gain = 0.5f;
        [Range(0f, 1.5f)] public float warp = 0.35f;
        [Tooltip("Мелкие бугры земли (хорошо видны на квадах 1×1 м), метры")]
        [Range(0f, 1.5f)] public float bumpHeight = 0.35f;
        [Min(2f)] public float bumpSize = 7f;

        [Header("Реки (ширина 0 = нет рек)")]
        [Range(0f, 0.12f)] public float riverWidth = 0.04f;
        [Min(300f)] public float riverSize = 2200f;
        [Tooltip("Глубина русла под водой, метры")]
        [Range(0.5f, 6f)] public float riverDepth = 1.8f;

        [Header("Террасы (0 = выкл)")]
        public float terraceStep = 0f;
        [Range(0f, 1f)] public float terraceStrength = 0.5f;

        public NoiseParams ToParams(int seed)
        {
            var rng = new Unity.Mathematics.Random(((uint)(seed * 2 + 1) * 2654435761u) | 1u);
            return new NoiseParams
            {
                offset = rng.NextFloat2(new float2(-5000f), new float2(5000f)),
                continentSize = Mathf.Max(100f, continentSize),
                landAmount = landAmount,
                oceanDepth = Mathf.Max(2f, oceanDepth),
                plainsHeight = plainsHeight,
                plainsRoll = plainsRoll,
                erosionSize = Mathf.Max(100f, erosionSize),
                mountainAmount = mountainAmount,
                hillHeight = hillHeight,
                mountainHeight = mountainHeight,
                terrainScale = Mathf.Max(10f, terrainScale),
                octaves = octaves,
                lacunarity = lacunarity,
                gain = gain,
                warp = warp,
                bumpHeight = bumpHeight,
                bumpSize = Mathf.Max(1f, bumpSize),
                riverWidth = riverWidth,
                riverSize = Mathf.Max(100f, riverSize),
                riverDepth = riverDepth,
                terraceStep = terraceStep,
                terraceStrength = terraceStrength
            };
        }
    }

    /// <summary>Blittable copy of the settings for Burst jobs.</summary>
    public struct NoiseParams
    {
        public float2 offset;
        public float continentSize, landAmount, oceanDepth;
        public float plainsHeight, plainsRoll;
        public float erosionSize, mountainAmount, hillHeight, mountainHeight;
        public float terrainScale, lacunarity, gain, warp, bumpHeight, bumpSize;
        public int octaves;
        public float riverWidth, riverSize, riverDepth;
        public float terraceStep, terraceStrength;
    }

    public static class LowPolyNoise
    {
        const float Spread = 2.4f;

        public static float Fbm(float2 p, int oct, float lac, float gain)
        {
            float amp = 1f, freq = 1f, sum = 0f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                sum += noise.snoise(p * freq) * amp;
                norm += amp;
                amp *= gain;
                freq *= lac;
            }
            return sum / norm;
        }

        static float Ridged(float2 p)
        {
            float ridge = 0f, amp = 0.5f, freq = 1f, weight = 1f, norm = 0f;
            for (int i = 0; i < 4; i++)
            {
                float r = 1f - math.abs(noise.snoise(p * 0.6f * freq + 53.7f));
                r *= r;
                r *= weight;
                weight = math.saturate(r * 2f);
                ridge += r * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.1f;
            }
            return ridge / norm;
        }

        /// <summary>Влажность −1…1: цвет травы, густота леса, виды деревьев.</summary>
        public static float Moisture(float x, float z, in NoiseParams n)
        {
            float2 p = new float2(x, z) / 520f + n.offset + 200f;
            return math.clamp(Fbm(p, 2, 2f, 0.5f) * 2.2f, -1f, 1f);
        }

        static float2 WarpQ(float x, float z, in NoiseParams n)
        {
            float2 q = new float2(x, z);
            if (n.warp > 0f)
            {
                float2 wp = q / 260f + n.offset;
                q += new float2(noise.snoise(wp + 17.3f), noise.snoise(wp - 41.7f)) * (n.warp * 90f);
            }
            return q;
        }

        /// <summary>Материк (c), «рельефность» (0 равнина … 1 горы), маска суши и базовая высота без деталей.</summary>
        static void Continental(float2 q, in NoiseParams n, out float c, out float relief, out float landMask, out float baseH)
        {
            float2 o = n.offset;
            c = math.clamp(Fbm(q / n.continentSize + o, 3, 2f, 0.5f) * Spread + n.landAmount, -1f, 1f);
            float e = math.clamp(Fbm(q / n.erosionSize + o + 71.3f, 3, 2f, 0.5f) * Spread - n.mountainAmount, -1f, 1f);

            float oceanT = math.smoothstep(-0.04f, -0.75f, c);
            float oceanH = -(1.2f + (n.oceanDepth - 1.2f) * oceanT * (0.6f + 0.4f * oceanT));
            float inland = math.smoothstep(0f, 0.85f, c);
            float landH = n.plainsHeight * (0.3f + 0.85f * inland);
            float coast = math.smoothstep(-0.14f, 0.09f, c);
            baseH = math.lerp(oceanH, landH, coast);

            landMask = math.smoothstep(-0.02f, 0.3f, c);
            relief = 1f - math.smoothstep(-0.15f, 0.45f, e);
        }

        static float RiverFieldQ(float2 q, in NoiseParams n)
        {
            float2 p = q / n.riverSize + n.offset + 123.4f;
            return noise.snoise(p) + 0.22f * noise.snoise(p * 3.3f + 5.1f);
        }

        /// <summary>Уровень воды реки без обрезки по морю (нужен для направления течения).</summary>
        static float SurfaceRaw(float x, float z, in NoiseParams n)
        {
            float2 q = WarpQ(x, z, n);
            Continental(q, n, out _, out _, out float lm, out float bh);
            return bh - n.plainsRoll * lm - 0.6f;
        }

        /// <summary>
        /// Высота рельефа с вырезанным руслом. riverSurface — уровень воды реки в этой точке
        /// (плавно растёт от моря вглубь суши), riverMask — 0…1, где 1 = середина русла.
        /// Воду рисуют там, где riverMask &gt; 0.35 и земля ниже riverSurface.
        /// </summary>
        public static float HeightAndRiver(float x, float z, in NoiseParams n, out float riverSurface, out float riverMask)
        {
            float2 o = n.offset;
            float2 q = WarpQ(x, z, n);
            Continental(q, n, out float c, out float relief, out float landMask, out float baseH);

            float d = math.clamp(Fbm(q / n.terrainScale + o + 9.1f, n.octaves, n.lacunarity, n.gain) * 2.2f, -1f, 1f);
            float rollAmp = math.lerp(n.plainsRoll, n.hillHeight, math.smoothstep(0.1f, 0.6f, relief));
            float h = baseH + d * rollAmp * landMask;

            float rg = Ridged(q / (n.terrainScale * 4f) + o + 33.3f);
            float mtMask = math.pow(math.smoothstep(0.2f, 1f, relief), 1.6f) * math.smoothstep(0.05f, 0.5f, c);
            h += (0.12f + 0.88f * math.saturate(rg * 0.9f)) * n.mountainHeight * mtMask;

            if (n.bumpHeight > 0f)
                h += noise.snoise(new float2(x, z) / n.bumpSize + o + 5.5f) * n.bumpHeight * landMask;

            if (n.terraceStep > 0f)
            {
                float t = math.floor(h / n.terraceStep) * n.terraceStep;
                h = math.lerp(h, t, n.terraceStrength);
            }

            riverSurface = math.max(0f, baseH - n.plainsRoll * landMask - 0.6f);
            riverMask = 0f;
            if (n.riverWidth > 0f)
            {
                float rn = math.abs(RiverFieldQ(q, n));
                float rm = 1f - math.smoothstep(0f, n.riverWidth, rn);
                rm *= math.smoothstep(-0.12f, 0.04f, c) * (1f - math.smoothstep(0.3f, 0.65f, relief));
                riverMask = rm;
                if (rm > 0f)
                {
                    float bank = riverSurface + 0.5f;
                    float bed = riverSurface - n.riverDepth;
                    float target = math.lerp(bank, bed, math.smoothstep(0.4f, 0.9f, rm));
                    float lowered = math.min(h, target);
                    float tgt = math.lerp(lowered, target, math.smoothstep(0.35f, 0.7f, landMask));
                    h = math.lerp(h, tgt, math.smoothstep(0f, 0.35f, rm));
                }
            }
            return h;
        }

        public static float Height(float x, float z, in NoiseParams n)
        {
            return HeightAndRiver(x, z, n, out _, out _);
        }

        /// <summary>
        /// Направление течения в точке реки (|вектор| 0…1). Вдоль русла и вниз по склону;
        /// там, где русло поворачивает против уклона, течение плавно затихает (заводь).
        /// </summary>
        public static float2 RiverFlow(float x, float z, in NoiseParams n)
        {
            const float e = 3f;
            float f1 = RiverFieldQ(WarpQ(x + e, z, n), n), f2 = RiverFieldQ(WarpQ(x - e, z, n), n);
            float f3 = RiverFieldQ(WarpQ(x, z + e, n), n), f4 = RiverFieldQ(WarpQ(x, z - e, n), n);
            float2 g = new float2(f1 - f2, f3 - f4);
            float2 t = math.normalizesafe(new float2(-g.y, g.x));

            const float k = 60f;
            float2 down = -new float2(SurfaceRaw(x + k, z, n) - SurfaceRaw(x - k, z, n),
                                      SurfaceRaw(x, z + k, n) - SurfaceRaw(x, z - k, n));
            float dir = math.dot(t, math.normalizesafe(down));
            return t * math.tanh(dir * 6f);
        }
    }
}
