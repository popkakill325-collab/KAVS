using System;
using Unity.Collections;
using Unity.Mathematics;
using KAVS.World;

public static class Program
{
    static int fails;
    static void Check(string name, bool ok, string info)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  " + info);
        if (!ok) fails++;
    }

    public static void Main()
    {
        var noise = new TerrainNoise().ToParams(1337);
        GridBoundaryTest();
        TerrainHeightmapTest(noise);
        TerrainPaletteTest(noise);
        TerrainPresetTest();
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }

    static void GridBoundaryTest()
    {
        bool aligned = true;
        const int Resolution = 129;
        float gridStep = WorldGrid.DefaultChunkSize / (float)(Resolution - 1);
        for (int chunk = -8; chunk <= 8; chunk++)
        {
            float leftEdge = WorldGrid.SampleCoordinate(chunk, WorldGrid.DefaultChunkSize,
                Resolution - 1, gridStep);
            float rightEdge = WorldGrid.SampleCoordinate(chunk + 1, WorldGrid.DefaultChunkSize,
                0, gridStep);
            if (Math.Abs(leftEdge - rightEdge) > 1e-6f) aligned = false;
        }
        Check("adjacent half-metre Terrain tiles share exact world coordinates",
            aligned, "checked positive and negative chunk coordinates -8 through +8");
    }

    static void TerrainHeightmapTest(NoiseParams np)
    {
        const int ChunkSize = WorldGrid.DefaultChunkSize;
        const int Resolution = 129;
        const float MinHeight = -256f;
        const float HeightRange = 512f;
        var left = new NativeArray<float>(Resolution * Resolution, Allocator.Temp);
        var right = new NativeArray<float>(Resolution * Resolution, Allocator.Temp);

        float sampleStep = ChunkSize / (float)(Resolution - 1);
        var leftJob = new BuildTerrainHeightmapJob
        {
            coord = new int2(-1, 2), chunkSize = ChunkSize, sampleStep = sampleStep,
            resolution = Resolution, minHeight = MinHeight, heightRange = HeightRange,
            noiseP = np, heights = left
        };
        var rightJob = new BuildTerrainHeightmapJob
        {
            coord = new int2(0, 2), chunkSize = ChunkSize, sampleStep = sampleStep,
            resolution = Resolution, minHeight = MinHeight, heightRange = HeightRange,
            noiseP = np, heights = right
        };

        for (int i = 0; i < left.Length; i++)
        {
            leftJob.Execute(i);
            rightJob.Execute(i);
        }

        bool sharedEdge = true;
        for (int z = 0; z < Resolution; z++)
            if (Math.Abs(left[z * Resolution + Resolution - 1] - right[z * Resolution]) > 1e-7f)
                sharedEdge = false;

        bool decodedMatchesField = true;
        int[] sampleIndices = { 0, 1, 32, 64, 96, 128 };
        for (int i = 0; i < sampleIndices.Length; i++)
        {
            int x = sampleIndices[i];
            int z = sampleIndices[(i + 2) % sampleIndices.Length];
            float decoded = right[z * Resolution + x] * HeightRange + MinHeight;
            float expected = WorldField.Height(x * sampleStep, ChunkSize * 2f + z * sampleStep, np);
            if (Math.Abs(decoded - expected) > 1e-4f) decodedMatchesField = false;
        }

        Check("Terrain heightmaps share all 129 edge samples",
            sharedEdge, "adjacent tiles -1/0 have identical edge heights");
        Check("Terrain heightmap normalization preserves WorldField heights",
            decodedMatchesField, "decoded values match the canonical field");
        left.Dispose();
        right.Dispose();
    }

    static void TerrainPaletteTest(NoiseParams np)
    {
        var pal = new TerrainPalette().ToParams();

        // 1) Веса слоёв: неотрицательны, в сумме 1 и дают ровно тот цвет, что и Evaluate.
        int cases = 0;
        float worstSum = 0f, worstColor = 0f, worstNegative = 0f;
        for (float h = -40f; h <= 120f; h += 2.5f)
            for (float ny = 0.30f; ny <= 1.0001f; ny += 0.05f)
                for (float m = -1f; m <= 1.0001f; m += 0.2f)
                {
                    PaletteBlend blend = TerrainColor.Blend(h, ny, m, pal);
                    TerrainColor.Weights(blend, out float4 w0, out float4 w1);
                    float sum = w0.x + w0.y + w0.z + w0.w + w1.x + w1.y + w1.z + w1.w;
                    worstSum = math.max(worstSum, math.abs(sum - 1f));
                    worstNegative = math.max(worstNegative, -math.min(math.cmin(w0), math.cmin(w1)));

                    float3 rebuilt =
                        w0.x * TerrainColor.LayerColor(0, pal) + w0.y * TerrainColor.LayerColor(1, pal) +
                        w0.z * TerrainColor.LayerColor(2, pal) + w0.w * TerrainColor.LayerColor(3, pal) +
                        w1.x * TerrainColor.LayerColor(4, pal) + w1.y * TerrainColor.LayerColor(5, pal) +
                        w1.z * TerrainColor.LayerColor(6, pal) + w1.w * TerrainColor.LayerColor(7, pal);
                    float3 expected = TerrainColor.Evaluate(h, ny, m, pal);
                    worstColor = math.max(worstColor, math.cmax(math.abs(rebuilt - expected)));
                    cases++;
                }
        Check("Terrain layer weights are non-negative and sum to 1",
            worstSum < 1e-5f && worstNegative < 1e-6f, "cases=" + cases + " worst |sum-1|=" + worstSum);
        Check("Terrain layer weights reproduce the palette colour",
            worstColor < 1e-4f, "cases=" + cases + " worst channel error=" + worstColor);

        // 2) Задача alphamap: координаты текселей, нормировка и независимый пересчёт цвета.
        const int ChunkSize = WorldGrid.DefaultChunkSize;
        const int Res = 64;
        var coord = new int2(3, -2);
        var a0 = new NativeArray<float4>(Res * Res, Allocator.Temp);
        var a1 = new NativeArray<float4>(Res * Res, Allocator.Temp);
        var job = new BuildTerrainAlphamapJob
        {
            coord = coord, chunkSize = ChunkSize, resolution = Res, noiseP = np, pal = pal, alpha0 = a0, alpha1 = a1
        };
        float jobWorstSum = 0f, jobWorstColor = 0f;
        for (int i = 0; i < a0.Length; i++)
        {
            job.Execute(i);
            float4 w0 = a0[i], w1 = a1[i];
            jobWorstSum = math.max(jobWorstSum,
                math.abs(w0.x + w0.y + w0.z + w0.w + w1.x + w1.y + w1.z + w1.w - 1f));
        }
        int[] probes = { 0, 1, 31, 32, 62, 63 };
        for (int pi = 0; pi < probes.Length; pi++)
        {
            int tx = probes[pi], tz = probes[(pi + 3) % probes.Length];
            float wx = coord.x * ChunkSize + (tx + 0.5f);
            float wz = coord.y * ChunkSize + (tz + 0.5f);
            float h = WorldField.Height(wx, wz, np);
            float gx = (WorldField.Height(wx + 1f, wz, np) - WorldField.Height(wx - 1f, wz, np)) * 0.5f;
            float gz = (WorldField.Height(wx, wz + 1f, np) - WorldField.Height(wx, wz - 1f, np)) * 0.5f;
            float ny = 1f / math.sqrt(1f + gx * gx + gz * gz);
            float3 expected = TerrainColor.Evaluate(h, ny, WorldNoise.Moisture(wx, wz, np), pal);

            int k = tz * Res + tx;
            float4 w0 = a0[k], w1 = a1[k];
            float3 rebuilt =
                w0.x * TerrainColor.LayerColor(0, pal) + w0.y * TerrainColor.LayerColor(1, pal) +
                w0.z * TerrainColor.LayerColor(2, pal) + w0.w * TerrainColor.LayerColor(3, pal) +
                w1.x * TerrainColor.LayerColor(4, pal) + w1.y * TerrainColor.LayerColor(5, pal) +
                w1.z * TerrainColor.LayerColor(6, pal) + w1.w * TerrainColor.LayerColor(7, pal);
            jobWorstColor = math.max(jobWorstColor, math.cmax(math.abs(rebuilt - expected)));
        }
        Check("Terrain alphamap job weights are normalised for every texel",
            jobWorstSum < 1e-5f, Res * Res + " texels, worst |sum-1|=" + jobWorstSum);
        Check("Terrain alphamap texels map to the world field at texel centres",
            jobWorstColor < 2e-3f, "probed " + probes.Length + " texels, worst channel error=" + jobWorstColor);

        a0.Dispose();
        a1.Dispose();
    }



    static void TerrainPresetTest()
    {
        string[] expected = { "Майнкрафт", "Равнины", "Горы", "Острова", "Каньоны", "Пустыня" };
        bool namesMatch = TerrainPresets.Names.Length == expected.Length;
        for (int i = 0; namesMatch && i < expected.Length; i++)
            namesMatch &= TerrainPresets.Names[i] == expected[i];

        var world = new UnityEngine.GameObject("Preset test").AddComponent<InfiniteTerrain>();
        world.seed = 24680;
        bool applyKeepsSeed = true;
        for (int i = 0; i < expected.Length; i++)
        {
            TerrainPresets.Apply(world, i);
            if (world.seed != 24680) applyKeepsSeed = false;
        }
        Check("all six user terrain presets remain available", namesMatch, string.Join(", ", TerrainPresets.Names));
        Check("switching terrain presets preserves the selected world seed", applyKeepsSeed, "seed=24680");
    }
}
