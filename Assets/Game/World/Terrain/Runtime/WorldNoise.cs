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
        /// Детерминированная маска затенённой травы. Использует тот же хеш ячеек и те же
        /// случайные смещения, что BuildPropsJob, чтобы пятна были согласованы с сеткой спавна.
        /// Оценка пригодности берётся из текущего texel, без повторного сэмплирования высот для каждой ячейки.
        /// Редкие дополнительные пятна ограничены пологими лугами и зонами вероятного спавна камней.
        /// </summary>
        public static float GrassShadeMask(
            float x, float z, float height, float normalY, float moisture,
            in NoiseParams n, in PaletteParams pal, float treeCellSize,
            float treeDensity, bool treesEnabled, float rockDensity, bool rocksEnabled)
        {
            float slope = math.sqrt(math.max(0f, 1f / math.max(1e-4f, normalY * normalY) - 1f));
            float minTreeHeight = pal.waterLevel + pal.sandWidth * 1.6f;
            float treeLine = pal.rockFrom * 0.9f;

            float treeSuitability = math.saturate(
                math.smoothstep(minTreeHeight - 2f, minTreeHeight + 1.25f, height)
                * (1f - math.smoothstep(treeLine - 2.5f, treeLine + 2f, height))
                * (1f - math.smoothstep(0.42f, 0.68f, slope)));

            float canopyShade = 0f;
            if (treesEnabled && treeDensity > 0f && treeCellSize > 0f && treeSuitability > 0.001f)
            {
                float treeProbability = treeDensity * (
                    math.smoothstep(-0.15f, 0.45f, moisture) * 0.92f
                    + 0.08f * math.smoothstep(-0.75f, -0.05f, moisture));
                float bushProbability = treeDensity * 0.22f * math.smoothstep(-0.5f, 0.2f, moisture);
                int cellX = (int)math.floor(x / treeCellSize);
                int cellZ = (int)math.floor(z / treeCellSize);
                int searchCells = math.min(3, (int)math.ceil(5.35f / treeCellSize) + 1);

                for (int dz = -searchCells; dz <= searchCells; dz++)
                    for (int dx = -searchCells; dx <= searchCells; dx++)
                    {
                        int gx = cellX + dx;
                        int gz = cellZ + dz;
                        uint state = math.hash(new int3(gx, gz, 7919)) | 1u;
                        LPRand.Next(ref state);
                        float r0 = LPRand.Next(ref state);
                        float r1 = LPRand.Next(ref state);
                        float r2 = LPRand.Next(ref state);
                        float r3 = LPRand.Next(ref state);
                        LPRand.Next(ref state);
                        LPRand.Next(ref state);
                        float r6 = LPRand.Next(ref state);
                        float r7 = LPRand.Next(ref state);

                        bool hasTree = r2 < treeProbability;
                        bool hasBush = !hasTree && r6 < bushProbability;
                        if (!hasTree && !hasBush) continue;

                        float candidateX = (gx + 0.15f + 0.7f * r0) * treeCellSize;
                        float candidateZ = (gz + 0.15f + 0.7f * r1) * treeCellSize;
                        float distance = math.distance(new float2(x, z), new float2(candidateX, candidateZ));
                        float size = hasTree ? 0.8f + 0.7f * r3 : 0.6f + 0.5f * r7;
                        float radius = hasTree ? 2.6f + 1.55f * size : 1.7f + 0.75f * size;
                        float fade = 1f - math.smoothstep(radius * 0.35f, radius, distance);
                        float strength = hasTree ? 0.88f : 0.66f;
                        canopyShade = math.max(canopyShade, fade * treeSuitability * strength);
                    }
            }

            // Sparse meadow accents: prefer moist, low-slope ground and the same broad rock field
            // that BuildPropsJob uses for stones. This remains subtle and is excluded from high slopes.
            float meadowSuitability = math.saturate(
                math.smoothstep(minTreeHeight - 0.5f, minTreeHeight + 3f, height)
                * (1f - math.smoothstep(treeLine * 0.70f, treeLine * 0.88f, height))
                * (1f - math.smoothstep(0.16f, 0.36f, slope)));
            float moistureBias = math.lerp(0.72f, 1f, math.smoothstep(-0.45f, 0.35f, moisture));
            float meadowNoise = noise.snoise(new float2(x, z) / 23f + n.offset + 613.7f);
            float rareMeadowPatch = math.smoothstep(0.54f, 0.82f, meadowNoise) * 0.075f;
            float rockPatch = 0f;
            if (rocksEnabled && rockDensity > 0f)
            {
                float rockField = noise.snoise(new float2(x, z) / 70f + n.offset + 300f);
                rockPatch = math.smoothstep(0.35f, 0.7f, rockField) * math.saturate(rockDensity) * 0.12f;
            }

            float meadowAccent = meadowSuitability * moistureBias * math.max(rareMeadowPatch, rockPatch);
            return math.saturate(math.max(canopyShade, meadowAccent));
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
