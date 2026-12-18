using System;
using System.Diagnostics;
using Unity.Mathematics;
using LowPolyLand;

public static class Program
{
    public static void Main()
    {
        var shape = new TerrainNoise();
        var np = shape.ToParams(1337);
        var palette = new TerrainPalette().ToParams();

        foreach (var (name, cx, cz) in new[]
        {
            ("warmup", 0, 0),
            ("terrain", 0, 0),
            ("terrain", 23, -10),
            ("terrain", 23, -10)
        })
        {
            const int chunkSize = WorldGrid.DefaultChunkSize;
            var buffers = new ChunkBuffers(6 * 64 * 64);
            try
            {
                var stopwatch = Stopwatch.StartNew();
                for (int iteration = 0; iteration < 10; iteration++)
                {
                    new BuildChunkJob
                    {
                        coord = new int2(cx, cz),
                        chunkSize = chunkSize,
                        sampleStep = WorldGrid.CellSize,
                        res = 64,
                        stitch = 0,
                        noiseP = np,
                        pal = palette,
                        vertices = buffers.vertices,
                        normals = buffers.normals,
                        colors = buffers.colors,
                        uvs = buffers.uvs,
                        indices = buffers.indices,
                        minMax = buffers.minMax,
                        counts = buffers.counts
                    }.Execute();
                }

                double averageMs = stopwatch.Elapsed.TotalMilliseconds / 10;
                Console.WriteLine(
                    "SURFACE  " + name +
                    ": terrain chunk job " + averageMs.ToString("0.0") + " ms");
            }
            finally
            {
                buffers.Dispose();
            }
        }
    }
}