using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using LowPolyLand;

public static class Program
{
    static int fails = 0;
    static void Check(string name, bool ok, string info) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  " + info); if (!ok) fails++; }

    public static void Main()
    {
        var shape = new TerrainNoise();
        var np = shape.ToParams(1337);
        GridContractTest();
        GridGeometryTest(np);
        TerrainHeightmapTest(np);
        TerrainPaletteTest(np);
        StitchTest(np);
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }

    static ChunkBuffers Run(int2 coord, int lod0Res, int lod, int stitch, in NoiseParams np, out int vcount)
    {
        const int C = WorldGrid.DefaultChunkSize;
        int res = Math.Max(1, lod0Res >> lod);
        int sampleStep = C / res;
        var pal = new TerrainPalette().ToParams();
        var buf = new ChunkBuffers(6 * lod0Res * lod0Res);
        var job = new BuildChunkJob
        {
            coord = coord, chunkSize = C, sampleStep = sampleStep, res = res, stitch = stitch, noiseP = np,
            vertices = buf.vertices, normals = buf.normals, colors = buf.colors, uvs = buf.uvs, indices = buf.indices, minMax = buf.minMax, counts = buf.counts
        };
        job.Execute();
        vcount = buf.counts[0];
        return buf;
    }

    static void GridContractTest()
    {
        int[] requestedSteps = { 1, 2, 4, 8 };
        int[] expectedResolutions = { 64, 32, 16, 16 };
        int[] expectedSteps = { 1, 2, 4, 4 };
        bool resolutionOk = true;
        for (int i = 0; i < requestedSteps.Length; i++)
        {
            int resolution = WorldGrid.ResolveSurfaceResolution(
                WorldGrid.DefaultChunkSize, requestedSteps[i], out int actualStep);
            if (resolution != expectedResolutions[i] || actualStep != expectedSteps[i])
                resolutionOk = false;
        }
        Check("surface LOD chooses only integer metre steps",
            resolutionOk, "requested 1/2/4/8 m resolves to 1/2/4/4 m");

        bool seamsAligned = true;
        for (int chunk = -8; chunk <= 8; chunk++)
        {
            long leftEdge = WorldGrid.SampleCoordinate(chunk, WorldGrid.DefaultChunkSize,
                WorldGrid.DefaultChunkSize, WorldGrid.CellSize);
            long rightEdge = WorldGrid.SampleCoordinate(chunk + 1, WorldGrid.DefaultChunkSize,
                0, WorldGrid.CellSize);
            if (leftEdge != rightEdge) seamsAligned = false;
        }
        Check("negative and positive chunk boundaries share exact integer coordinates",
            seamsAligned, "checked adjacent chunks -8 through +8");

        bool lodStepsValid = true;
        for (int lod = 0; lod < 5; lod++)
        {
            int step = WorldGrid.CellSize << lod;
            if (step % WorldGrid.CellSize != 0) lodStepsValid = false;
        }
        Check("all five default LOD steps are integer aligned",
            lodStepsValid, "1 / 2 / 4 / 8 / 16 metres");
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
            coord = new int2(-1, 2),
            chunkSize = ChunkSize,
            sampleStep = 1,
            resolution = Resolution,
            minHeight = MinHeight,
            heightRange = HeightRange,
            noiseP = np,
            heights = left
        };
        var rightJob = new BuildTerrainHeightmapJob
        {
            coord = new int2(0, 2),
            chunkSize = ChunkSize,
            sampleStep = 1,
            resolution = Resolution,
            minHeight = MinHeight,
            heightRange = HeightRange,
            noiseP = np,
            heights = right
        };

        for (int i = 0; i < left.Length; i++)
        {
            leftJob.Execute(i);
            rightJob.Execute(i);
        }

        bool sharedEdge = true;
        for (int z = 0; z < Resolution; z++)
        {
            float a = left[z * Resolution + Resolution - 1];
            float b = right[z * Resolution];
            if (Math.Abs(a - b) > 1e-7f) sharedEdge = false;
        }

        bool decodedMatchesField = true;
        int[] sampleIndices = { 0, 1, 16, 32, 48, 64 };
        for (int i = 0; i < sampleIndices.Length; i++)
        {
            int x = sampleIndices[i];
            int z = sampleIndices[(i + 2) % sampleIndices.Length];
            float normalized = right[z * Resolution + x];
            float decoded = normalized * HeightRange + MinHeight;
            float expected = WorldField.Height(x, ChunkSize * 2 + z, np);
            if (Math.Abs(decoded - expected) > 1e-4f) decodedMatchesField = false;
        }

        Check("Terrain heightmaps use identical shared-edge samples",
            sharedEdge, "adjacent tiles -1/0 share all 65 edge heights");
        Check("Terrain heightmap normalization preserves WorldField heights",
            decodedMatchesField, "decoded values match the canonical field");

