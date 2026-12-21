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
        float maxLimestoneWeight = 0f, maxLowlandSoilWeight = 0f;
        for (float h = -40f; h <= 120f; h += 2.5f)
            for (float ny = 0.30f; ny <= 1.0001f; ny += 0.05f)
                for (float m = -1f; m <= 1.0001f; m += 0.2f)
                {
                    PaletteBlend blend = TerrainColor.Blend(h, ny, m, pal);
                    TerrainColor.Weights(blend, out float4 w0, out float4 w1);
                    float sum = w0.x + w0.y + w0.z + w0.w + w1.x + w1.y + w1.z + w1.w;
                    worstSum = math.max(worstSum, math.abs(sum - 1f));
                    maxLimestoneWeight = math.max(maxLimestoneWeight, w0.z);
                    worstNegative = math.max(worstNegative, -math.min(math.cmin(w0), math.cmin(w1)));
                    maxLowlandSoilWeight = math.max(maxLowlandSoilWeight, w1.z);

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
        Check("exposed rock contributes to the limestone layer",
            maxLimestoneWeight > 1e-4f, "limestone max=" + maxLimestoneWeight);
        Check("moist lowlands contribute to the dedicated soil layer",
            maxLowlandSoilWeight > 1e-4f, "lowland soil max=" + maxLowlandSoilWeight);

        PaletteBlend openGrass = TerrainColor.Blend(10f, 1f, 0f, 0f, pal);
        PaletteBlend shadedGrass = TerrainColor.Blend(10f, 1f, 0f, 0.8f, pal);
        TerrainColor.Weights(openGrass, out float4 open0, out float4 open1);
        TerrainColor.Weights(shadedGrass, out float4 shaded0, out float4 shaded1);
        float openSum = open0.x + open0.y + open0.z + open0.w + open1.x + open1.y + open1.z + open1.w;
        float shadedSum = shaded0.x + shaded0.y + shaded0.z + shaded0.w + shaded1.x + shaded1.y + shaded1.z + shaded1.w;
        Check("local shade shifts grass from bright to dark without changing total weight",
            open0.y < 1e-6f && shaded0.y > open0.y && shaded0.x < open0.x &&
            Math.Abs(openSum - 1f) < 1e-5f && Math.Abs(shadedSum - 1f) < 1e-5f,
            "bright open=" + open0.x + " dark open=" + open0.y +
            " bright shade=" + shaded0.x + " dark shade=" + shaded0.y);

        float surfaceNoise = WorldNoise.SurfaceBlendNoise(27f, 39f, np);
        float shadeA = WorldNoise.GrassShadeMask(10f, 1f, 0.25f,
            surfaceNoise, pal, 0.8f, true);
        float shadeB = WorldNoise.GrassShadeMask(10f, 1f, 0.25f,
            WorldNoise.SurfaceBlendNoise(27f, 39f, np), pal, 0.8f, true);
        float mountainShade = WorldNoise.GrassShadeMask(pal.rockFrom + 20f, 1f, 0.25f,
            surfaceNoise, pal, 0.8f, true);
        float disabledShade = WorldNoise.GrassShadeMask(10f, 1f, 0.25f,
            surfaceNoise, pal, 0.8f, false);

        int shadedSamples = 0;
        const int MaskGrid = 96;
        for (int z = -96; z < 96; z += 2)
            for (int x = -96; x < 96; x += 2)
            {
                float n = WorldNoise.SurfaceBlendNoise(x, z, np);
                float mask = WorldNoise.GrassShadeMask(10f, 1f, 0.65f, n, pal, 0.8f, true);
                if (mask > 0.05f) shadedSamples++;
            }
        float shadeCoverage = shadedSamples / (float)(MaskGrid * MaskGrid);

        PaletteBlend edgeLow = TerrainColor.Blend(10f, 0.93f, 0f, 0f, -1f, pal);
        PaletteBlend edgeHigh = TerrainColor.Blend(10f, 0.93f, 0f, 0f, 1f, pal);
        TerrainColor.Weights(edgeLow, out float4 edgeLow0, out float4 edgeLow1);
        TerrainColor.Weights(edgeHigh, out float4 edgeHigh0, out float4 edgeHigh1);
        float transitionDifference = math.cmax(math.abs(edgeLow0 - edgeHigh0)) +
                                     math.cmax(math.abs(edgeLow1 - edgeHigh1));

        Check("forest floor uses deterministic broad patches, stays sparse and respects tree toggle",
            shadeA == shadeB && shadeA >= 0f && shadeA <= 1f &&
            mountainShade == 0f && disabledShade == 0f &&
            shadeCoverage > 0.01f && shadeCoverage < 0.30f,
            "repeat=" + shadeA + " high-altitude=" + mountainShade +
            " disabled=" + disabledShade + " patch coverage=" + shadeCoverage);
        Check("world-space surface breakup gently varies material transition edges",
            transitionDifference > 1e-4f,
            "weight difference between opposite field extremes=" + transitionDifference);

        PaletteBlend rockLower = TerrainColor.Blend(50f, 1f, 0.9f, 0f, 0f, pal);
        PaletteBlend rockMiddle = TerrainColor.Blend(64f, 1f, 0.9f, 0f, 0f, pal);
        PaletteBlend rockUpper = TerrainColor.Blend(78f, 1f, 0.9f, 0f, 0f, pal);
        PaletteBlend rockHigh = TerrainColor.Blend(86f, 1f, 0.9f, 0f, 0f, pal);
        PaletteBlend wetLowland = TerrainColor.Blend(12f, 1f, 1f, 0f, 0f, pal);
        PaletteBlend wetHill = TerrainColor.Blend(44f, 1f, 1f, 0f, 0f, pal);
        Check("mountain limestone builds as a broad gradual altitude band",
            rockLower.rock < rockMiddle.rock &&
            rockMiddle.rock < rockUpper.rock &&
            rockUpper.rock < rockHigh.rock &&
            rockLower.rock < 1e-4f && rockMiddle.rock > 0.05f &&
            rockUpper.rock > 0.45f && rockHigh.rock < 1f,
            "rock weights=" + rockLower.rock + "," + rockMiddle.rock + "," +
            rockUpper.rock + "," + rockHigh.rock);
        Check("wet soil stays in lowlands instead of reappearing on upper hills",
            wetLowland.lowlandSoil > 0.9f && wetHill.lowlandSoil < 1e-4f,
            "lowland=" + wetLowland.lowlandSoil + " upper hill=" + wetHill.lowlandSoil);

        // 2) The real alphamap job consumes a generated heightmap. Exercise both supported tile scales
        // so the slope derivative cannot silently assume one-metre heightmap spacing.
        TerrainAlphamapChunkSizeTest(np, pal, 64, 64);
        TerrainAlphamapChunkSizeTest(np, pal, 64, 128);
        TerrainAlphamapChunkSizeTest(np, pal, 128, 64);
        TerrainAlphamapChunkSizeTest(np, pal, 128, 128);
    }

    static void TerrainAlphamapChunkSizeTest(NoiseParams np, PaletteParams pal, int chunkSize, int alphaRes)
    {
        const int HeightRes = 65;
        int AlphaRes = alphaRes;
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
            treeDensity = 0.8f,
            makeTrees = true,
            alpha0 = a0,
            alpha1 = a1
        };

        float worstSum = 0f;
        for (int i = 0; i < a0.Length; i++)
        {
            job.Execute(i);
            float4 w0 = a0[i], w1 = a1[i];
            worstSum = math.max(worstSum,
                math.abs(w0.x + w0.y + w0.z + w0.w + w1.x + w1.y + w1.z + w1.w - 1f));
        }

        int[] probes = { 0, 1, AlphaRes / 4, AlphaRes / 2, AlphaRes - 2, AlphaRes - 1 };
        float texel = (float)chunkSize / AlphaRes;
        float worstColor = 0f;
        for (int pi = 0; pi < probes.Length; pi++)
        {
            int tx = probes[pi], tz = probes[(pi + 3) % probes.Length];
            float wx = (float)WorldGrid.ChunkOrigin(coord.x, chunkSize) + (tx + 0.5f) * texel;
            float wz = (float)WorldGrid.ChunkOrigin(coord.y, chunkSize) + (tz + 0.5f) * texel;

            float heightmapX = (tx + 0.5f) * (HeightRes - 1f) / AlphaRes;
            float heightmapZ = (tz + 0.5f) * (HeightRes - 1f) / AlphaRes;
            int hx0 = Math.Min((int)Math.Floor(heightmapX), HeightRes - 2);
            int hz0 = Math.Min((int)Math.Floor(heightmapZ), HeightRes - 2);
            float fx = math.saturate(heightmapX - hx0);
            float fz = math.saturate(heightmapZ - hz0);
            int h00Index = hz0 * HeightRes + hx0;
            int h10Index = h00Index + 1;
            int h01Index = h00Index + HeightRes;
            int h11Index = h01Index + 1;
            float h00 = MinHeight + heights[h00Index] * HeightRange;
            float h10 = MinHeight + heights[h10Index] * HeightRange;
            float h01 = MinHeight + heights[h01Index] * HeightRange;
            float h11 = MinHeight + heights[h11Index] * HeightRange;
            float inverseSampleStep = 1f / sampleStep;
            float top = math.lerp(h00, h10, fx);
            float bottom = math.lerp(h01, h11, fx);
            float h = math.lerp(top, bottom, fz);
            float gx = math.lerp(h10 - h00, h11 - h01, fz) * inverseSampleStep;
            float gz = math.lerp(h01 - h00, h11 - h10, fx) * inverseSampleStep;
            float ny = math.rsqrt(1f + gx * gx + gz * gz);
            float moisture = WorldNoise.Moisture(wx, wz, h, np, pal);
            float surfaceNoise = WorldNoise.SurfaceBlendNoise(wx, wz, np);
            float darkGrass = WorldNoise.GrassShadeMask(
                h, ny, moisture, surfaceNoise, pal, job.treeDensity, job.makeTrees);
            float3 expected = TerrainColor.Evaluate(h, ny, moisture, darkGrass, surfaceNoise, pal);

            int k = tz * AlphaRes + tx;
            float4 w0 = a0[k], w1 = a1[k];
            float3 rebuilt =
                w0.x * TerrainColor.LayerColor(0, pal) + w0.y * TerrainColor.LayerColor(1, pal) +
                w0.z * TerrainColor.LayerColor(2, pal) + w0.w * TerrainColor.LayerColor(3, pal) +
                w1.x * TerrainColor.LayerColor(4, pal) + w1.y * TerrainColor.LayerColor(5, pal) +
                w1.z * TerrainColor.LayerColor(6, pal) + w1.w * TerrainColor.LayerColor(7, pal);
            worstColor = math.max(worstColor, math.cmax(math.abs(rebuilt - expected)));
        }

        Check($"Terrain alphamap weights are normalised for {chunkSize}m tiles at {AlphaRes}²",
            worstSum < 1e-5f, AlphaRes * AlphaRes + " texels, worst |sum-1|=" + worstSum);
        Check($"Terrain alphamap texels use the correct bilinear height sample for {chunkSize}m tiles at {AlphaRes}²",
            worstColor < 2e-3f, "probed " + probes.Length + " texels, worst channel error=" + worstColor);

        heights.Dispose();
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
