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
        foreach (var (name, cx, cz) in new[] { ("warmup", 0, 0), ("terrain", 0, 0), ("terrain", 23, -10), ("terrain", 23, -10) })
        {
            const float C = 64f;
            var buf = new ChunkBuffers(6 * 64 * 64 + 24 * 64);
            var sw = Stopwatch.StartNew();
            for (int r = 0; r < 10; r++)
            {
                new BuildChunkJob { coord = new int2(cx, cz), chunkSize = C, res = 64, skirt = 1.2f, stitch = 0, noiseP = np, pal = pal, vertices = buf.vertices, normals = buf.normals, colors = buf.colors, uvs = buf.uvs, indices = buf.indices, minMax = buf.minMax, counts = buf.counts }.Execute();
            }
            double hf = sw.Elapsed.TotalMilliseconds / 10;
            sw.Restart();
            int blocks = 0;
            for (int r = 0; r < 3; r++)
            for (int cy = 2; cy <= 4; cy++)
            {
                var coord = new int3(cx * 2, cy, cz * 2);
                var job = new BuildVolumeJob { chunk = coord, yMin = -96f, noiseP = np, pal = pal, caveP = caves, oreP = ore, hasEdit = false, edit = new NativeArray<float>(34 * 34 * 34, Allocator.Persistent), snapMask = 5, skirtMask = 5, skirtLen = 1.6f,
                    vertices = new NativeArray<float3>(65532, Allocator.Persistent), normals = new NativeArray<float3>(65532, Allocator.Persistent), colors = new NativeArray<UnityEngine.Color32>(65532, Allocator.Persistent), uvs = new NativeArray<float2>(65532, Allocator.Persistent), indices = new NativeArray<ushort>(65532, Allocator.Persistent), count = new NativeArray<int>(1, Allocator.Persistent) };
                job.Execute(); blocks++;
            }
            Console.WriteLine("NEW  " + name + ": surface chunk job " + hf.ToString("0.0") + " ms, underground block job " + (sw.Elapsed.TotalMilliseconds / blocks).ToString("0.0") + " ms");
        }
    }
}