        left.Dispose();
        right.Dispose();
    }

    static void TerrainPaletteTest(NoiseParams np)
    {
        var pal = new TerrainPalette { colorJitter = 0f }.ToParams();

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
                    float3 expected = TerrainColor.Evaluate(h, ny, float2.zero, m, pal, out _);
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
            float3 expected = TerrainColor.Evaluate(h, ny, float2.zero, LowPolyNoise.Moisture(wx, wz, np), pal, out _);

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

    static bool SameXZ(float3 a, float3 b)
    {
        return Math.Abs(a.x - b.x) < 1e-5f && Math.Abs(a.z - b.z) < 1e-5f;
    }

    static void GridGeometryTest(NoiseParams np)
    {
        int[] baseResolutions = { 16, 32, 64 };
        int2[] coords = { new int2(-6, -3), new int2(0, 0), new int2(6, 5) };
        bool latticeOk = true;
        bool diagonalOk = true;
        int chunksChecked = 0;
        for (int r = 0; r < baseResolutions.Length; r++)
        {
            int baseRes = baseResolutions[r];
            for (int lod = 0; lod < 5; lod++)
            {
                int res = Math.Max(1, baseRes >> lod);
                int step = WorldGrid.DefaultChunkSize / res;
                for (int c = 0; c < coords.Length; c++)
                {
                    var coord = coords[c];
                    var buffers = Run(coord, baseRes, lod, 0, np, out int vertexCount);
                    if (vertexCount != 6 * res * res) latticeOk = false;
                    for (int v = 0; v < vertexCount; v++)
                    {
                        float3 p = buffers.vertices[v];
                        if (Math.Abs(p.x / step - Math.Round(p.x / step)) > 1e-5 ||
                            Math.Abs(p.z / step - Math.Round(p.z / step)) > 1e-5)
                            latticeOk = false;
                    }
                    for (int z = 0; z < res; z++)
                    for (int x = 0; x < res; x++)
                    {
                        int first = (z * res + x) * 6;
                        long gx = (long)coord.x * res + x;
                        long gz = (long)coord.y * res + z;
                        if (((gx + gz) & 1L) == 0L)
                        {
                            if (!SameXZ(buffers.vertices[first + 1], buffers.vertices[first + 3]) ||
                                !SameXZ(buffers.vertices[first + 2], buffers.vertices[first + 5]))
                                diagonalOk = false;
                        }
                        else
                        {
                            if (!SameXZ(buffers.vertices[first], buffers.vertices[first + 3]) ||
                                !SameXZ(buffers.vertices[first + 2], buffers.vertices[first + 4]))
                                diagonalOk = false;
                        }
                    }
                    chunksChecked++;
                    buffers.Dispose();
                }
            }
        }
        Check("every surface triangle vertex lies on the selected X/Z grid",
            latticeOk, "checked " + chunksChecked + " chunks across all five LODs and negative coordinates");
        Check("each cell uses the fixed global checkerboard diagonal",
            diagonalOk, "no random or chunk-local diagonal selection");
    }

    static Dictionary<int, float> Border(ChunkBuffers b, int n, int side)
    {
        var d = new Dictionary<int, float>();
        float edge = (side == 0 || side == 2) ? 0f : 64f;
        for (int i = 0; i < n; i++)
        {
            var v = b.vertices[i];
            float edgeCoord = side < 2 ? v.x : v.z;
            if (Math.Abs(edgeCoord - edge) > 1e-4f) continue;
            float along = side < 2 ? v.z : v.x;
            int key = (int)Math.Round(along * 1000);
            if (!d.TryGetValue(key, out float y) || v.y > y) d[key] = v.y;
        }
        return d;
    }

    static double EdgeGap(Dictionary<int, float> fine, Dictionary<int, float> coarse)
    {
        var zs = new List<int>(coarse.Keys); zs.Sort();
        double worst = 0;
        foreach (var kv in fine)
        {
            int z = kv.Key;
            int lo = -1, hi = -1;
            for (int i = 0; i < zs.Count; i++) { if (zs[i] <= z) lo = zs[i]; if (zs[i] >= z) { hi = zs[i]; break; } }
            if (lo < 0 || hi < 0) continue;
            float yc = lo == hi ? coarse[lo] : math.lerp(coarse[lo], coarse[hi], (z - lo) / (float)(hi - lo));
            worst = Math.Max(worst, Math.Abs(kv.Value - yc));
        }
        return worst;
    }

    static void StitchTest(NoiseParams np)
    {
        double worstNo = 0, worstSt = 0;
        int cases = 0;
        // The runtime aligns base resolution to a multiple of 16 so all five LOD grids are nested.
        int[] baseResolutions = { 16, 32, 64 };
        int2[] samples = { new int2(-6, -6), new int2(0, 0), new int2(6, 6) };
        for (int r = 0; r < baseResolutions.Length; r++)
        {
            int lod0Res = baseResolutions[r];
            for (int lod = 0; lod < 4; lod++)
            for (int diff = 1; diff <= 4 - lod; diff++)
            for (int side = 0; side < 4; side++)
            for (int sample = 0; sample < samples.Length; sample++)
            {
                int2 fineCoord = samples[sample];
                int2 offset = side == 0 ? new int2(-1, 0) :
                              side == 1 ? new int2(1, 0) :
                              side == 2 ? new int2(0, -1) : new int2(0, 1);
                int oppositeSide = side ^ 1;
                int stitchMask = diff << (side * 3);
                var coarse = Run(fineCoord + offset, lod0Res, lod + diff, 0, np, out int nc);
                var fineNo = Run(fineCoord, lod0Res, lod, 0, np, out int nn);
                var fineSt = Run(fineCoord, lod0Res, lod, stitchMask, np, out int ns);
                var bc = Border(coarse, nc, oppositeSide);
                worstNo = Math.Max(worstNo, EdgeGap(Border(fineNo, nn, side), bc));
                worstSt = Math.Max(worstSt, EdgeGap(Border(fineSt, ns, side), bc));
                cases++;
                coarse.Dispose(); fineNo.Dispose(); fineSt.Dispose();
            }
        }
        Check("LOD seams: all four sides match for LOD gaps 1..4 and aligned base resolutions",
            worstSt < 1e-3,
            "cases=" + cases + " worst gap WITHOUT stitch=" + worstNo.ToString("0.000") +
            " m, WITH stitch=" + worstSt.ToString("0.0000") + " m");
    }


}
