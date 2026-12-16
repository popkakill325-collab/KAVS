using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    public sealed class VolBuffers
    {
        public const int Cap = 65532;   // кратно 3 и влезает в ushort-индексы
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

    /// <summary>Сетки по колонкам блока (с отступом 1 м): высота поверхности, маска русла, влажность. Общие для плотности и раскраски.</summary>
    struct ColGrids
    {
        public NativeArray<float> h, r, m;
    }

    /// <summary>
    /// Объёмный кусок мира 32×32×32 м (ячейки 1 м): Surface Nets по полю плотности. Даёт поверхность, пещеры,
    /// стенки раскопок. Высота колонки берётся из WorldField — это та же поверхность, что у наземных чанков.
    ///
    /// Стыки. Ячейки считаются с отступом в 1 м, поэтому соседние куски совпадают вершина в вершину.
    /// Ячейки, лежащие на плоскости границы чанка (snapMask), прижимаются к ней: край подземного меша ложится
    /// ровно на линию стыка с наземным чанком. Там, где за плоскостью нет подземного меша (skirtMask), добавляется
    /// короткая юбка, чтобы между мешами не просвечивало небо.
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
        [ReadOnly, DeallocateOnJobCompletion] public NativeArray<RiverSeg> segs;
        public int segCount;
        /// <summary>Какие плоскости блока лежат на границе чанка: 1 = -x, 2 = +x, 4 = -z, 8 = +z.</summary>
        public int snapMask;
        /// <summary>Подмножество snapMask: за этой плоскостью нет подземного меша, нужна юбка.</summary>
        public int skirtMask;
        public float skirtLen;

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
            var g = new ColGrids
            {
                h = new NativeArray<float>(P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory),
                r = new NativeArray<float>(P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory),
                m = new NativeArray<float>(P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory)
            };
            for (int z = 0; z < P; z++)
            {
                for (int x = 0; x < P; x++)
                {
                    float wx = origin.x + x - 1, wz = origin.z + z - 1;
                    Column col = WorldField.Sample(wx, wz, noiseP, segs, segCount);
                    int k = z * P + x;
                    g.h[k] = col.height;
                    g.r[k] = col.river.mask;
                    g.m[k] = LowPolyNoise.Moisture(wx, wz, noiseP);
                }
            }

            bool anySolid = false, anyAir = false;
            for (int z = 0; z < P; z++)
            {
                for (int y = 0; y < P; y++)
                {
                    for (int x = 0; x < P; x++)
                    {
                        int idx = DI(x, y, z);
                        float3 wp = origin + new float3(x - 1, y - 1, z - 1);
                        float d = VoxelField.Density(wp, g.h[z * P + x], noiseP, caveP);
                        if (hasEdit) d += edit[idx];
                        dens[idx] = d;
                        if (d > 0f) anySolid = true; else anyAir = true;
                    }
                }
            }

            if (!(anySolid && anyAir))
            {
                count[0] = 0;
                dens.Dispose(); g.h.Dispose(); g.r.Dispose(); g.m.Dispose();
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
                        float3 v = new float3(cx - 1, cy - 1, cz - 1) + sum / math.max(1, cnt);

                        // ячейки, примыкающие к плоскости границы чанка (сверху по оси), садятся на неё.
                        // Сдвиг идёт вдоль касательной плоскости поверхности (по градиенту плотности), чтобы
                        // не получить ступеньку по высоте на склонах.
                        bool snapX = ((snapMask & 1) != 0 && cx == 0) || ((snapMask & 2) != 0 && cx == N);
                        bool snapZ = ((snapMask & 4) != 0 && cz == 0) || ((snapMask & 8) != 0 && cz == N);
                        if (snapX || snapZ)
                        {
                            float d000 = dens[DI(cx, cy, cz)], d100 = dens[DI(cx + 1, cy, cz)], d010 = dens[DI(cx, cy + 1, cz)], d110 = dens[DI(cx + 1, cy + 1, cz)];
                            float d001 = dens[DI(cx, cy, cz + 1)], d101 = dens[DI(cx + 1, cy, cz + 1)], d011 = dens[DI(cx, cy + 1, cz + 1)], d111 = dens[DI(cx + 1, cy + 1, cz + 1)];
                            float gx = ((d100 - d000) + (d110 - d010) + (d101 - d001) + (d111 - d011)) * 0.25f;
                            float gy = ((d010 - d000) + (d110 - d100) + (d011 - d001) + (d111 - d101)) * 0.25f;
                            float gz = ((d001 - d000) + (d101 - d100) + (d011 - d010) + (d111 - d110)) * 0.25f;
                            float dy = 0f;
                            if (snapX)
                            {
                                float target = cx == 0 ? 0f : N;
                                if (math.abs(gy) > 0.2f) dy += -gx * (target - v.x) / gy;
                                v.x = target;
                            }
                            if (snapZ)
                            {
                                float target = cz == 0 ? 0f : N;
                                if (math.abs(gy) > 0.2f) dy += -gz * (target - v.z) / gy;
                                v.z = target;
                            }
                            v.y += math.clamp(dy, -1.5f, 1.5f);
                        }
                        cellPos[CI(cx, cy, cz)] = v;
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
                        {
                            float3 a = cellPos[CI(x, y - 1, z - 1)], b = cellPos[CI(x, y, z - 1)];
                            float3 c = cellPos[CI(x, y, z)], d = cellPos[CI(x, y - 1, z)];
                            Quad(a, b, c, d, s0, g);
                            if (z == 1) Rim(a, b, 4, g);
                            if (z == N) Rim(d, c, 8, g);
                        }
                        if ((dens[DI(x, y + 1, z)] > 0f) != s0)
                        {
                            float3 a = cellPos[CI(x - 1, y, z - 1)], b = cellPos[CI(x - 1, y, z)];
                            float3 c = cellPos[CI(x, y, z)], d = cellPos[CI(x, y, z - 1)];
                            Quad(a, b, c, d, s0, g);
                            if (x == 1) Rim(a, b, 1, g);
                            if (x == N) Rim(d, c, 2, g);
                            if (z == 1) Rim(a, d, 4, g);
                            if (z == N) Rim(b, c, 8, g);
                        }
                        if ((dens[DI(x, y, z + 1)] > 0f) != s0)
                        {
                            float3 a = cellPos[CI(x - 1, y - 1, z)], b = cellPos[CI(x, y - 1, z)];
                            float3 c = cellPos[CI(x, y, z)], d = cellPos[CI(x - 1, y, z)];
                            Quad(a, b, c, d, s0, g);
                            if (x == 1) Rim(a, d, 1, g);
                            if (x == N) Rim(b, c, 2, g);
                        }
                    }
                }
            }

            count[0] = vi;
            dens.Dispose(); g.h.Dispose(); g.r.Dispose(); g.m.Dispose(); cellPos.Dispose();
        }

        static float Bilerp(NativeArray<float> grid, float lx, float lz)
        {
            float fx = math.clamp(lx + 1f, 0f, P - 1f), fz = math.clamp(lz + 1f, 0f, P - 1f);
            int ix = math.min((int)fx, P - 2), iz = math.min((int)fz, P - 2);
            float tx = fx - ix, tz = fz - iz;
            float a = math.lerp(grid[iz * P + ix], grid[iz * P + ix + 1], tx);
            float b = math.lerp(grid[(iz + 1) * P + ix], grid[(iz + 1) * P + ix + 1], tx);
            return math.lerp(a, b, tz);
        }

        void Quad(float3 a, float3 b, float3 c, float3 d, bool solidAtStart, in ColGrids g)
        {
            if (solidAtStart)
            {
                Tri(a, b, c, g);
                Tri(a, c, d, g);
            }
            else
            {
                Tri(a, c, b, g);
                Tri(a, d, c, g);
            }
        }

        void Tri(float3 a, float3 b, float3 c, in ColGrids g)
        {
            if (vi + 3 > vertices.Length) return;

            float3 n = math.normalizesafe(math.cross(b - a, c - a), new float3(0f, 1f, 0f));
            float3 l = (a + b + c) / 3f;
            float3 w = origin + l;
            // высота/маска/влажность колонки — из тех же сеток, по которым считалась плотность
            float surfH = Bilerp(g.h, l.x, l.z);
            float rm = Bilerp(g.r, l.x, l.z);
            float moist = Bilerp(g.m, l.x, l.z);
            float3 rgb = VoxelField.Shade(w, n, surfH, rm, moist, pal, noiseP, oreP, out float mat, out float dark);
            Emit(a, b, c, n, rgb, new float2(mat, dark));
        }

        void Emit(float3 a, float3 b, float3 c, float3 n, float3 rgb, float2 uv)
        {
            Color32 col = new Color32((byte)(rgb.x * 255f + 0.5f), (byte)(rgb.y * 255f + 0.5f), (byte)(rgb.z * 255f + 0.5f), 255);
            vertices[vi] = a; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = b; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = c; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
        }

        /// <summary>Юбка под ребром края подземного меша (оба конца лежат на плоскости границы чанка).</summary>
        void Rim(float3 p, float3 q, int side, in ColGrids g)
        {
            if ((skirtMask & side) == 0) return;
            if (vi + 6 > vertices.Length) return;

            float3 outward = side == 1 ? new float3(-1f, 0f, 0f) : (side == 2 ? new float3(1f, 0f, 0f) : (side == 4 ? new float3(0f, 0f, -1f) : new float3(0f, 0f, 1f)));
            float3 down = new float3(0f, skirtLen, 0f);
            float3 l = (p + q) * 0.5f;
            float surfH = Bilerp(g.h, l.x, l.z);
            float rm = Bilerp(g.r, l.x, l.z);
            float moist = Bilerp(g.m, l.x, l.z);
            float3 w = origin + l;
            float3 rgb = VoxelField.Shade(w, new float3(0f, 1f, 0f), surfH, rm, moist, pal, noiseP, oreP, out float mat, out float dark);
            float2 uv = new float2(mat, dark);
            float3 up = new float3(0f, 1f, 0f);

            SkirtTri(p, q, q - down, outward, up, rgb, uv);
            SkirtTri(p, q - down, p - down, outward, up, rgb, uv);
        }

        void SkirtTri(float3 a, float3 b, float3 c, float3 outward, float3 n, float3 rgb, float2 uv)
        {
            if (math.dot(math.cross(b - a, c - a), outward) < 0f) { float3 t = b; b = c; c = t; }
            Emit(a, b, c, n, rgb, uv);
        }
    }
}
