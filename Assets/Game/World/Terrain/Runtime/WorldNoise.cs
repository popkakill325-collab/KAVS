using System;
using Unity.Mathematics;
using UnityEngine;

namespace KAVS.World
{
    /// <summary>
    /// Настройки процедурного рельефа: материки, равнины, холмы, горы и детали поверхности.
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

        [Header("Террасы (0 = выкл)")]
        public float terraceStep = 0f;
        [Range(0f, 1f)] public float terraceStrength = 0.5f;

        static float FiniteOr(float value, float fallback)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) ? value : fallback;
        }

        public NoiseParams ToParams(int seed)
        {
            uint seedBits = unchecked((uint)seed);
            uint randomSeed = unchecked((seedBits * 2u + 1u) * 2654435761u) | 1u;
            var rng = new Unity.Mathematics.Random(randomSeed);
            return new NoiseParams
            {
                offset = rng.NextFloat2(new float2(-5000f), new float2(5000f)),
                continentSize = Mathf.Max(200f, FiniteOr(continentSize, 4500f)),
                landAmount = Mathf.Clamp(FiniteOr(landAmount, 0.05f), -0.5f, 0.5f),
                oceanDepth = Mathf.Max(10f, FiniteOr(oceanDepth, 34f)),
                plainsHeight = FiniteOr(plainsHeight, 7f),
                plainsRoll = FiniteOr(plainsRoll, 2.5f),
                erosionSize = Mathf.Max(200f, FiniteOr(erosionSize, 2300f)),
                mountainAmount = Mathf.Clamp(FiniteOr(mountainAmount, 0.15f), -0.6f, 0.6f),
                hillHeight = FiniteOr(hillHeight, 20f),
                mountainHeight = FiniteOr(mountainHeight, 120f),
                terrainScale = Mathf.Max(20f, FiniteOr(terrainScale, 160f)),
                octaves = Mathf.Clamp(octaves, 1, 6),
                lacunarity = Mathf.Clamp(FiniteOr(lacunarity, 2f), 1.5f, 3f),
                gain = Mathf.Clamp(FiniteOr(gain, 0.5f), 0.2f, 0.8f),
                warp = Mathf.Clamp(FiniteOr(warp, 0.35f), 0f, 1.5f),
                bumpHeight = Mathf.Clamp(FiniteOr(bumpHeight, 0.35f), 0f, 1.5f),
                bumpSize = Mathf.Max(2f, FiniteOr(bumpSize, 7f)),
                terraceStep = Mathf.Max(0f, FiniteOr(terraceStep, 0f)),
                terraceStrength = Mathf.Clamp(FiniteOr(terraceStrength, 0.5f), 0f, 1f)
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
        public float terraceStep, terraceStrength;
    }

    public static class WorldNoise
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

        public static float Moisture(float x, float z, float height, in NoiseParams n, in PaletteParams pal)
        {
            // Keep the existing broad climate noise, but bias moisture toward actual low terrain.
            // Height is sampled from the same Terrain heightmap already used by the alphamap job.
            float2 p = new float2(x, z) / 520f + n.offset + 200f;
            float regional = math.saturate((math.clamp(Fbm(p, 2, 2f, 0.5f) * 2.2f, -1f, 1f) + 1f) * 0.5f);
            float lowland = 1f - math.smoothstep(
                pal.waterLevel + pal.sandWidth * 1.25f,
                pal.forestTo + pal.sandWidth,
                height);
            float wetness = math.saturate(regional * 0.4f + lowland * 0.6f);
            return wetness * 2f - 1f;
        }

        /// <summary>
        /// Возвращает число ячеек сетки растительности на чанк. Формула должна совпадать
        /// с BuildPropsJob, иначе теневые пятна разойдутся с детерминированными точками спавна.
        /// </summary>
        public static int PropCellsPerChunk(float chunkSize, float treeSpacing)
        {
            const int MaxPropMeshVertices = 65000;
            float safeTreeSpacing = Mathf.Clamp(treeSpacing, 3f, 14f);
            int requestedCells = Mathf.Max(1, Mathf.RoundToInt(chunkSize / safeTreeSpacing));
            int maxCellsPerSide = Mathf.Max(1,
                Mathf.FloorToInt(Mathf.Sqrt(MaxPropMeshVertices / (float)BuildPropsJob.MaxPerCell)));
            return Mathf.Min(requestedCells, maxCellsPerSide);
        }

        /// <summary>
        /// Низкочастотное поле нарушения границ материалов в мировых координатах.
        /// Одинаково вычисляется на соседних Terrain-чанках.
        /// </summary>
        public static float SurfaceBlendNoise(float x, float z, in NoiseParams n)
        {
            float2 p = new float2(x, z);
            float2 warp = new float2(
                noise.snoise(p / 210f + n.offset + 113.7f),
                noise.snoise(p / 210f + n.offset - 271.3f)) * 8f;
            p += warp;

            float broad = noise.snoise(p / 112f + n.offset + 613.7f);
            float detail = noise.snoise(p / 48f + n.offset - 421.9f);
            return math.clamp(broad * 0.86f + detail * 0.14f, -1f, 1f);
        }

        /// <summary>Базовая высота процедурного рельефа.</summary>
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

        /// <summary>Высота рельефа (превью в редакторе и быстрые оценки).</summary>
        public static float Height(float x, float z, in NoiseParams n)
        {
            return NaturalHeight(x, z, n);
        }
    }
}
