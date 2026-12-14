using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    public sealed class VolBuffers
    {
        public const int Cap = 48000;
        public NativeArray<float3> vertices, normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<int> count;

        public VolBuffers()
        {
            const Allocator A = Allocator.Persistent;
            const NativeArrayOptions U = NativeArrayOptions.UninitializedMemory;
            vertices = new NativeArray<float3>(Cap, A, U);
            normals = new NativeArray<float3>(Cap, A, U);
            colors = new NativeArray<Color32>(Cap, A, U);
            uvs = new NativeArray<float2>(Cap, A, U);
            indices = new NativeArray<ushort>(Cap, A, U);
            count = new NativeArray<int>(1, A);
        }

        public void Dispose()
        {
            if (vertices.IsCreated) vertices.Dispose();
            if (normals.IsCreated) normals.Dispose();
            if (colors.IsCreated) colors.Dispose();
            if (uvs.IsCreated) uvs.Dispose();
            if (indices.IsCreated) indices.Dispose();
            if (count.IsCreated) count.Dispose();
        }
    }

    /// <summary>
    /// Объёмный кусок мира 32×32×32 м (ячейки 1 м): Surface Nets по полю плотности. Даёт поверхность, пещеры,
    /// стенки раскопок. Ячейки считаются с отступом в 1 м, поэтому соседние куски стыкуются без щелей.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct BuildVolumeJob : IJob
    {
        public const int N = 32;
        public const int P = N + 2;     // отсчётов плотности по оси
        public const int C = P - 1;     // ячеек по оси

        public int3 chunk;
        public float yMin;
        public NoiseParams noiseP;
        public PaletteParams pal;
        public CaveParams caveP;
        public OreParams oreP;
        public bool hasEdit;
        [ReadOnly] public NativeArray<float> edit;

        public NativeArray<float3> vertices;
        public NativeArray<float3> normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<int> count;

        int vi;
        float3 origin;

        static int DI(int x, int y, int z) { return x + P * (y + P * z); }
        static int CI(int x, int y, int z) { return x + C * (y + C * z); }

        public void Execute()
        {
            origin = new float3(chunk.x * N, yMin + chunk.y * N, chunk.z * N);
            vi = 0;

            var dens = new NativeArray<float>(P * P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var colH = new NativeArray<float>(P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int z = 0; z < P; z++)
                for (int x = 0; x < P; x++)
                    colH[z * P + x] = LowPolyNoise.Height(origin.x + x - 1, origin.z + z - 1, noiseP);

            bool anySolid = false, anyAir = false;
            for (int z = 0; z < P; z++)
            {
                for (int y = 0; y < P; y++)
                {
                    for (int x = 0; x < P; x++)
                    {
                        int idx = DI(x, y, z);
                        float3 wp = origin + new float3(x - 1, y - 1, z - 1);
                        float d = VoxelField.Density(wp, colH[z * P + x], noiseP, caveP);
                        if (hasEdit) d += edit[idx];
                        dens[idx] = d;
                        if (d > 0f) anySolid = true; else anyAir = true;
                    }
                }
            }

            if (!(anySolid && anyAir))
            {
                count[0] = 0;
                dens.Dispose(); colH.Dispose();
                return;
            }

            // вершина в каждой ячейке, где поверхность пересекает рёбра
            var cellPos = new NativeArray<float3>(C * C * C, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int cz = 0; cz < C; cz++)
            {
                for (int cy = 0; cy < C; cy++)
                {
                    for (int cx = 0; cx < C; cx++)
                    {
                        int solid = 0;
                        for (int i = 0; i < 8; i++)
                            if (dens[DI(cx + (i & 1), cy + ((i >> 1) & 1), cz + ((i >> 2) & 1))] > 0f) solid++;
                        if (solid == 0 || solid == 8) continue;

                        float3 sum = float3.zero;
                        int cnt = 0;
                        for (int a = 0; a < 3; a++)
                        {
                            for (int i = 0; i < 8; i++)
                            {
                                if ((i & (1 << a)) != 0) continue;
                                int j = i | (1 << a);
                                float3 ci = new float3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
                                float3 cj = new float3(j & 1, (j >> 1) & 1, (j >> 2) & 1);
                                float di = dens[DI(cx + (int)ci.x, cy + (int)ci.y, cz + (int)ci.z)];
                                float dj = dens[DI(cx + (int)cj.x, cy + (int)cj.y, cz + (int)cj.z)];
                                if ((di > 0f) != (dj > 0f))
                                {
                                    float t = di / (di - dj);
                                    sum += ci + t * (cj - ci);
                                    cnt++;
                                }
                            }
                        }
                        cellPos[CI(cx, cy, cz)] = new float3(cx - 1, cy - 1, cz - 1) + sum / math.max(1, cnt);
                    }
                }
            }

            // по одному квадрату на каждое ребро со сменой знака (ребро принадлежит куску, где лежит его начало)
            for (int z = 1; z <= N; z++)
            {
                for (int y = 1; y <= N; y++)
                {
                    for (int x = 1; x <= N; x++)
                    {
                        bool s0 = dens[DI(x, y, z)] > 0f;
                        if ((dens[DI(x + 1, y, z)] > 0f) != s0)
                            Quad(cellPos[CI(x, y - 1, z - 1)], cellPos[CI(x, y, z - 1)], cellPos[CI(x, y, z)], cellPos[CI(x, y - 1, z)], s0);
                        if ((dens[DI(x, y + 1, z)] > 0f) != s0)
                            Quad(cellPos[CI(x - 1, y, z - 1)], cellPos[CI(x - 1, y, z)], cellPos[CI(x, y, z)], cellPos[CI(x, y, z - 1)], s0);
                        if ((dens[DI(x, y, z + 1)] > 0f) != s0)
                            Quad(cellPos[CI(x - 1, y - 1, z)], cellPos[CI(x, y - 1, z)], cellPos[CI(x, y, z)], cellPos[CI(x - 1, y, z)], s0);
                    }
                }
            }

            count[0] = vi;
            dens.Dispose(); colH.Dispose(); cellPos.Dispose();
        }

        void Quad(float3 a, float3 b, float3 c, float3 d, bool solidAtStart)
        {
            if (solidAtStart)
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }
            else
            {
                Tri(a, c, b);
                Tri(a, d, c);
            }
        }

        void Tri(float3 a, float3 b, float3 c)
        {
            if (vi + 3 > vertices.Length) return;

            float3 n = math.normalizesafe(math.cross(b - a, c - a), new float3(0f, 1f, 0f));
            float3 w = origin + (a + b + c) / 3f;
            float surfH = LowPolyNoise.HeightAndRiver(w.x, w.z, noiseP, out float s, out float rm);
            float moist = LowPolyNoise.Moisture(w.x, w.z, noiseP);
            float3 rgb = VoxelField.Shade(w, n, surfH, rm, moist, pal, noiseP, oreP, out float mat, out float dark);

            Color32 col = new Color32((byte)(rgb.x * 255f + 0.5f), (byte)(rgb.y * 255f + 0.5f), (byte)(rgb.z * 255f + 0.5f), 255);
            float2 uv = new float2(mat, dark);

            vertices[vi] = a; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = b; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = c; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
        }
    }
}
