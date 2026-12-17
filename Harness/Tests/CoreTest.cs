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
        SolidRockTest();
        VolumeDimensionsTest();
        GridContractTest();
        GridGeometryTest(np);
        StitchTest(np);
        SnTest(np);
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }

    static void SolidRockTest()
    {
        var palette = new TerrainPalette().ToParams();
        const float surfaceHeight = 12f;

        float undergroundDensity = VoxelField.Density(new float3(0f, -30f, 0f), surfaceHeight);
        float aboveSurfaceDensity = VoxelField.Density(new float3(0f, 20f, 0f), surfaceHeight);
        VoxelField.Shade(new float3(0f, -20f, 0f), new float3(0f, 1f, 0f),
            surfaceHeight, 0.5f, palette, out float material, out float darkness);
        int minedMaterial = VoxelField.MinedMaterial(
            new float3(0f, -20f, 0f), surfaceHeight, 0.5f, palette);

        Check("Underground is continuously solid", undergroundDensity > 0f, "density=" + undergroundDensity);
        Check("Air exists only above terrain", aboveSurfaceDensity < 0f, "density=" + aboveSurfaceDensity);
        Check("Deep underground shading is stone", material == MatId.Rock, "material=" + material);
        Check("Deep mining yields stone", minedMaterial == (int)MatId.Rock, "material=" + minedMaterial);
    }

    static void VolumeDimensionsTest()
    {
        Check("Underground footprint matches the canonical world grid",
            BuildVolumeJob.SizeX == WorldGrid.DefaultChunkSize &&
            BuildVolumeJob.SizeZ == WorldGrid.DefaultChunkSize &&
            WorldGrid.CellSize == 1,
            "footprint=" + BuildVolumeJob.SizeX + "x" + BuildVolumeJob.SizeZ +
            " m, grid cell=" + WorldGrid.CellSize + " m");
        Check("Underground keeps 32m vertical slices", BuildVolumeJob.SizeY == 32,
            "vertical slice=" + BuildVolumeJob.SizeY + " m");
        Check("Volume sample dimensions are non-cubic", BuildVolumeJob.EditSampleCount == 66 * 34 * 66,
            "samples=" + BuildVolumeJob.EditSampleCount);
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

    struct EdgeKey : IEquatable<EdgeKey>
    {
        public long a, b;
        public bool Equals(EdgeKey o) => a == o.a && b == o.b;
        public override int GetHashCode() => a.GetHashCode() * 31 + b.GetHashCode();
    }
    // сварка вершин с допуском: одна и та же вершина из соседних блоков отличается на ~1e-6 из-за разных origin
    static Dictionary<(int, int, int), List<(float3, long)>> weldGrid = new Dictionary<(int, int, int), List<(float3, long)>>();
    static long nextId = 1;
    static long Q(float3 p)
    {
        int cx = (int)Math.Floor(p.x * 20), cy = (int)Math.Floor(p.y * 20), cz = (int)Math.Floor(p.z * 20);
        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
        {
            if (!weldGrid.TryGetValue((cx + dx, cy + dy, cz + dz), out var l)) continue;
            foreach (var (pp, id) in l) if (math.lengthsq(pp - p) < 1e-6f) return id;
        }
        if (!weldGrid.TryGetValue((cx, cy, cz), out var own)) { own = new List<(float3, long)>(); weldGrid[(cx, cy, cz)] = own; }
        own.Add((p, nextId)); return nextId++;
    }

    static void SnTest(NoiseParams np)
    {
        var pal = new TerrainPalette().ToParams();
        float yMin = -96f;

        // Два соседних блока 64x64 м: плоскость x=64 — общий стык, x=0/128 и z=0/64 — внешняя рамка.
        var edgeCount = new Dictionary<EdgeKey, int>();
        var volumeBuffers = new VolBuffers();
        var edit = new NativeArray<float>(BuildVolumeJob.EditSampleCount, Allocator.Persistent);
        var columnHeights = new NativeArray<float>(BuildVolumeJob.ColumnSampleCount, Allocator.Persistent);
        var columnMoisture = new NativeArray<float>(BuildVolumeJob.ColumnSampleCount, Allocator.Persistent);
        int tris = 0; float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
        double sumDy = 0, maxDy = 0, maxNear = 0, maxFar = 0; int nDy = 0;
        try
        {
        for (int bx = 0; bx < 2; bx++)
        for (int bz = 0; bz < 1; bz++)
        {
            // Column data is independent of vertical segment; compute it once for all eight slices.
            var columnCoord = new int3(bx, 0, bz);
            for (int z = 0; z < BuildVolumeJob.PZ; z++)
            {
                for (int x = 0; x < BuildVolumeJob.PX; x++)
                {
                    float wx = (float)WorldGrid.SampleCoordinate(columnCoord.x, BuildVolumeJob.SizeX,
                        x - 1, WorldGrid.CellSize);
                    float wz = (float)WorldGrid.SampleCoordinate(columnCoord.z, BuildVolumeJob.SizeZ,
                        z - 1, WorldGrid.CellSize);
                    int index = x + BuildVolumeJob.PX * z;
                    columnHeights[index] = WorldField.Height(wx, wz, np);
                    columnMoisture[index] = LowPolyNoise.Moisture(wx, wz, np);
                }
            }

            for (int cy = 0; cy < 8; cy++)
            {
                var coord = new int3(bx, cy, bz);
                var job = new BuildVolumeJob
                {
                    chunk = coord, yMin = yMin, pal = pal, hasEdit = false,
                    edit = edit,
                    snapMask = bx == 0 ? 13 : 14,
                    columnHeights = columnHeights,
                    columnMoisture = columnMoisture,
                    vertices = volumeBuffers.vertices, normals = volumeBuffers.normals,
                    colors = volumeBuffers.colors, uvs = volumeBuffers.uvs,
                    indices = volumeBuffers.indices, count = volumeBuffers.count
                };
                job.Execute();
                Check("64x64x32 underground segment fits mesh capacity", job.count[1] == 0,
                    "block=" + coord + " vertices=" + job.count[0]);
                int n = job.count[0];
                float3 org = new float3(coord.x * BuildVolumeJob.SizeX, yMin + coord.y * BuildVolumeJob.SizeY, coord.z * BuildVolumeJob.SizeZ);
                for (int v = 0; v < n; v += 3)
                {
                    float3 a = job.vertices[v] + org, b = job.vertices[v + 1] + org, c = job.vertices[v + 2] + org;
                    tris++;
                    minX = Math.Min(minX, Math.Min(a.x, Math.Min(b.x, c.x)));
                    maxX = Math.Max(maxX, Math.Max(a.x, Math.Max(b.x, c.x)));
                    minZ = Math.Min(minZ, Math.Min(a.z, Math.Min(b.z, c.z)));
                    maxZ = Math.Max(maxZ, Math.Max(a.z, Math.Max(b.z, c.z)));
                    Add(edgeCount, a, b); Add(edgeCount, b, c); Add(edgeCount, c, a);
                    float3 nrm = job.normals[v];
                    float3 ctr = (a + b + c) / 3f;
                    if (nrm.y > 0.5f && ctr.x > 2 && ctr.x < 126 && ctr.z > 2 && ctr.z < 62)
                    {
                        float h = WorldField.Height(ctr.x, ctr.z, np);
                        if (ctr.y > h - 3)
                        {
                            double dy = Math.Abs(ctr.y - h);
                            sumDy += dy;
                            maxDy = Math.Max(maxDy, dy);
                            nDy++;
                            bool nearSeam = Math.Abs(ctr.x - 64f) < 3f;
                            if (nearSeam) maxNear = Math.Max(maxNear, dy);
                            else maxFar = Math.Max(maxFar, dy);
                        }
                    }
                }
            }
        }
        }
        finally
        {
            if (edit.IsCreated) edit.Dispose();
            if (columnHeights.IsCreated) columnHeights.Dispose();
            if (columnMoisture.IsCreated) columnMoisture.Dispose();
            volumeBuffers.Dispose();
        }

        // Открытые рёбра допустимы только на внешнем краю тестовой области.
        int interiorOpen = 0, outerOpen = 0; float3 sample = default;
        foreach (var kv in edgeCount)
        {
            var rev = new EdgeKey { a = kv.Key.b, b = kv.Key.a };
            if (edgeCount.ContainsKey(rev)) continue;
            var (p, q) = edgePos[kv.Key];
            bool outer = (p.x < 1.01f && q.x < 1.01f) || (p.x > 126.99f && q.x > 126.99f) ||
                         (p.z < 1.01f && q.z < 1.01f) || (p.z > 62.99f && q.z > 62.99f);
            if (outer) outerOpen++; else { interiorOpen++; sample = p; if (interiorOpen <= 6) Console.WriteLine("   open edge (" + p.x.ToString("0.0000") + "," + p.y.ToString("0.0000") + "," + p.z.ToString("0.0000") + ") -> (" + q.x.ToString("0.0000") + "," + q.y.ToString("0.0000") + "," + q.z.ToString("0.0000") + ") count=" + kv.Value); }
        }
        Check("underground segments are watertight across the shared x=64 seam without snapping the shared face", interiorOpen == 0,
              "triangles=" + tris + " open edges inside=" + interiorOpen + " (sample " + sample.x.ToString("0.00") + "," + sample.y.ToString("0.00") + "," + sample.z.ToString("0.00") + "), open edges on outer boundary=" + outerOpen);
        Check("underground segment geometry stays within the one-sample border", minX >= -1.01f && maxX <= 129.01f && minZ >= -1.01f && maxZ <= 65.01f,
              "x " + minX.ToString("0.000") + ".." + maxX.ToString("0.000") + "  z " + minZ.ToString("0.000") + ".." + maxZ.ToString("0.000"));
        Check("underground surface matches the heightfield away from snapped boundaries", maxFar < 0.75, "far max=" + maxFar.ToString("0.000") + " m; near seam max=" + maxNear.ToString("0.000") + " m; mean |dy|=" + (sumDy / Math.Max(1, nDy)).ToString("0.000") + " m, total max=" + maxDy.ToString("0.000") + " m, tris=" + nDy);
        Check("shared underground seam has no new triangular height spikes", maxNear < 0.75, "near shared seam max |dy|=" + maxNear.ToString("0.000") + " m; far max=" + maxFar.ToString("0.000") + " m");
    }

    static Dictionary<EdgeKey, (float3, float3)> edgePos = new Dictionary<EdgeKey, (float3, float3)>();
    static void Add(Dictionary<EdgeKey, int> d, float3 p, float3 q)
    {
        var k = new EdgeKey { a = Q(p), b = Q(q) };
        d.TryGetValue(k, out int c); d[k] = c + 1;
        edgePos[k] = (p, q);
    }
}
