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
        for (int chunk = -8; chunk <= 8; chunk++)
        {
            long leftEdge = WorldGrid.SampleCoordinate(chunk, WorldGrid.DefaultChunkSize,
                WorldGrid.DefaultChunkSize, 1);
            long rightEdge = WorldGrid.SampleCoordinate(chunk + 1, WorldGrid.DefaultChunkSize,
                0, 1);
            if (leftEdge != rightEdge) aligned = false;
        }
        Check("adjacent Terrain tiles share exact integer world coordinates",
            aligned, "checked positive and negative chunk coordinates -8 through +8");
    }

    static void TerrainHeightmapTest(NoiseParams np)
    {
        const int ChunkSize = WorldGrid.DefaultChunkSize;
        const int Resolution = 65;
        const float MinHeight = -256f;
        const float HeightRange = 512f;
        var left = new NativeArray<float>(Resolution * Resolution, Allocator.Temp);
        var right = new NativeArray<float>(Resolution * Resolution, Allocator.Temp);

        var leftJob = new BuildTerrainHeightmapJob
        {
            coord = new int2(-1, 2), chunkSize = ChunkSize, sampleStep = 1,
            resolution = Resolution, minHeight = MinHeight, heightRange = HeightRange,
            noiseP = np, heights = left
        };
        var rightJob = new BuildTerrainHeightmapJob
        {
            coord = new int2(0, 2), chunkSize = ChunkSize, sampleStep = 1,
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
        int[] sampleIndices = { 0, 1, 16, 32, 48, 64 };
        for (int i = 0; i < sampleIndices.Length; i++)
        {
            int x = sampleIndices[i];
            int z = sampleIndices[(i + 2) % sampleIndices.Length];
            float decoded = right[z * Resolution + x] * HeightRange + MinHeight;
            float expected = WorldField.Height(x, ChunkSize * 2 + z, np);
            if (Math.Abs(decoded - expected) > 1e-4f) decodedMatchesField = false;
        }

        Check("Terrain heightmaps share all 65 edge samples",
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
        float maxLimestoneWeight = 0f, maxGraniteWeight = 0f, maxLowlandSoilWeight = 0f;
        for (float h = -40f; h <= 120f; h += 2.5f)
            for (float ny = 0.30f; ny <= 1.0001f; ny += 0.05f)
                for (float m = -1f; m <= 1.0001f; m += 0.2f)
                {
                    PaletteBlend blend = TerrainColor.Blend(h, ny, m, pal);
                    TerrainColor.Weights(blend, out float4 w0, out float4 w1, out float4 w2);
                    float sum = w0.x + w0.y + w0.z + w0.w + w1.x + w1.y + w1.z + w1.w + w2.x;
                    worstSum = math.max(worstSum, math.abs(sum - 1f));
                    maxLimestoneWeight = math.max(maxLimestoneWeight, w0.z);
                    maxGraniteWeight = math.max(maxGraniteWeight, w1.z);
                    worstNegative = math.max(worstNegative,
                        -math.min(math.min(math.cmin(w0), math.cmin(w1)), w2.x));
                    maxLowlandSoilWeight = math.max(maxLowlandSoilWeight, w2.x);

                    float3 rebuilt =
                        w0.x * TerrainColor.LayerColor(0, pal) + w0.y * TerrainColor.LayerColor(1, pal) +
                        w0.z * TerrainColor.LayerColor(2, pal) + w0.w * TerrainColor.LayerColor(3, pal) +
                        w1.x * TerrainColor.LayerColor(4, pal) + w1.y * TerrainColor.LayerColor(5, pal) +
                        w1.z * TerrainColor.LayerColor(6, pal) + w1.w * TerrainColor.LayerColor(7, pal) +
                        w2.x * TerrainColor.LayerColor(8, pal);
                    float3 expected = TerrainColor.Evaluate(h, ny, m, pal);
                    worstColor = math.max(worstColor, math.cmax(math.abs(rebuilt - expected)));
                    cases++;
                }
        Check("Terrain layer weights are non-negative and sum to 1",
            worstSum < 1e-5f && worstNegative < 1e-6f, "cases=" + cases + " worst |sum-1|=" + worstSum);
        Check("Terrain layer weights reproduce the palette colour",
            worstColor < 1e-4f, "cases=" + cases + " worst channel error=" + worstColor);
        Check("rock coverage reaches both limestone and granite layers",
            maxLimestoneWeight > 1e-4f && maxGraniteWeight > 1e-4f,
            "limestone max=" + maxLimestoneWeight + " granite max=" + maxGraniteWeight);
        Check("moist lowlands contribute to the dedicated soil layer",
            maxLowlandSoilWeight > 1e-4f, "lowland soil max=" + maxLowlandSoilWeight);

        PaletteBlend openGrass = TerrainColor.Blend(10f, 1f, 0f, 0f, pal);
        PaletteBlend shadedGrass = TerrainColor.Blend(10f, 1f, 0f, 0.8f, pal);
        TerrainColor.Weights(openGrass, out float4 open0, out float4 open1, out float4 open2);
        TerrainColor.Weights(shadedGrass, out float4 shaded0, out float4 shaded1, out float4 shaded2);
        float openSum = open0.x + open0.y + open0.z + open0.w + open1.x + open1.y + open1.z + open1.w + open2.x;
        float shadedSum = shaded0.x + shaded0.y + shaded0.z + shaded0.w + shaded1.x + shaded1.y + shaded1.z + shaded1.w + shaded2.x;
        Check("local shade shifts grass from bright to dark without changing total weight",
            open0.y < 1e-6f && shaded0.y > open0.y && shaded0.x < open0.x &&
            Math.Abs(openSum - 1f) < 1e-5f && Math.Abs(shadedSum - 1f) < 1e-5f,
            "bright open=" + open0.x + " dark open=" + open0.y +
            " bright shade=" + shaded0.x + " dark shade=" + shaded0.y);

        float treeCellSize = 64f / WorldNoise.PropCellsPerChunk(64f, 5.5f);
        float shadeA = WorldNoise.GrassShadeMask(27f, 39f, 10f, 1f, 0.25f,
            np, pal, treeCellSize, 0.8f, true, 0.6f, true);
        float shadeB = WorldNoise.GrassShadeMask(27f, 39f, 10f, 1f, 0.25f,
            np, pal, treeCellSize, 0.8f, true, 0.6f, true);
        float mountainShade = WorldNoise.GrassShadeMask(27f, 39f, pal.rockFrom + 20f, 1f, 0.25f,
            np, pal, treeCellSize, 0.8f, true, 0.6f, true);
        Check("grass shade mask is deterministic and excludes high mountain surfaces",
            shadeA == shadeB && shadeA >= 0f && shadeA <= 1f && mountainShade == 0f,
            "repeat=" + shadeA + " high-altitude=" + mountainShade);

        // 2) The real alphamap job consumes a generated heightmap. Exercise both supported tile scales
        // so the slope derivative cannot silently assume one-metre heightmap spacing.
        TerrainAlphamapChunkSizeTest(np, pal, 64);
        TerrainAlphamapChunkSizeTest(np, pal, 128);
    }

    static void TerrainAlphamapChunkSizeTest(NoiseParams np, PaletteParams pal, int chunkSize)
    {
        const int HeightRes = 65;
        const int AlphaRes = 64;
        const float MinHeight = -256f;
        const float HeightRange = 512f;
        int sampleStep = chunkSize / (HeightRes - 1);
        var coord = new int2(3, -2);

        var heights = new NativeArray<float>(HeightRes * HeightRes, Allocator.Temp);
        var heightJob = new BuildTerrainHeightmapJob
        {
            coord = coord,
            chunkSize = chunkSize,
            sampleStep = sampleStep,
            resolution = HeightRes,
            minHeight = MinHeight,
            heightRange = HeightRange,
            noiseP = np,
            heights = heights
        };
        for (int i = 0; i < heights.Length; i++)
            heightJob.Execute(i);

        var a0 = new NativeArray<float4>(AlphaRes * AlphaRes, Allocator.Temp);
        var a1 = new NativeArray<float4>(AlphaRes * AlphaRes, Allocator.Temp);
        var a2 = new NativeArray<float4>(AlphaRes * AlphaRes, Allocator.Temp);
        var job = new BuildTerrainAlphamapJob
        {
            coord = coord,
            chunkSize = chunkSize,
            resolution = AlphaRes,
            noiseP = np,
            pal = pal,
            terrainHeights = heights,
            heightmapResolution = HeightRes,
            heightmapSampleStep = sampleStep,
            terrainMinHeight = MinHeight,
            terrainHeightRange = HeightRange,
            treeCellSize = chunkSize / (float)WorldNoise.PropCellsPerChunk(chunkSize, 5.5f),
            treeDensity = 0.8f,
            makeTrees = true,
            rockDensity = 0.6f,
            makeRocks = true,
            alpha0 = a0,
            alpha1 = a1,
            alpha2 = a2
        };

        float worstSum = 0f;
        for (int i = 0; i < a0.Length; i++)
        {
            job.Execute(i);
            float4 w0 = a0[i], w1 = a1[i], w2 = a2[i];
            worstSum = math.max(worstSum,
                math.abs(w0.x + w0.y + w0.z + w0.w + w1.x + w1.y + w1.z + w1.w + w2.x - 1f));
        }

        int[] probes = { 0, 1, 31, 32, 62, 63 };
        float texel = (float)chunkSize / AlphaRes;
        float worstColor = 0f;
        for (int pi = 0; pi < probes.Length; pi++)
        {
            int tx = probes[pi], tz = probes[(pi + 3) % probes.Length];
            float wx = (float)WorldGrid.ChunkOrigin(coord.x, chunkSize) + (tx + 0.5f) * texel;
            float wz = (float)WorldGrid.ChunkOrigin(coord.y, chunkSize) + (tz + 0.5f) * texel;

            int h00Index = tz * HeightRes + tx;
            int h10Index = h00Index + 1;
            int h01Index = h00Index + HeightRes;
            int h11Index = h01Index + 1;
            float h00 = MinHeight + heights[h00Index] * HeightRange;
            float h10 = MinHeight + heights[h10Index] * HeightRange;
            float h01 = MinHeight + heights[h01Index] * HeightRange;
            float h11 = MinHeight + heights[h11Index] * HeightRange;
            float inverseSampleStep = 1f / sampleStep;
            float gx = 0.5f * ((h10 + h11) - (h00 + h01)) * inverseSampleStep;
            float gz = 0.5f * ((h01 + h11) - (h00 + h10)) * inverseSampleStep;
            float ny = math.rsqrt(1f + gx * gx + gz * gz);
            float h = 0.25f * (h00 + h10 + h01 + h11);
            float moisture = WorldNoise.Moisture(wx, wz, h, np, pal);
            float darkGrass = WorldNoise.GrassShadeMask(
                wx, wz, h, ny, moisture, np, pal, job.treeCellSize,
                job.treeDensity, job.makeTrees, job.rockDensity, job.makeRocks);
            float3 expected = TerrainColor.Evaluate(h, ny, moisture, darkGrass, pal);

            int k = tz * AlphaRes + tx;
            float4 w0 = a0[k], w1 = a1[k], w2 = a2[k];
            float3 rebuilt =
                w0.x * TerrainColor.LayerColor(0, pal) + w0.y * TerrainColor.LayerColor(1, pal) +
                w0.z * TerrainColor.LayerColor(2, pal) + w0.w * TerrainColor.LayerColor(3, pal) +
                w1.x * TerrainColor.LayerColor(4, pal) + w1.y * TerrainColor.LayerColor(5, pal) +
                w1.z * TerrainColor.LayerColor(6, pal) + w1.w * TerrainColor.LayerColor(7, pal) +
                w2.x * TerrainColor.LayerColor(8, pal);
            worstColor = math.max(worstColor, math.cmax(math.abs(rebuilt - expected)));
        }

        Check($"Terrain alphamap weights are normalised for {chunkSize}m tiles",
            worstSum < 1e-5f, AlphaRes * AlphaRes + " texels, worst |sum-1|=" + worstSum);
        Check($"Terrain alphamap texels use the correct heightmap step for {chunkSize}m tiles",
            worstColor < 2e-3f, "probed " + probes.Length + " texels, worst channel error=" + worstColor);

        heights.Dispose();
        a0.Dispose();
        a1.Dispose();
        a2.Dispose();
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
