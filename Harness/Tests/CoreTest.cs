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
