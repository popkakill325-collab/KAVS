using System;
using Unity.Collections;
using Unity.Mathematics;
using KAVS.World;
using KAVS.World.Trees;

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
        TerrainNoiseSanitizationTest();
        TerrainPaletteSanitizationTest();
        TreeVariantLayoutTest();
        GridBoundaryTest();
        TerrainHeightmapTest(noise);
        TerrainPaletteTest(noise);
        TerrainPresetTest();
        TreeRenderModeTest(noise);
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }

    static void TreeVariantLayoutTest()
    {
        bool valid = ForestLayout.VariantCount == 8 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Oak) == 1 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Birch) == 1 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Pine) == 1 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Spruce) == 1 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Acacia) == 1 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Sakura) == 1 &&
                     ForestLayout.VariantCountForSpecies(TreeSpecies.Palm) == 2;

        for (int species = 0; species < (int)TreeSpecies.Palm; species++)
            valid &= ForestLayout.GetVariantIndex((TreeSpecies)species) == species &&
                     ForestLayout.GetSpeciesIndexForVariant(species) == species;

        valid &= ForestLayout.GetVariantIndex(TreeSpecies.Palm, 0) == 6 &&
                 ForestLayout.GetVariantIndex(TreeSpecies.Palm, 1) == 7 &&
                 ForestLayout.GetSpeciesIndexForVariant(6) == (int)TreeSpecies.Palm &&
                 ForestLayout.GetSpeciesIndexForVariant(7) == (int)TreeSpecies.Palm &&
                 ForestLayout.GetSpeciesIndexForVariant(8) == -1;

        Check("Tree Kit uses six canonical species slots plus two Palm variants",
            valid,
            "slots=" + ForestLayout.VariantCount + " Palm=" +
            ForestLayout.GetVariantIndex(TreeSpecies.Palm, 0) + "/" +
            ForestLayout.GetVariantIndex(TreeSpecies.Palm, 1));
    }

    static void TreeRenderModeTest(NoiseParams np)
    {
        const float ChunkSize = 64f;
        const float Spacing = 5.5f;
        int cells = WorldNoise.PropCellsPerChunk(ChunkSize, Spacing);
        int cellCount = cells * cells;
        int capacity = cellCount * BuildPropsJob.MaxPerCell;

        var vertices = new NativeArray<float3>(capacity, Allocator.Temp);
        var normals = new NativeArray<float3>(capacity, Allocator.Temp);
        var colors = new NativeArray<UnityEngine.Color32>(capacity, Allocator.Temp);
        var uvs = new NativeArray<float2>(capacity, Allocator.Temp);
        var indices = new NativeArray<ushort>(capacity, Allocator.Temp);
        var info = new NativeArray<float3>(1, Allocator.Temp);
        var trees = new NativeArray<TreeSpawnData>(cellCount, Allocator.Temp);
        var treeInfo = new NativeArray<int>(1, Allocator.Temp);
        var felledIds = new NativeArray<ulong>(1, Allocator.Temp);

        var job = new BuildPropsJob
        {
            chunkSize = ChunkSize,
            cells = cells,
            seed = 1337,
            treeDensity = 1f,
            rockDensity = 0f,
            makeTrees = true,
            makeRocks = false,
            noiseP = np,
            pal = new TerrainPalette().ToParams(),
            trees = trees,
            treeInfo = treeInfo,
            felledIds = felledIds,
            felledCount = 0,
            vertices = vertices,
            normals = normals,
            colors = colors,
            uvs = uvs,
            indices = indices,
            info = info
        };

        bool foundTreeChunk = false;
        int treePlacementCount = 0;
        int repeatedTreePlacementCount = 0;
        int felledTreePlacementCount = 0;
        int noTreePlacementCount = -1;
        int propVertexCount = 0;
        int repeatedPropVertexCount = 0;

        for (int z = -8; z <= 8 && !foundTreeChunk; z++)
        {
            for (int x = -8; x <= 8 && !foundTreeChunk; x++)
            {
                job.coord = new int2(x, z);
                job.makeTrees = true;
                job.felledCount = 0;
                job.Execute();
                treePlacementCount = treeInfo[0];
                propVertexCount = (int)info[0].x;
                if (treePlacementCount <= 0)
                    continue;

                // Near prefab vs far impostor is a KAVSTreeChunk rendering decision.
                // BuildPropsJob always emits the same TreeSpawnData contract.
                job.Execute();
                repeatedTreePlacementCount = treeInfo[0];
                repeatedPropVertexCount = (int)info[0].x;

                felledIds[0] = trees[0].id;
                job.felledCount = 1;
                job.Execute();
                felledTreePlacementCount = treeInfo[0];

                job.makeTrees = false;
                job.felledCount = 0;
                job.Execute();
                noTreePlacementCount = treeInfo[0];
                foundTreeChunk = true;
            }
        }

        bool variantsInRange = foundTreeChunk;
        for (int i = 0; i < treePlacementCount; i++)
            variantsInRange &= ForestLayout.IsVariantIndexValid(trees[i].variant);
        Check("terrain tree records use only valid compact Tree Kit slots",
            variantsInRange,
            "placements=" + treePlacementCount + " slotCount=" + ForestLayout.VariantCount);

        Check("forest chunks emit Tree Kit spawn records",
            foundTreeChunk && treePlacementCount > 0,
            "tree placements=" + treePlacementCount);
        Check("Tree Kit spawn generation is deterministic across rebuilds",
            foundTreeChunk && repeatedTreePlacementCount == treePlacementCount &&
            repeatedPropVertexCount == propVertexCount,
            "tree placements=" + treePlacementCount + "/" + repeatedTreePlacementCount +
            " prop vertices=" + propVertexCount + "/" + repeatedPropVertexCount);
        Check("felled tree IDs are excluded from Tree Kit spawn records",
            foundTreeChunk && felledTreePlacementCount < treePlacementCount,
            "placements before/after felling=" + treePlacementCount + "/" + felledTreePlacementCount);
        Check("disabling tree generation emits no Tree Kit spawn records",
            foundTreeChunk && noTreePlacementCount == 0,
            "placements with makeTrees=false=" + noTreePlacementCount);

        vertices.Dispose();
        normals.Dispose();
        colors.Dispose();
        uvs.Dispose();
        indices.Dispose();
        info.Dispose();
        trees.Dispose();
        treeInfo.Dispose();
        felledIds.Dispose();
    }

    static void TerrainNoiseSanitizationTest()
    {
        var malformed = new TerrainNoise
        {
            continentSize = float.NaN,
            landAmount = float.PositiveInfinity,
            oceanDepth = float.NaN,
            erosionSize = 0f,
            mountainAmount = float.NaN,
            terrainScale = 0f,
            octaves = 0,
            lacunarity = float.NaN,
            gain = float.PositiveInfinity,
            warp = float.NaN,
            bumpHeight = float.PositiveInfinity,
            bumpSize = 0f,
            terraceStep = float.NaN,
            terraceStrength = float.PositiveInfinity
        };

        NoiseParams safe = malformed.ToParams(1337);
        bool rangesValid =
            safe.continentSize >= 200f && safe.oceanDepth >= 10f &&
            safe.erosionSize >= 200f && safe.terrainScale >= 20f &&
            safe.octaves >= 1 && safe.octaves <= 6 &&
            safe.lacunarity >= 1.5f && safe.lacunarity <= 3f &&
            safe.gain >= 0.2f && safe.gain <= 0.8f &&
            safe.warp >= 0f && safe.warp <= 1.5f &&
            safe.bumpHeight >= 0f && safe.bumpHeight <= 1.5f &&
            safe.bumpSize >= 2f && safe.terraceStep == 0f &&
            safe.terraceStrength >= 0f && safe.terraceStrength <= 1f;
        float sample = WorldNoise.NaturalHeight(123f, -456f, safe);
        bool finiteSample = !float.IsNaN(sample) && !float.IsInfinity(sample);

        Check("TerrainNoise.ToParams sanitizes non-finite and out-of-range settings",
            rangesValid && finiteSample,
            "octaves=" + safe.octaves + " terrainScale=" + safe.terrainScale +
            " sample=" + sample);
    }

    static void TerrainPaletteSanitizationTest()
    {
        var malformed = new TerrainPalette
        {
            grass = new UnityEngine.Color(float.NaN, 0.5f, 0.5f),
            waterLevel = float.NaN,
            sandWidth = 0f,
            forestFrom = 100f,
            forestTo = -100f,
            rockFrom = 60f,
            snowFrom = -100f,
            rockSlope = float.NaN
        };

        PaletteParams safe = malformed.ToParams();
        PaletteBlend blend = TerrainColor.Blend(0f, 1f, 0f, safe);
        TerrainColor.Weights(blend, out float4 w0, out float4 w1);
        float sum = w0.x + w0.y + w0.z + w0.w + w1.x;
        bool finite = !float.IsNaN(safe.grass.x) && !float.IsInfinity(safe.grass.x) &&
                      !float.IsNaN(sum) && !float.IsInfinity(sum);
        Check("TerrainPalette.ToParams prevents degenerate sand transitions and invalid palette values",
            finite && safe.sandWidth >= 0.1f && safe.forestTo > safe.forestFrom &&
            safe.snowFrom >= safe.rockFrom && Math.Abs(sum - 1f) < 1e-5f,
            "sandWidth=" + safe.sandWidth + " forest=" + safe.forestFrom + "/" +
            safe.forestTo + " snow/rock=" + safe.snowFrom + "/" + safe.rockFrom +
            " weightSum=" + sum);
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

        int cases = 0;
        float worstSum = 0f, worstColor = 0f, worstNegative = 0f;
        float maxSoilWeight = 0f, maxSandWeight = 0f, maxLimestoneWeight = 0f, maxSnowWeight = 0f;
        for (float h = -40f; h <= 120f; h += 2.5f)
            for (float ny = 0.30f; ny <= 1.0001f; ny += 0.05f)
                for (float noise = -1f; noise <= 1.0001f; noise += 0.2f)
                {
                    PaletteBlend blend = TerrainColor.Blend(h, ny, noise, pal);
                    TerrainColor.Weights(blend, out float4 w0, out float4 w1);
                    float sum = w0.x + w0.y + w0.z + w0.w + w1.x;
                    worstSum = math.max(worstSum, math.abs(sum - 1f));
                    worstNegative = math.max(worstNegative,
                        -math.min(math.min(math.cmin(w0), w1.x), math.cmin(w1)));
                    maxSoilWeight = math.max(maxSoilWeight, w0.y);
                    maxLimestoneWeight = math.max(maxLimestoneWeight, w0.z);
                    maxSandWeight = math.max(maxSandWeight, w0.w);
                    maxSnowWeight = math.max(maxSnowWeight, w1.x);

                    float3 rebuilt =
                        w0.x * TerrainColor.LayerColor(TerrainColor.LayerGrass, pal) +
                        w0.y * TerrainColor.LayerColor(TerrainColor.LayerSoil, pal) +
                        w0.z * TerrainColor.LayerColor(TerrainColor.LayerLimestone, pal) +
                        w0.w * TerrainColor.LayerColor(TerrainColor.LayerSand, pal) +
                        w1.x * TerrainColor.LayerColor(TerrainColor.LayerSnow, pal);
                    float3 expected = TerrainColor.Evaluate(h, ny, noise, pal);
                    worstColor = math.max(worstColor, math.cmax(math.abs(rebuilt - expected)));
                    cases++;
                }

        Check("Terrain exposes exactly five ordered material layers",
            TerrainColor.LayerCount == 5 &&
            TerrainColor.LayerGrass == 0 && TerrainColor.LayerSoil == 1 &&
            TerrainColor.LayerLimestone == 2 && TerrainColor.LayerSand == 3 &&
            TerrainColor.LayerSnow == 4,
            "GRAS, SOIL, LIMESTONE, SAND, SNOW");

        Check("five-layer weights are non-negative and sum to 1",
            worstSum < 1e-5f && worstNegative < 1e-6f,
            "cases=" + cases + " worst |sum-1|=" + worstSum + " worst negative=" + worstNegative);
        Check("five-layer weights reproduce the palette colour",
            worstColor < 1e-4f,
            "cases=" + cases + " worst channel error=" + worstColor);
        Check("soil contributes to the single soil layer on slopes",
            maxSoilWeight > 0.5f,
            "soil max=" + maxSoilWeight);
        Check("coastal and underwater sand share the single sand layer",
            maxSandWeight > 0.9f,
            "sand max=" + maxSandWeight);
        Check("exposed rock contributes to the limestone layer",
            maxLimestoneWeight > 1e-4f,
            "limestone max=" + maxLimestoneWeight);
        Check("high mountain terrain contributes to the snow layer",
            maxSnowWeight > 1e-4f,
            "snow max=" + maxSnowWeight);

        PaletteBlend shallowWater = TerrainColor.Blend(-2f, 1f, 0f, pal);
        PaletteBlend beach = TerrainColor.Blend(1f, 1f, 0f, pal);
        PaletteBlend inland = TerrainColor.Blend(12f, 1f, 0f, pal);
        Check("the merged sand layer covers seabed, beach and fades on inland terrain",
            shallowWater.sand > 0.99f && beach.sand > 0.1f && inland.sand < 1e-4f,
            "underwater=" + shallowWater.sand + " beach=" + beach.sand + " inland=" + inland.sand);

        float lowSlopeSoil = TerrainColor.Blend(12f, 1f, 0f, pal).soil;
        float steepSoil = TerrainColor.Blend(12f, 0.65f, 0f, pal).soil;
        Check("the unified soil layer still follows terrain slope",
            lowSlopeSoil < 1e-4f && steepSoil > 0.9f,
            "flat=" + lowSlopeSoil + " steep=" + steepSoil);

        PaletteBlend rockLower = TerrainColor.Blend(50f, 1f, 0f, pal);
        PaletteBlend rockMiddle = TerrainColor.Blend(64f, 1f, 0f, pal);
        PaletteBlend rockUpper = TerrainColor.Blend(78f, 1f, 0f, pal);
        PaletteBlend rockHigh = TerrainColor.Blend(86f, 1f, 0f, pal);
        Check("mountain limestone builds as a broad gradual altitude band",
            rockLower.rock < rockMiddle.rock &&
            rockMiddle.rock < rockUpper.rock &&
            rockUpper.rock < rockHigh.rock &&
            rockLower.rock < 1e-4f && rockMiddle.rock > 0.05f &&
            rockUpper.rock > 0.45f && rockHigh.rock < 1f,
            "rock weights=" + rockLower.rock + "," + rockMiddle.rock + "," +
            rockUpper.rock + "," + rockHigh.rock);

        PaletteBlend edgeLow = TerrainColor.Blend(10f, 0.93f, -1f, pal);
        PaletteBlend edgeHigh = TerrainColor.Blend(10f, 0.93f, 1f, pal);
        TerrainColor.Weights(edgeLow, out float4 edgeLow0, out float4 edgeLow1);
        TerrainColor.Weights(edgeHigh, out float4 edgeHigh0, out float4 edgeHigh1);
        float transitionDifference = math.cmax(math.abs(edgeLow0 - edgeHigh0)) +
                                     math.cmax(math.abs(edgeLow1 - edgeHigh1));
        Check("world-space surface breakup gently varies five-layer transition edges",
            transitionDifference > 1e-4f,
            "weight difference between opposite field extremes=" + transitionDifference);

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
            alpha0 = a0,
            alpha1 = a1
        };

        float worstSum = 0f;
        for (int i = 0; i < a0.Length; i++)
        {
            job.Execute(i);
            float4 w0 = a0[i], w1 = a1[i];
            worstSum = math.max(worstSum,
                math.abs(w0.x + w0.y + w0.z + w0.w + w1.x - 1f));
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
            float surfaceNoise = WorldNoise.SurfaceBlendNoise(wx, wz, np);
            float3 expected = TerrainColor.Evaluate(h, ny, surfaceNoise, pal);

            int k = tz * AlphaRes + tx;
            float4 w0 = a0[k], w1 = a1[k];
            float3 rebuilt =
                w0.x * TerrainColor.LayerColor(TerrainColor.LayerGrass, pal) +
                w0.y * TerrainColor.LayerColor(TerrainColor.LayerSoil, pal) +
                w0.z * TerrainColor.LayerColor(TerrainColor.LayerLimestone, pal) +
                w0.w * TerrainColor.LayerColor(TerrainColor.LayerSand, pal) +
                w1.x * TerrainColor.LayerColor(TerrainColor.LayerSnow, pal);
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
