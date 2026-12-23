using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace KAVS.World
{
    /// <summary>Один кустик травы или цветок. Раскладка совпадает со struct GrassInstance в KAVSGrass.shader.</summary>
    struct GrassInstance
    {
        public float3 position;
        public float yaw;
        public float2 normalXZ;
        public float height;
        public float width;
        public float rank;     // 0..1, порядок прореживания с расстоянием
        public float dark;     // доля тёмной травы под кустиком
        public float cutTime;  // Time.timeSinceLevelLoad в момент покоса
        public float kind;      // 0 = трава, 1..4 = цвет цветка
        public float sunPatch;  // Static sun tint mask, precomputed once per clump.
        public const int Stride = 13 * sizeof(float);
    }

    /// <summary>Скошенный круг: хранится, чтобы перестроенный тайл не вырос заново раньше времени.</summary>
    struct GrassCut
    {
        public float2 center;
        public float radiusSq;
        public float time;
    }

    /// <summary>
    /// Расставляет траву на тайле. Покрытие считается теми же функциями, что и alphamap Terrain,
    /// поэтому трава растёт ровно там, где земля зелёная.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    struct BuildGrassTileJob : IJob
    {
        [ReadOnly, DeallocateOnJobCompletion] public NativeArray<float> heights; // (samples * samples), 0..1
        [ReadOnly, DeallocateOnJobCompletion] public NativeArray<GrassCut> cuts;
        public int samples;
        public float sampleStep;
        public float2 tileOrigin;      // в локальных координатах InfiniteTerrain (для шумов)
        public float tileSize;
        public float3 worldOrigin;     // угол тайла там, где его рисует Terrain; y = мир минус локальная высота
        public float minHeight, heightRange;
        public NoiseParams noiseP;
        public PaletteParams pal;
        public float treeDensity;
        public bool makeTrees;
        public int bladeCandidates, flowerCandidates;
        public uint seed;

        public NativeList<GrassInstance> blades;
        public NativeList<GrassInstance> flowers;

        public void Execute()
        {
            var random = new Random(seed == 0u ? 1u : seed);

            // R2-последовательность: любой префикс списка покрывает тайл равномерно,
            // поэтому вдали достаточно рисовать только начало буфера.
            float2 start = random.NextFloat2();
            for (int i = 0; i < bladeCandidates; i++)
            {
                float2 uv = math.frac(start + (i + 1) * new float2(0.7548776662f, 0.5698402910f));
                uv = math.saturate(uv + (random.NextFloat2() - 0.5f) * 0.012f);
                if (!TrySample(uv, out float3 pos, out float2 nxz, out float cover, out float dark))
                    continue;
                if (random.NextFloat() > math.smoothstep(0.25f, 0.8f, cover))
                    continue;

                float2 p = tileOrigin + uv * tileSize;
                // Крупные волны высоты: луг читается пятнами, а не ровным ковром.
                float tall = noise.snoise(p / 11f + noiseP.offset) * 0.5f + 0.5f;
                float height = math.lerp(0.55f, 1.35f, tall) * random.NextFloat(0.8f, 1.2f)
                             * math.lerp(0.45f, 1f, math.smoothstep(0.35f, 0.95f, cover));

                var inst = new GrassInstance
                {
                    position = pos,
                    yaw = random.NextFloat(0f, 2f * math.PI),
                    normalXZ = nxz,
                    height = height,
                    width = random.NextFloat(0.85f, 1.2f),
                    rank = (i + 0.5f) / bladeCandidates,
                    dark = dark,
                    kind = 0f,
                    sunPatch = SunPatch(pos.xz)
                };
                inst.cutTime = CutTimeAt(pos.xz);
                blades.Add(inst);
            }

            for (int i = 0; i < flowerCandidates; i++)
            {
                float2 uv = random.NextFloat2();
                float2 p = tileOrigin + uv * tileSize;
                float patch = noise.snoise(p / 9f + noiseP.offset + 41.3f);
                float chance = patch > 0.45f ? 0.55f : 0.015f;
                if (random.NextFloat() > chance)
                    continue;
                if (!TrySample(uv, out float3 pos, out float2 nxz, out float cover, out float dark) || cover < 0.75f)
                    continue;

                // Один цвет на полянку, изредка одиночки другого цвета.
                float colorField = noise.snoise(p / 37f + noiseP.offset - 17.9f) * 0.5f + 0.5f;
                int kind = 1 + (int)math.min(3f, math.floor(math.saturate(colorField) * 4f));

                var inst = new GrassInstance
                {
                    position = pos,
                    yaw = random.NextFloat(0f, 2f * math.PI),
                    normalXZ = nxz,
                    height = random.NextFloat(0.85f, 1.25f),
                    width = random.NextFloat(0.8f, 1.2f),
                    rank = random.NextFloat(),
                    dark = dark,
                    kind = kind,
                    sunPatch = 0f // Flowers use their own palette.
                };
                inst.cutTime = CutTimeAt(pos.xz);
                flowers.Add(inst);
            }
        }

        float CutTimeAt(float2 worldXZ)
        {
            float time = -100000f;
            for (int i = 0; i < cuts.Length; i++)
                if (math.distancesq(worldXZ, cuts[i].center) <= cuts[i].radiusSq)
                    time = math.max(time, cuts[i].time);
            return time;
        }

        // Matches Hash21/ValueNoise in KAVSGrass.shader so the baked mask retains the same pattern.
        static float Hash21(float2 p)
        {
            p = math.frac(p * new float2(123.34f, 456.21f));
            p += math.dot(p, p + 45.32f);
            return math.frac(p.x * p.y);
        }

        static float ValueNoise(float2 p)
        {
            float2 cell = math.floor(p);
            float2 f = math.frac(p);
            f = f * f * (3f - 2f * f);

            float a = Hash21(cell);
            float b = Hash21(cell + new float2(1f, 0f));
            float c = Hash21(cell + new float2(0f, 1f));
            float d = Hash21(cell + new float2(1f, 1f));
            return math.lerp(math.lerp(a, b, f.x), math.lerp(c, d, f.x), f.y);
        }

        static float SunPatch(float2 worldXZ)
        {
            return math.smoothstep(0.55f, 0.85f, ValueNoise(worldXZ / 13f));
        }

        bool TrySample(float2 uv, out float3 worldPos, out float2 normalXZ, out float cover, out float dark)
        {
            float gxs = uv.x * (samples - 1), gzs = uv.y * (samples - 1);
            int x0 = math.min((int)gxs, samples - 2);
            int z0 = math.min((int)gzs, samples - 2);
            float fx = gxs - x0, fz = gzs - z0;
            float h00 = minHeight + heights[z0 * samples + x0] * heightRange;
            float h10 = minHeight + heights[z0 * samples + x0 + 1] * heightRange;
            float h01 = minHeight + heights[(z0 + 1) * samples + x0] * heightRange;
            float h11 = minHeight + heights[(z0 + 1) * samples + x0 + 1] * heightRange;
            float h = math.lerp(math.lerp(h00, h10, fx), math.lerp(h01, h11, fx), fz);
            float dx = math.lerp(h10 - h00, h11 - h01, fz) / sampleStep;
            float dz = math.lerp(h01 - h00, h11 - h10, fx) / sampleStep;
            float3 normal = math.normalize(new float3(-dx, 1f, -dz));

            float2 p = tileOrigin + uv * tileSize;
            worldPos = worldOrigin + new float3(uv.x * tileSize, h, uv.y * tileSize);
            normalXZ = normal.xz;
            cover = 0f;
            dark = 0f;

            // Дешёвые отсечения до тяжёлых шумов.
            if (h < pal.waterLevel + pal.sandWidth * 0.5f || normal.y < 0.7f)
                return false;

            float moisture = WorldNoise.Moisture(p.x, p.y, h, noiseP, pal);
            float surfaceNoise = WorldNoise.SurfaceBlendNoise(p.x, p.y, noiseP);
            float darkMask = WorldNoise.GrassShadeMask(
                h, normal.y, moisture, surfaceNoise, pal, treeDensity, makeTrees);
            PaletteBlend blend = TerrainColor.Blend(h, normal.y, moisture, darkMask, surfaceNoise, pal);
            TerrainColor.Weights(blend, out float4 w0, out _);
            cover = w0.x + w0.y;
            dark = cover > 1e-4f ? w0.y / cover : 0f;
            return cover > 0.25f;
        }
    }
}
