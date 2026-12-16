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
        foreach (float ws in new[] { 1f, 2.5f, 3f }) RiverWindowTest(ws);
        var shape = new TerrainNoise();
        var np = shape.ToParams(1337);
        var rn = new RiverNetwork(); rn.Configure(np); rn.Request(0f, 0f, 1000f, true);
        StitchTest(np, rn);
        SnTest(np, rn);
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }

    static void RiverWindowTest(float ws)
    {
        var shape = new TerrainNoise(); shape.riverWidthScale = ws;
        var np = shape.ToParams(1337);
        var rn = new RiverNetwork(); rn.Configure(np); rn.Request(0f, 0f, 1000f, true);
        const float C = 64f;
        var rnd = new Unity.Mathematics.Random(777);
        int cand = 0, bad = 0; double worst = 0;
        var big = rn.Gather(-26000, -26000, 26000, 26000, Allocator.Temp, out int nall);
        for (int i = 0; i < nall; i++)
        {
            var sg = big[i];
            if (math.max(sg.wa, sg.wb) < 30f && (i % 7) != 0) continue;
            for (int k = 0; k < 12; k++)
            {
                float2 mid = (sg.a + sg.b) * 0.5f;
                float x = mid.x + rnd.NextFloat(-120f, 120f), z = mid.y + rnd.NextFloat(-120f, 120f);
                int cx = (int)Math.Floor(x / C), cz = (int)Math.Floor(z / C);
                var sN = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Temp, out int n1);
                var sW = rn.Gather(x - 2500f, z - 2500f, x + 2500f, z + 2500f, Allocator.Temp, out int n2);
                cand++;
                double d = Math.Abs(WorldField.Height(x, z, np, sN, n1) - WorldField.Height(x, z, np, sW, n2));
                if (d > 1e-3) { bad++; worst = Math.Max(worst, d); }
            }
        }
        // дополнительно: порядок отрезков не влияет
        var segs = rn.Gather(0, 0, 64, 64, Allocator.Temp, out int ns);
        var rev = new NativeArray<RiverSeg>(Math.Max(1, ns), Allocator.Temp);
        for (int i = 0; i < ns; i++) rev[i] = segs[ns - 1 - i];
        double ord = 0;
        for (int k = 0; k < 300 && ns > 0; k++)
        {
            float x = rnd.NextFloat(-60, 120), z = rnd.NextFloat(-60, 120);
            ord = Math.Max(ord, Math.Abs(WorldField.Height(x, z, np, segs, ns) - WorldField.Height(x, z, np, rev, ns)));
        }
        Check("river carve independent of gather window (width x" + ws + ")", bad == 0, "points=" + cand + " window-dependent=" + bad + " worst=" + worst.ToString("0.000") + " m; maxInfluence=" + rn.MaxInfluence.ToString("0") + " m");
        Check("river carve independent of segment order (width x" + ws + ")", ord < 1e-4, "max diff=" + ord.ToString("0.00000"));
    }

    static ChunkBuffers Run(int2 coord, int res, int stitch, in NoiseParams np, RiverNetwork rn, out int vcount)
    {
        const float C = 64f;
        var pal = new TerrainPalette().ToParams();
        var buf = new ChunkBuffers(6 * 64 * 64 + 24 * 64);
        var segs = rn.Gather(coord.x * C, coord.y * C, (coord.x + 1) * C, (coord.y + 1) * C, Allocator.Persistent, out int sc);
        var job = new BuildChunkJob
        {
            coord = coord, chunkSize = C, res = res, skirt = Math.Max(1.2f, C / res * 1.6f), stitch = stitch, noiseP = np, pal = pal,
            vertices = buf.vertices, normals = buf.normals, colors = buf.colors, uvs = buf.uvs, indices = buf.indices, minMax = buf.minMax, counts = buf.counts,
            segs = segs, segCount = sc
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

    static void StitchTest(NoiseParams np, RiverNetwork rn)
    {
        double worstNo = 0, worstSt = 0;
        int cases = 0;
        for (int cz = -12; cz <= 12; cz += 3)
        for (int cx = -12; cx <= 12; cx += 3)
        {
            var coarse = Run(new int2(cx + 1, cz), 32, 0, np, rn, out int nc);
            var fineNo = Run(new int2(cx, cz), 64, 0, np, rn, out int nn);
            var fineSt = Run(new int2(cx, cz), 64, 1 << 2, np, rn, out int ns);   // +x сосед на 1 уровень грубее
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

    static void SnTest(NoiseParams np, RiverNetwork rn)
    {
        var pal = new TerrainPalette().ToParams();
        var caves = new CaveSettings().ToParams(np);
        var ore = OreParams.Make(np, 1f);
        float yMin = -96f;

        // область 2x1 чанка (блоки 4x? x2): чанки (0,0) и (1,0); плоскость x=64 — внутри области, x=0 и x=128 — края
        var edgeCount = new Dictionary<EdgeKey, int>();
        var verts = new List<(float3, float3, float3)>();
        int tris = 0; float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
        double sumDy = 0, maxDy = 0, maxNear = 0, maxFar = 0; int nDy = 0;
        for (int cy = 0; cy < 8; cy++)
        for (int bx = 0; bx < 4; bx++)
        for (int bz = 0; bz < 2; bz++)
        {
            var coord = new int3(bx, cy, bz);
            var segs = rn.Gather(coord.x * 32 - 2, coord.z * 32 - 2, coord.x * 32 + 34, coord.z * 32 + 34, Allocator.Persistent, out int sc);
            int snap = (bx % 2 == 0 ? 1 : 2) | (bz % 2 == 0 ? 4 : 8);
            var job = new BuildVolumeJob
            {
                chunk = coord, yMin = yMin, noiseP = np, pal = pal, caveP = caves, oreP = ore, hasEdit = false,
                edit = new NativeArray<float>(34 * 34 * 34, Allocator.Persistent), segs = segs, segCount = sc,
                snapMask = snap, skirtMask = 0, skirtLen = 1.6f,
                vertices = new NativeArray<float3>(VolBuffers.Cap, Allocator.Persistent), normals = new NativeArray<float3>(VolBuffers.Cap, Allocator.Persistent),
                colors = new NativeArray<UnityEngine.Color32>(VolBuffers.Cap, Allocator.Persistent), uvs = new NativeArray<float2>(VolBuffers.Cap, Allocator.Persistent),
                indices = new NativeArray<ushort>(VolBuffers.Cap, Allocator.Persistent), count = new NativeArray<int>(1, Allocator.Persistent)
            };
            job.Execute();
            int n = job.count[0];
            float3 org = new float3(coord.x * 32, yMin + coord.y * 32, coord.z * 32);
            for (int v = 0; v < n; v += 3)
            {
                float3 a = job.vertices[v] + org, b = job.vertices[v + 1] + org, c = job.vertices[v + 2] + org;
                tris++;
                foreach (var p in new[] { a, b, c }) { minX = Math.Min(minX, p.x); maxX = Math.Max(maxX, p.x); minZ = Math.Min(minZ, p.z); maxZ = Math.Max(maxZ, p.z); }
                Add(edgeCount, a, b); Add(edgeCount, b, c); Add(edgeCount, c, a);
                float3 nrm = job.normals[v];
                float3 ctr = (a + b + c) / 3f;
                if (nrm.y > 0.5f && ctr.x > 2 && ctr.x < 126 && ctr.z > 2 && ctr.z < 62)
                {
                    var sg = rn.Gather(ctr.x - 2, ctr.z - 2, ctr.x + 2, ctr.z + 2, Allocator.Temp, out int s2);
                    float h = WorldField.Height(ctr.x, ctr.z, np, sg, s2);
                    if (ctr.y > h - 3) { double dy = Math.Abs(ctr.y - h); sumDy += dy; maxDy = Math.Max(maxDy, dy); nDy++; float dpl = Math.Min(Math.Min(Math.Abs(ctr.x - 64f), Math.Abs(ctr.z - 32f)), 99f); bool nearPlane = Math.Abs(ctr.x - 64f) < 3f; if (nearPlane) maxNear = Math.Max(maxNear, dy); else maxFar = Math.Max(maxFar, dy); }
                    sg.Dispose();
                }
            }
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
