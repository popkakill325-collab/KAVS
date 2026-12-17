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
            const int chunkSize = WorldGrid.DefaultChunkSize;
            var surfaceBuffers = new ChunkBuffers(6 * 64 * 64);
            var volumeBuffers = new VolBuffers();
            var edit = new NativeArray<float>(BuildVolumeJob.EditSampleCount, Allocator.Persistent);
            var columnHeights = new NativeArray<float>(BuildVolumeJob.ColumnSampleCount, Allocator.Persistent);
            var columnMoisture = new NativeArray<float>(BuildVolumeJob.ColumnSampleCount, Allocator.Persistent);

            try
            {
                var sw = Stopwatch.StartNew();
                for (int r = 0; r < 10; r++)
                {
                    new BuildChunkJob
                    {
                        coord = new int2(cx, cz),
                        chunkSize = chunkSize,
                        sampleStep = WorldGrid.CellSize,
                        res = 64,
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

                for (int z = 0; z < BuildVolumeJob.PZ; z++)
                {
                    for (int x = 0; x < BuildVolumeJob.PX; x++)
                    {
                        float wx = (float)WorldGrid.SampleCoordinate(cx, BuildVolumeJob.SizeX,
                            x - 1, WorldGrid.CellSize);
                        float wz = (float)WorldGrid.SampleCoordinate(cz, BuildVolumeJob.SizeZ,
                            z - 1, WorldGrid.CellSize);
                        int index = x + BuildVolumeJob.PX * z;
                        columnHeights[index] = WorldField.Height(wx, wz, np);
                        columnMoisture[index] = LowPolyNoise.Moisture(wx, wz, np);
                    }
                }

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
                            columnHeights = columnHeights,
                            columnMoisture = columnMoisture,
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
                if (columnHeights.IsCreated) columnHeights.Dispose();
                if (columnMoisture.IsCreated) columnMoisture.Dispose();
                volumeBuffers.Dispose();
                surfaceBuffers.Dispose();
            }
        }
    }
}