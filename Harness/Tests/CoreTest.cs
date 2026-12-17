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
        Check("Underground footprint matches surface chunk", BuildVolumeJob.SizeX == 64 && BuildVolumeJob.SizeZ == 64,
            "footprint=" + BuildVolumeJob.SizeX + "x" + BuildVolumeJob.SizeZ + " m");
        Check("Underground keeps 32m vertical slices", BuildVolumeJob.SizeY == 32,
            "vertical slice=" + BuildVolumeJob.SizeY + " m");
        Check("Volume sample dimensions are non-cubic", BuildVolumeJob.EditSampleCount == 66 * 34 * 66,
            "samples=" + BuildVolumeJob.EditSampleCount);
    }

    static ChunkBuffers Run(int2 coord, int res, int stitch, in NoiseParams np, out int vcount)
    {
        const float C = 64f;
        var pal = new TerrainPalette().ToParams();
        var buf = new ChunkBuffers(6 * 64 * 64 + 24 * 64);
        var job = new BuildChunkJob
        {
            coord = coord, chunkSize = C, res = res, skirt = Math.Max(1.2f, C / res * 1.6f), stitch = stitch, noiseP = np, pal = pal,
            vertices = buf.vertices, normals = buf.normals, colors = buf.colors, uvs = buf.uvs, indices = buf.indices, minMax = buf.minMax, counts = buf.counts
        };
        job.Execute();
        vcount = buf.counts[0];
        return buf;
    }

    static Dictionary<int, float> Border(ChunkBuffers b, int n, bool plusX)
    {
        var d = new Dictionary<int, float>();
        float edge = plusX ? 64f : 0f;
        for (int i = 0; i < n; i++)
        {
            var v = b.vertices[i];
            if (Math.Abs(v.x - edge) > 1e-4f) continue;
            int z = (int)Math.Round(v.z * 1000);
            if (!d.TryGetValue(z, out float y) || v.y > y) d[z] = v.y;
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
        for (int cz = -12; cz <= 12; cz += 3)
        for (int cx = -12; cx <= 12; cx += 3)
        {
            var coarse = Run(new int2(cx + 1, cz), 32, 0, np, out int nc);
            var fineNo = Run(new int2(cx, cz), 64, 0, np, out int nn);
            var fineSt = Run(new int2(cx, cz), 64, 1 << 2, np, out int ns);   // +x сосед на 1 уровень грубее
            var bc = Border(coarse, nc, false);
            worstNo = Math.Max(worstNo, EdgeGap(Border(fineNo, nn, true), bc));
            worstSt = Math.Max(worstSt, EdgeGap(Border(fineSt, ns, true), bc));
            cases++;
            coarse.Dispose(); fineNo.Dispose(); fineSt.Dispose();
        }
        Check("LOD seam: fine chunk border lies on coarse neighbour edge", worstSt < 1e-3, "cases=" + cases + " worst gap WITHOUT stitch=" + worstNo.ToString("0.000") + " m, WITH stitch=" + worstSt.ToString("0.0000") + " m");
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
                    float wx = columnCoord.x * BuildVolumeJob.SizeX + x - 1f;
                    float wz = columnCoord.z * BuildVolumeJob.SizeZ + z - 1f;
                    int index = x + BuildVolumeJob.PX * z;
                    columnHeights[index] = WorldField.Height(wx, wz, np);
                    columnMoisture[index] = LowPolyNoise.Moisture(wx, wz, np);
                }
            }

            for (int cy = 0; cy < 8; cy++)
            {
                var coord = new int3(bx, cy, bz);
                int snap = (bx == 0 ? 2 : 1) | 4 | 8;
                var job = new BuildVolumeJob
                {
                    chunk = coord, yMin = yMin, pal = pal, hasEdit = false,
                    edit = edit,
                    columnHeights = columnHeights,
                    columnMoisture = columnMoisture,
                    snapMask = snap, skirtMask = 0, skirtLen = 1.6f,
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
                            bool nearPlane = Math.Abs(ctr.x - 64f) < 3f;
                            if (nearPlane) maxNear = Math.Max(maxNear, dy);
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

        // открытые рёбра: направленное ребро без парного обратного. Допустимы только на внешней рамке области.
        int interiorOpen = 0, rimOpen = 0; float3 sample = default;
        foreach (var kv in edgeCount)
        {
            var rev = new EdgeKey { a = kv.Key.b, b = kv.Key.a };
            if (edgeCount.ContainsKey(rev)) continue;
            var (p, q) = edgePos[kv.Key];
            bool OnPlane(float v, float plane) => Math.Abs(v - plane) < 2e-3f;
            bool rim = (OnPlane(p.x, 0) && OnPlane(q.x, 0)) || (OnPlane(p.x, 128) && OnPlane(q.x, 128)) ||
                       (OnPlane(p.z, 0) && OnPlane(q.z, 0)) || (OnPlane(p.z, 64) && OnPlane(q.z, 64));
            if (rim) rimOpen++; else { interiorOpen++; sample = p; if (interiorOpen <= 6) Console.WriteLine("   open edge (" + p.x.ToString("0.0000") + "," + p.y.ToString("0.0000") + "," + p.z.ToString("0.0000") + ") -> (" + q.x.ToString("0.0000") + "," + q.y.ToString("0.0000") + "," + q.z.ToString("0.0000") + ") count=" + kv.Value); }
        }
        Check("underground blocks are watertight inside the region (incl. chunk-boundary snap at x=64)", interiorOpen == 0,
              "triangles=" + tris + " open edges inside=" + interiorOpen + " (sample " + sample.x.ToString("0.00") + "," + sample.y.ToString("0.00") + "," + sample.z.ToString("0.00") + "), on outer rim=" + rimOpen);
        Check("underground mesh ends exactly on chunk-boundary planes", Math.Abs(minX - 0f) < 1e-3f && Math.Abs(maxX - 128f) < 1e-3f && Math.Abs(minZ - 0f) < 1e-3f && Math.Abs(maxZ - 64f) < 1e-3f,
              "x " + minX.ToString("0.000") + ".." + maxX.ToString("0.000") + "  z " + minZ.ToString("0.000") + ".." + maxZ.ToString("0.000"));
        Check("underground surface matches the heightfield", maxDy < 0.75, "near snap plane max=" + maxNear.ToString("0.000") + " far max=" + maxFar.ToString("0.000") + "; mean |dy|=" + (sumDy / Math.Max(1, nDy)).ToString("0.000") + " m, max=" + maxDy.ToString("0.000") + " m, tris=" + nDy);
    }

    static Dictionary<EdgeKey, (float3, float3)> edgePos = new Dictionary<EdgeKey, (float3, float3)>();
    static void Add(Dictionary<EdgeKey, int> d, float3 p, float3 q)
    {
        var k = new EdgeKey { a = Q(p), b = Q(q) };
        d.TryGetValue(k, out int c); d[k] = c + 1;
        edgePos[k] = (p, q);
    }
}
