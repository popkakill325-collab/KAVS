using System;
using Unity.Collections;
using Unity.Mathematics;
using LowPolyLand;

public static class Program
{
    public static void Main()
    {
        var shape = new TerrainNoise();
        var np = shape.ToParams(1337);
        var pal = new TerrainPalette().ToParams();
        var caves = new CaveSettings().ToParams(np);
        var ore = OreParams.Make(np, 1f);
        var rn = new RiverNetwork(); rn.Configure(np); rn.Request(0f, 0f, 1000f, true);

        int cxC = 0, czC = 0;
        float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
        double sumDy = 0, maxDy = 0; int nDy = 0;
        float yMin = InfiniteLowPolyTerrain.VolYMin;
        for (int cy = 0; cy < 8; cy++)
        for (int i = 0; i < 2; i++)
        for (int j = 0; j < 2; j++)
        {
            var coord = new int3(cxC * 2 + i, cy, czC * 2 + j);
            var segs = rn.Gather(coord.x * 32 - 2, coord.z * 32 - 2, coord.x * 32 + 34, coord.z * 32 + 34, Allocator.Persistent, out int sc);
            var job = new BuildVolumeJob
            {
                chunk = coord, yMin = yMin, noiseP = np, pal = pal, caveP = caves, oreP = ore, hasEdit = false,
                edit = new NativeArray<float>(34 * 34 * 34, Allocator.Persistent), segs = segs, segCount = sc,
                vertices = new NativeArray<float3>(48000, Allocator.Persistent), normals = new NativeArray<float3>(48000, Allocator.Persistent),
                colors = new NativeArray<UnityEngine.Color32>(48000, Allocator.Persistent), uvs = new NativeArray<float2>(48000, Allocator.Persistent),
                indices = new NativeArray<ushort>(48000, Allocator.Persistent), count = new NativeArray<int>(1, Allocator.Persistent)
            };
            job.Execute();
            int n = job.count[0];
            float3 org = new float3(coord.x * 32, yMin + coord.y * 32, coord.z * 32);
            for (int v = 0; v < n; v += 3)
            {
                float3 a = job.vertices[v] + org, b = job.vertices[v + 1] + org, c = job.vertices[v + 2] + org;
                float3 nrm = job.normals[v];
                for (int k = 0; k < 3; k++)
                {
                    float3 p = k == 0 ? a : (k == 1 ? b : c);
                    minX = Math.Min(minX, p.x); maxX = Math.Max(maxX, p.x); minZ = Math.Min(minZ, p.z); maxZ = Math.Max(maxZ, p.z);
                }
                float3 ctr = (a + b + c) / 3f;
                if (nrm.y > 0.5f && ctr.x > 1 && ctr.x < 63 && ctr.z > 1 && ctr.z < 63)
                {
                    float h = LowPolyNoise.HeightRivers(ctr.x, ctr.z, np, segs, sc);
                    double dy = Math.Abs(ctr.y - h);
                    if (ctr.y > h - 3) { sumDy += dy; maxDy = Math.Max(maxDy, dy); nDy++; }
                }
            }
        }
        Console.WriteLine("ORIG: SN mesh extent of chunk (0,0) [0..64]: x " + minX.ToString("0.00") + " .. " + maxX.ToString("0.00") + "   z " + minZ.ToString("0.00") + " .. " + maxZ.ToString("0.00"));
        Console.WriteLine("ORIG: gap to chunk edge: -x " + (minX - 0f).ToString("0.00") + " m, +x " + (64f - maxX).ToString("0.00") + " m, -z " + (minZ - 0f).ToString("0.00") + " m, +z " + (64f - maxZ).ToString("0.00") + " m (SN has no skirts there)");
        Console.WriteLine("ORIG: SN surface vs heightfield at same xz: mean |dy|=" + (sumDy / Math.Max(1, nDy)).ToString("0.000") + " m, max |dy|=" + maxDy.ToString("0.000") + " m over " + nDy + " triangles");
    }
}
