using System;
using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using LowPolyLand;
public static class Program
{
    public static void Main()
    {
        var shape = new TerrainNoise(); var np = shape.ToParams(1337);
        var pal = new TerrainPalette().ToParams(); var caves = new CaveSettings().ToParams(np); var ore = OreParams.Make(np, 1f);
        var rn = new RiverNetwork(); rn.Configure(np); rn.Request(1499f, -594f, 1000f, true);
        foreach (var (name, cx, cz) in new[] { ("warmup", 0, 0), ("plain", 0, 0), ("river", 23, -10), ("river", 23, -10) })
        {
            const float C = 64f;
            var buf = new ChunkBuffers(6 * 64 * 64 + 24 * 64, 6 * 64 * 64);
            for (int w = 0; w < 3; w++) { var sg0 = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Persistent, out int sc0); }
            var sw = Stopwatch.StartNew();
            for (int r = 0; r < 10; r++)
            {
                var segs = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Persistent, out int sc);
                new BuildChunkJob { coord = new int2(cx, cz), chunkSize = C, res = 64, skirt = 1.2f, noiseP = np, pal = pal, vertices = buf.vertices, normals = buf.normals, colors = buf.colors, uvs = buf.uvs, indices = buf.indices, minMax = buf.minMax, counts = buf.counts, rVertices = buf.rVertices, rColors = buf.rColors, rIndices = buf.rIndices, segs = segs, segCount = sc }.Execute();
            }
            double hf = sw.Elapsed.TotalMilliseconds / 10;
            sw.Restart();
            int blocks = 0;
            for (int r = 0; r < 3; r++)
            for (int cy = 2; cy <= 4; cy++)
            {
                var coord = new int3(cx * 2, cy, cz * 2);
                var segs = rn.Gather(coord.x * 32 - 2, coord.z * 32 - 2, coord.x * 32 + 34, coord.z * 32 + 34, Allocator.Persistent, out int sc);
                var job = new BuildVolumeJob { chunk = coord, yMin = -96f, noiseP = np, pal = pal, caveP = caves, oreP = ore, hasEdit = false, edit = new NativeArray<float>(34 * 34 * 34, Allocator.Persistent), segs = segs, segCount = sc,
                    vertices = new NativeArray<float3>(48000, Allocator.Persistent), normals = new NativeArray<float3>(48000, Allocator.Persistent), colors = new NativeArray<UnityEngine.Color32>(48000, Allocator.Persistent), uvs = new NativeArray<float2>(48000, Allocator.Persistent), indices = new NativeArray<ushort>(48000, Allocator.Persistent), count = new NativeArray<int>(1, Allocator.Persistent) };
                job.Execute(); blocks++;
            }
            Console.WriteLine("ORIG " + name + ": surface chunk job " + hf.ToString("0.0") + " ms, underground block job " + (sw.Elapsed.TotalMilliseconds / blocks).ToString("0.0") + " ms");
        }
    }
}
