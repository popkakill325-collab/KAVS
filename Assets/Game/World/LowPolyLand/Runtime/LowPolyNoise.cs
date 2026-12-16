using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>
    /// Настройки рельефа в стиле Minecraft 1.18: материки, «эрозия» (равнины ↔ горы), пики, холмы
    /// и настоящие реки: родник в горах → вниз по склону → море (устье) или озеро.
    /// Уровень моря = 0 м (палитра: Water Level оставь 0).
    /// </summary>
    [Serializable]
    public class TerrainNoise
    {
        [Header("Материки")]
        [Min(200f)] public float continentSize = 4500f;
        [Range(-0.5f, 0.5f)] public float landAmount = 0.05f;
        [Min(10f)] public float oceanDepth = 34f;

        [Header("Равнины")]
        public float plainsHeight = 7f;
        public float plainsRoll = 2.5f;

        [Header("Холмы и горы")]
        [Min(200f)] public float erosionSize = 2300f;
        [Range(-0.6f, 0.6f)] public float mountainAmount = 0.15f;
        public float hillHeight = 20f;
        public float mountainHeight = 120f;

        [Header("Детали")]
        [Min(20f)] public float terrainScale = 160f;
        [Range(1, 6)] public int octaves = 4;
        [Range(1.5f, 3f)] public float lacunarity = 2f;
        [Range(0.2f, 0.8f)] public float gain = 0.5f;
        [Range(0f, 1.5f)] public float warp = 0.35f;
        [Tooltip("Мелкие бугры земли (видны на квадах 1×1 м), метры")]
        [Range(0f, 1.5f)] public float bumpHeight = 0.35f;
        [Min(2f)] public float bumpSize = 7f;

        [Header("Реки: от родников в горах до моря")]
        public bool rivers = true;
        [Tooltip("Сколько родников: шанс родника на клетку 700 м в горах и холмах")]
        [Range(0f, 1f)] public float riverDensity = 0.55f;
        [Range(0.5f, 3f)] public float riverWidthScale = 1f;
        [Tooltip("Глубина русла, метры")]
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
                riverOn = rivers && riverDensity > 0.001f ? 1 : 0,
                riverDensity = riverDensity,
                riverWidthScale = riverWidthScale,
                riverDepth = riverDepth,
                terraceStep = terraceStep,
                terraceStrength = terraceStrength
            };
        }
    }

    public struct NoiseParams
    {
        public float2 offset;
        public float continentSize, landAmount, oceanDepth;
        public float plainsHeight, plainsRoll;
        public float erosionSize, mountainAmount, hillHeight, mountainHeight;
        public float terrainScale, lacunarity, gain, warp, bumpHeight, bumpSize;
        public int octaves;
        public int riverOn;
        public float riverDensity, riverWidthScale, riverDepth;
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

        public static float Moisture(float x, float z, in NoiseParams n)
        {
            float2 p = new float2(x, z) / 520f + n.offset + 200f;
            return math.clamp(Fbm(p, 2, 2f, 0.5f) * 2.2f, -1f, 1f);
        }

        /// <summary>Рельеф без рек (по нему прокладываются русла).</summary>
        public static float NaturalHeight(float x, float z, in NoiseParams n)
        {
            float2 o = n.offset;
            float2 q = new float2(x, z);
            if (n.warp > 0f)
            {
                float2 wp = q / 260f + o;
                q += new float2(noise.snoise(wp + 17.3f), noise.snoise(wp - 41.7f)) * (n.warp * 90f);
            }

            float c = math.clamp(Fbm(q / n.continentSize + o, 3, 2f, 0.5f) * Spread + n.landAmount, -1f, 1f);
            float e = math.clamp(Fbm(q / n.erosionSize + o + 71.3f, 3, 2f, 0.5f) * Spread - n.mountainAmount, -1f, 1f);

            float oceanT = math.smoothstep(-0.04f, -0.75f, c);
            float oceanH = -(1.2f + (n.oceanDepth - 1.2f) * oceanT * (0.6f + 0.4f * oceanT));
            float inland = math.smoothstep(0f, 0.85f, c);
            float landH = n.plainsHeight * (0.3f + 0.85f * inland);
            float coast = math.smoothstep(-0.14f, 0.09f, c);
            float baseH = math.lerp(oceanH, landH, coast);

            float landMask = math.smoothstep(-0.02f, 0.3f, c);
            float relief = 1f - math.smoothstep(-0.15f, 0.45f, e);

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
            return h;
        }

        /// <summary>Высота с руслами (обёртка над WorldField.Sample). segs/segCount — отрезки рек рядом с точкой (RiverNetwork.Gather).</summary>
        public static float HeightAndRiver(float x, float z, in NoiseParams n, NativeArray<RiverSeg> segs, int segCount, out RiverSample rs)
        {
            Column c = WorldField.Sample(x, z, n, segs, segCount);
            rs = c.river;
            return c.height;
        }

        public static float HeightRivers(float x, float z, in NoiseParams n, NativeArray<RiverSeg> segs, int segCount)
        {
            return HeightAndRiver(x, z, n, segs, segCount, out _);
        }

        /// <summary>Рельеф без рек (превью в редакторе, быстрые оценки).</summary>
        public static float Height(float x, float z, in NoiseParams n)
        {
            return NaturalHeight(x, z, n);
        }

        public static float HeightAndRiver(float x, float z, in NoiseParams n, out float riverSurface, out float riverMask)
        {
            riverSurface = 0f; riverMask = 0f;
            return NaturalHeight(x, z, n);
        }
    }
}
