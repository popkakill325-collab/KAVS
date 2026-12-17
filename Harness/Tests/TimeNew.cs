using System;
using System.Diagnostics;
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

        foreach (var (name, cx, cz) in new[]
        {
            ("warmup", 0, 0),
            ("terrain", 0, 0),
            ("terrain", 23, -10),
            ("terrain", 23, -10)
        })
        {
            const float chunkSize = 64f;
            var surfaceBuffers = new ChunkBuffers(6 * 64 * 64 + 24 * 64);
            var volumeBuffers = new VolBuffers();
            var edit = new NativeArray<float>(BuildVolumeJob.EditSampleCount, Allocator.Persistent);

            try
            {
                var sw = Stopwatch.StartNew();
                for (int r = 0; r < 10; r++)
                {
                    new BuildChunkJob
                    {
                        coord = new int2(cx, cz),
                        chunkSize = chunkSize,
                        res = 64,
                        skirt = 1.2f,
                        stitch = 0,
                        noiseP = np,
                        pal = pal,
                        vertices = surfaceBuffers.vertices,
                        normals = surfaceBuffers.normals,
                        colors = surfaceBuffers.colors,
                        uvs = surfaceBuffers.uvs,
                        indices = surfaceBuffers.indices,
                        minMax = surfaceBuffers.minMax,
                        counts = surfaceBuffers.counts
                    }.Execute();
                }

                double heightfieldMs = sw.Elapsed.TotalMilliseconds / 10;
                sw.Restart();

                int blocks = 0;
                for (int r = 0; r < 3; r++)
                {
                    for (int cy = 2; cy <= 4; cy++)
                    {
                        var job = new BuildVolumeJob
                        {
                            chunk = new int3(cx, cy, cz),
                            yMin = -96f,
                            pal = pal,
                            hasEdit = false,
                            edit = edit,
                            snapMask = 5,
                            skirtMask = 5,
                            skirtLen = 1.6f,
                            vertices = volumeBuffers.vertices,
                            normals = volumeBuffers.normals,
                            colors = volumeBuffers.colors,
                            uvs = volumeBuffers.uvs,
                            indices = volumeBuffers.indices,
                            count = volumeBuffers.count
                        };

                        job.Execute();
                        blocks++;
                    }
                }

                double volumeMs = sw.Elapsed.TotalMilliseconds / Math.Max(1, blocks);
                Console.WriteLine(
                    "NEW  " + name +
                    ": surface chunk job " + heightfieldMs.ToString("0.0") +
                    " ms, underground block job " + volumeMs.ToString("0.0") + " ms");
            }
            finally
            {
                if (edit.IsCreated) edit.Dispose();
                volumeBuffers.Dispose();
                surfaceBuffers.Dispose();
            }
        }
    }
}