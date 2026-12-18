using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    public static class LPRand
    {
        public static float Next(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return (s & 0xFFFFFFu) / 16777216f;
        }
    }

    /// <summary>Буферы одного чанка рельефа. Размер рассчитан на самый подробный уровень детализации.</summary>
    public sealed class ChunkBuffers
    {
        public NativeArray<float3> vertices, normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<float2> minMax;
        public NativeArray<int> counts; // 0 = число вершин рельефа

        public ChunkBuffers(int terrainCap)
        {
            const Allocator A = Allocator.Persistent;
            const NativeArrayOptions U = NativeArrayOptions.UninitializedMemory;
            vertices = new NativeArray<float3>(terrainCap, A, U);
            normals = new NativeArray<float3>(terrainCap, A, U);
            colors = new NativeArray<Color32>(terrainCap, A, U);
            uvs = new NativeArray<float2>(terrainCap, A, U);
            indices = new NativeArray<ushort>(terrainCap, A, U);
            minMax = new NativeArray<float2>(1, A);
            counts = new NativeArray<int>(1, A);
        }

        public void Dispose()
        {
            if (vertices.IsCreated) vertices.Dispose();
            if (normals.IsCreated) normals.Dispose();
            if (colors.IsCreated) colors.Dispose();
            if (uvs.IsCreated) uvs.Dispose();
            if (indices.IsCreated) indices.Dispose();
            if (minMax.IsCreated) minMax.Dispose();
            if (counts.IsCreated) counts.Dispose();
        }
    }

    public sealed class PropBuffers
    {
        public readonly int capacity;
        public NativeArray<float3> vertices, normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<float3> info; // x = число вершин, y = min Y, z = max Y

        public PropBuffers(int cap)
        {
            capacity = cap;
            const Allocator A = Allocator.Persistent;
            const NativeArrayOptions U = NativeArrayOptions.UninitializedMemory;
            vertices = new NativeArray<float3>(cap, A, U);
            normals = new NativeArray<float3>(cap, A, U);
            colors = new NativeArray<Color32>(cap, A, U);
            uvs = new NativeArray<float2>(cap, A, U);
            indices = new NativeArray<ushort>(cap, A, U);
            info = new NativeArray<float3>(1, A);
        }

        public void Dispose()
        {
            if (vertices.IsCreated) vertices.Dispose();
            if (normals.IsCreated) normals.Dispose();
            if (colors.IsCreated) colors.Dispose();
            if (uvs.IsCreated) uvs.Dispose();
            if (indices.IsCreated) indices.Dispose();
            if (info.IsCreated) info.Dispose();
        }
    }

    /// <summary>
    /// Builds the normalized Unity Terrain heightmap from the same canonical world field.
    /// Adjacent tiles sample identical world coordinates along shared edges.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct BuildTerrainHeightmapJob : IJobParallelFor
    {
        public int2 coord;
        public int chunkSize;
        public int sampleStep;
        public int resolution;
        public float minHeight;
        public float heightRange;
        public NoiseParams noiseP;
        public NativeArray<float> heights;

        public void Execute(int index)
        {
            int x = index % resolution;
            int z = index / resolution;
            float wx = (float)WorldGrid.SampleCoordinate(coord.x, chunkSize, x, sampleStep);
            float wz = (float)WorldGrid.SampleCoordinate(coord.y, chunkSize, z, sampleStep);
            float height = WorldField.Height(wx, wz, noiseP);
            heights[index] = math.saturate((height - minHeight) / heightRange);
        }
    }

    /// <summary>
    /// Раскраска Unity Terrain: для каждого текселя alphamap считает веса восьми слоёв палитры
    /// (<see cref="TerrainColor.Weights"/>) по той же высоте, уклону и влажности, что и меш-рендерер.
    /// Центры текселей лежат внутри тайла, все значения берутся из общего мирового поля,
    /// поэтому цвет на стыках тайлов непрерывен.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct BuildTerrainAlphamapJob : IJobParallelFor
    {
        public int2 coord;
        public int chunkSize;
        public int resolution;
        public NoiseParams noiseP;
        public PaletteParams pal;
        /// <summary>Веса слоёв 0..3 (сухой дёрн, дёрн, лес, грунт).</summary>
        public NativeArray<float4> alpha0;
        /// <summary>Веса слоёв 4..7 (песок, дно, камень, снег).</summary>
        public NativeArray<float4> alpha1;

        public void Execute(int index)
        {
            int tx = index % resolution;
            int tz = index / resolution;
            float texel = (float)chunkSize / resolution;
            float wx = (float)WorldGrid.ChunkOrigin(coord.x, chunkSize) + (tx + 0.5f) * texel;
            float wz = (float)WorldGrid.ChunkOrigin(coord.y, chunkSize) + (tz + 0.5f) * texel;

            float h = WorldField.Height(wx, wz, noiseP);
            float gx = (WorldField.Height(wx + 1f, wz, noiseP) - WorldField.Height(wx - 1f, wz, noiseP)) * 0.5f;
            float gz = (WorldField.Height(wx, wz + 1f, noiseP) - WorldField.Height(wx, wz - 1f, noiseP)) * 0.5f;
            float ny = math.rsqrt(1f + gx * gx + gz * gz);
            float moisture = LowPolyNoise.Moisture(wx, wz, noiseP);

            PaletteBlend blend = TerrainColor.Blend(h, ny, moisture, pal);
            TerrainColor.Weights(blend, out float4 w0, out float4 w1);
            alpha0[index] = w0;
            alpha1[index] = w1;
        }
    }

    /// <summary>
    /// Один чанк рельефа: плоские треугольники (flat shading), без искусственных стенок по краям.
    /// Высота берётся из WorldField, поэтому любой LOD описывает ту же самую поверхность, что и подземные блоки.
    /// Швы между уровнями детализации закрывает сшивка: узлы на границе с более грубым соседом
    /// садятся на его рёбра линейной интерполяцией. Границы совпадают без добавления искусственной геометрии.
    /// Море строится отдельной поверхностью и не зависит от LOD суши.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct BuildChunkJob : IJob
    {
        public int2 coord;
        public int chunkSize;
        public int sampleStep;
        public int res;
        /// <summary>3 бита на сторону (-x, +x, -z, +z): на сколько уровней LOD сосед грубее этого чанка (0..4).</summary>
        public int stitch;
        public NoiseParams noiseP;
        public PaletteParams pal;

        public NativeArray<float3> vertices;
        public NativeArray<float3> normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<float2> minMax;
        public NativeArray<int> counts;

        int vi;

        public void Execute()
        {
            int stride = res + 1;
            float step = sampleStep;
            long originX = WorldGrid.ChunkOrigin(coord.x, chunkSize);
            long originZ = WorldGrid.ChunkOrigin(coord.y, chunkSize);
            float2 origin = new float2((float)originX, (float)originZ);

            var heights = new NativeArray<float>(stride * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var moist = new NativeArray<float>(stride * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);

            for (int z = 0; z < stride; z++)
            {
                for (int x = 0; x < stride; x++)
                {
                    // X/Z sample positions are integer metres; height Y remains continuous.
                    float wx = (float)WorldGrid.SampleCoordinate(coord.x, chunkSize, x, sampleStep);
                    float wz = (float)WorldGrid.SampleCoordinate(coord.y, chunkSize, z, sampleStep);
                    int k = z * stride + x;
                    heights[k] = WorldField.Height(wx, wz, noiseP);
                    moist[k] = LowPolyNoise.Moisture(wx, wz, noiseP);
                }
            }

            // Сшивка с более грубыми соседями (только высоты: цвет и влажность плавные).
            StitchSide(heights, stride, 0, stitch & 7);          // -x
            StitchSide(heights, stride, 1, (stitch >> 3) & 7);   // +x
            StitchSide(heights, stride, 2, (stitch >> 6) & 7);   // -z
            StitchSide(heights, stride, 3, (stitch >> 9) & 7);   // +z

            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < stride * stride; k++) { lo = math.min(lo, heights[k]); hi = math.max(hi, heights[k]); }
            minMax[0] = new float2(lo, hi);

            vi = 0;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    int k00 = z * stride + x, k10 = k00 + 1, k01 = k00 + stride, k11 = k01 + 1;
                    float x0 = x * step, x1 = x0 + step, z0 = z * step, z1 = z0 + step;
                    float3 p00 = new float3(x0, heights[k00], z0);
                    float3 p10 = new float3(x1, heights[k10], z0);
                    float3 p01 = new float3(x0, heights[k01], z1);
                    float3 p11 = new float3(x1, heights[k11], z1);
                    float mAvg = (moist[k00] + moist[k10] + moist[k01] + moist[k11]) * 0.25f;

                    // Fixed checkerboard diagonal from global LOD-cell coordinates; never random.
                    long gx = (long)coord.x * res + x;
                    long gz = (long)coord.y * res + z;
                    if (((gx + gz) & 1L) == 0L)
                    {
                        Tri(p00, p01, p10, origin, mAvg);
                        Tri(p01, p11, p10, origin, mAvg);
                    }
                    else
                    {
                        Tri(p00, p01, p11, origin, mAvg);
                        Tri(p00, p11, p10, origin, mAvg);
                    }
                }
            }

            counts[0] = vi;

            heights.Dispose();
            moist.Dispose();
        }

        /// <summary>
        /// Узлы детальной границы, отсутствующие у более грубого соседа,
        /// ложатся на его отрезки линейной интерполяцией. Базовое разрешение
        /// выровнено по 16, поэтому узлы всех пяти LOD вложены друг в друга.
        /// </summary>
        void StitchSide(NativeArray<float> heights, int stride, int side, int diff)
        {
            if (diff <= 0) return;
            int f = math.min(1 << diff, res);
            if (f < 2) return;
            for (int i = 1; i < res; i++)
            {
                int rem = i % f;
                if (rem == 0) continue;
                int lo = i - rem, hi = math.min(lo + f, res);
                float t = (float)rem / (hi - lo);
                int ki, klo, khi;
                if (side == 0) { ki = i * stride; klo = lo * stride; khi = hi * stride; }
                else if (side == 1) { ki = i * stride + res; klo = lo * stride + res; khi = hi * stride + res; }
                else if (side == 2) { ki = i; klo = lo; khi = hi; }
                else { ki = res * stride + i; klo = res * stride + lo; khi = res * stride + hi; }
                heights[ki] = math.lerp(heights[klo], heights[khi], t);
            }
        }

        static Color32 ToC32(float3 c, byte a)
        {
            return new Color32((byte)(c.x * 255f + 0.5f), (byte)(c.y * 255f + 0.5f), (byte)(c.z * 255f + 0.5f), a);
        }

        void Tri(float3 a, float3 b, float3 c, float2 origin, float moisture)
        {
            float3 n = math.normalizesafe(math.cross(b - a, c - a), new float3(0f, 1f, 0f));
            float hAvg = (a.y + b.y + c.y) / 3f;
            float2 cxz = origin + new float2(a.x + b.x + c.x, a.z + b.z + c.z) / 3f;
            float3 rgb = TerrainColor.Evaluate(hAvg, n.y, cxz, moisture, pal, out float mat);
            Color32 col = ToC32(rgb, 255);
            float2 uv = new float2(mat, 0f);

            vertices[vi] = a; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = b; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = c; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
        }


    }

    /// <summary>
    /// Деревья (дуб, берёза, сосна, ель, акация), кусты и камни/валуны. Виды зависят от высоты и влажности.
    /// UV0.x = материал (кора, листва, хвоя, камень…), UV0.y = раскачивание на ветру.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct BuildPropsJob : IJob
    {
        public const int MaxPerCell = 300;

        public int2 coord;
        public float chunkSize;
        public int cells;
        public float treeDensity;
        public float rockDensity;
        public bool makeTrees, makeRocks;
        public NoiseParams noiseP;
        public PaletteParams pal;

        public NativeArray<float3> vertices;
        public NativeArray<float3> normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<float3> info;
        int vi, cap;
        float minY, maxY;
        float curMat, curMoss, swayBase, swayInv;
        float3 mossRgb;

        public void Execute()
        {
            cap = vertices.Length;
            vi = 0;
            minY = float.MaxValue;
            maxY = float.MinValue;
            mossRgb = pal.forest;

            float2 origin = new float2(coord.x, coord.y) * chunkSize;
            float spacing = chunkSize / cells;
            float treeLine = pal.rockFrom * 0.9f;
            float minH = pal.waterLevel + pal.sandWidth * 1.6f;

            for (int cz = 0; cz < cells; cz++)
            {
                for (int cx = 0; cx < cells; cx++)
                {
                    if (vi + MaxPerCell > cap) { Finish(); return; }

                    uint s = math.hash(new int3(coord.x * cells + cx, coord.y * cells + cz, 7919)) | 1u;
                    LPRand.Next(ref s);
                    float r0 = LPRand.Next(ref s), r1 = LPRand.Next(ref s), r2 = LPRand.Next(ref s), r3 = LPRand.Next(ref s);
                    float r4 = LPRand.Next(ref s), r5 = LPRand.Next(ref s), r6 = LPRand.Next(ref s), r7 = LPRand.Next(ref s);
                    float r8 = LPRand.Next(ref s), r9 = LPRand.Next(ref s);
                    uint seedA = (s ^ 0x9E3779B9u) | 1u;

                    float lx = (cx + 0.15f + 0.7f * r0) * spacing;
                    float lz = (cz + 0.15f + 0.7f * r1) * spacing;
                    float wx = origin.x + lx, wz = origin.y + lz;

                    float h = WorldField.Height(wx, wz, noiseP);
                    float hx = WorldField.Height(wx + 1.5f, wz, noiseP);
                    float hz = WorldField.Height(wx, wz + 1.5f, noiseP);
                    float slope = math.max(math.abs(hx - h), math.abs(hz - h)) / 1.5f;
                    float moist = LowPolyNoise.Moisture(wx, wz, noiseP);

                    bool placedTree = false;

                    // ---- деревья и кусты ----
                    if (makeTrees && h >= minH && h <= treeLine && slope <= 0.6f)
                    {
                        float prob = treeDensity * (math.smoothstep(-0.15f, 0.45f, moist) * 0.92f
                                                  + 0.08f * math.smoothstep(-0.75f, -0.05f, moist));
                        float size = 0.8f + 0.7f * r3;
                        float jit = 1f + (r3 - 0.5f) * 0.25f;
                        float rot = r4 * 6.2831853f;
                        float3 b = new float3(lx, h, lz);

                        if (r2 < prob)
                        {
                            placedTree = true;
                            if (h > 40f) { if (r5 < 0.6f) Spruce(b, size, rot, jit); else Pine(b, size, rot, jit); }
                            else if (moist < -0.05f) { if (r5 < 0.55f) Acacia(b, size, rot, jit, seedA); else Bush(b, size * 0.8f, jit, seedA); }
                            else if (h > 24f) { if (r5 < 0.5f) Pine(b, size, rot, jit); else Spruce(b, size, rot, jit); }
                            else if (moist > 0.35f)
                            {
                                if (r5 < 0.55f) Oak(b, size, rot, jit, seedA);
                                else if (r5 < 0.85f) Birch(b, size, rot, jit, seedA);
                                else Bush(b, size, jit, seedA);
                            }
                            else
                            {
                                if (r5 < 0.4f) Oak(b, size, rot, jit, seedA);
                                else if (r5 < 0.65f) Birch(b, size, rot, jit, seedA);
                                else if (r5 < 0.82f) Pine(b, size, rot, jit);
                                else Bush(b, size, jit, seedA);
                            }
                        }
                        else if (r6 < treeDensity * 0.22f * math.smoothstep(-0.5f, 0.2f, moist))
                        {
                            Bush(b, 0.6f + 0.5f * r7, jit, seedA);
                        }
                    }

                    // ---- камни и валуны ----
                    if (makeRocks && vi + 200 < cap)
                    {
                        float rf = noise.snoise(new float2(wx, wz) / 70f + noiseP.offset + 300f);
                        float pr = rockDensity * (0.035f + 0.55f * math.smoothstep(0.35f, 0.7f, rf)
                                                 + 0.45f * math.smoothstep(0.25f, 0.8f, slope)
                                                 + 0.35f * math.smoothstep(35f, 85f, h));
                        if (h < pal.waterLevel - 0.3f) pr = 0f;
                        if (placedTree && r9 < 0.7f) pr = 0f;

                        if (r8 < math.min(pr, 0.8f))
                        {
                            float rs = (0.45f + 1.7f * r7 * r7) * (1f + 1.2f * math.smoothstep(40f, 90f, h));
                            float rj = 0.9f + 0.25f * r6;
                            float3 rockRgb = pal.rock * rj;
                            curMoss = math.saturate(moist * 1.2f) * 0.8f;

                            float ox = (r4 - 0.5f) * 3f, oz = (r5 - 0.5f) * 3f;
                            float3 rp = new float3(math.clamp(lx + ox, 0.2f, chunkSize - 0.2f), 0f, math.clamp(lz + oz, 0.2f, chunkSize - 0.2f));
                            rp.y = WorldField.Height(origin.x + rp.x, origin.y + rp.z, noiseP);
                            Boulder(rp, rs, seedA, rockRgb);

                            int extra = r3 < 0.35f ? 0 : (r3 < 0.75f ? 1 : 2);
                            for (int e = 0; e < extra; e++)
                            {
                                float ang = (r4 + e * 0.47f) * 6.2831853f;
                                float dist = rs * (1.2f + 0.5f * e);
                                float3 sp = new float3(math.clamp(rp.x + math.cos(ang) * dist, 0.2f, chunkSize - 0.2f), 0f,
                                                       math.clamp(rp.z + math.sin(ang) * dist, 0.2f, chunkSize - 0.2f));
                                sp.y = WorldField.Height(origin.x + sp.x, origin.y + sp.z, noiseP);
                                Boulder(sp, rs * (0.3f + 0.25f * r6), seedA + (uint)(e + 1) * 7919u, rockRgb * 0.95f);
                            }
                            curMoss = 0f;
                        }
                    }
                }
            }
            Finish();
        }

        void Finish()
        {
            if (vi == 0) { minY = 0f; maxY = 0f; }
            info[0] = new float3(vi, minY, maxY);
        }

        // ---------------- виды ----------------

        void SetSway(float baseY, float height)
        {
            swayBase = baseY;
            swayInv = height > 0f ? 1f / height : 0f;
        }

        void Oak(float3 b, float s, float rot, float j, uint seed)
        {
            SetSway(b.y, 7f * s);
            curMat = MatId.Bark;
            float2 lean = new float2(math.cos(rot + 1.3f), math.sin(rot + 1.3f)) * 0.35f * s;
            Prism(new float3(b.x, b.y - 0.35f * s, b.z), 0.36f * s, 0.22f * s, 3.0f * s, rot, lean, pal.trunk * j);

            curMat = MatId.Leaves;
            float3 cc = new float3(b.x + lean.x, b.y + 4.2f * s, b.z + lean.y);
            float3 lv = pal.leaves * j;
            Blob(cc, new float3(2.7f, 2.0f, 2.7f) * s, seed, 0.22f, lv);
            Blob(cc + new float3(math.cos(rot) * 1.8f * s, -0.6f * s, math.sin(rot) * 1.8f * s), new float3(1.8f, 1.35f, 1.8f) * s, seed + 1u, 0.25f, lv * 0.94f);
            Blob(cc + new float3(math.cos(rot + 3.3f) * 1.5f * s, -0.3f * s, math.sin(rot + 3.3f) * 1.5f * s), new float3(1.5f, 1.2f, 1.5f) * s, seed + 2u, 0.25f, lv * 1.06f);
        }

        void Birch(float3 b, float s, float rot, float j, uint seed)
        {
            SetSway(b.y, 7f * s);
            curMat = MatId.Birch;
            float2 lean = new float2(math.cos(rot), math.sin(rot)) * 0.25f * s;
            Prism(new float3(b.x, b.y - 0.3f * s, b.z), 0.17f * s, 0.10f * s, 5.2f * s, rot, lean, pal.birch * j);

            curMat = MatId.Leaves;
            float3 top = new float3(b.x + lean.x, b.y + 4.6f * s, b.z + lean.y);
            float3 lv = pal.birchLeaves * j;
            Blob(top, new float3(1.35f, 1.8f, 1.35f) * s, seed, 0.2f, lv);
            Blob(top + new float3(0f, 1.9f * s, 0f), new float3(0.9f, 1.2f, 0.9f) * s, seed + 3u, 0.2f, lv * 1.08f);
        }

        void Pine(float3 b, float s, float rot, float j)
        {
            SetSway(b.y, 6.6f * s);
            curMat = MatId.Bark;
            Prism(new float3(b.x, b.y - 0.4f * s, b.z), 0.26f * s, 0.2f * s, 2.4f * s, rot, float2.zero, pal.trunk * j);
            curMat = MatId.Needles;
            for (int i = 0; i < 3; i++)
            {
                float y0 = b.y + (1.1f + 1.45f * i) * s;
                Cone(new float3(b.x, y0, b.z), (1.9f - 0.5f * i) * s, 2.6f * s, 5, rot + i * 0.6f, pal.pine * (j * (0.92f + 0.08f * i)));
            }
        }

        void Spruce(float3 b, float s, float rot, float j)
        {
            SetSway(b.y, 8.4f * s);
            curMat = MatId.Bark;
            Prism(new float3(b.x, b.y - 0.4f * s, b.z), 0.22f * s, 0.16f * s, 2.0f * s, rot, float2.zero, pal.trunk * j);
            curMat = MatId.Needles;
            for (int i = 0; i < 5; i++)
            {
                float y0 = b.y + (0.9f + 1.25f * i) * s;
                Cone(new float3(b.x, y0, b.z), (1.75f - 0.3f * i) * s, 2.3f * s, 6, rot + i * 0.5f, pal.pine * (j * (0.82f + 0.07f * i)));
            }
        }

        void Acacia(float3 b, float s, float rot, float j, uint seed)
        {
            SetSway(b.y, 6f * s);
            curMat = MatId.Bark;
            float2 lean = new float2(math.cos(rot), math.sin(rot)) * 1.1f * s;
            Prism(new float3(b.x, b.y - 0.3f * s, b.z), 0.24f * s, 0.15f * s, 3.8f * s, rot, lean, pal.trunk * j * 0.95f);
            curMat = MatId.Leaves;
            float3 cc = new float3(b.x + lean.x, b.y + 4.1f * s, b.z + lean.y);
            Blob(cc, new float3(3.5f, 0.85f, 3.5f) * s, seed, 0.2f, pal.acacia * j);
            Blob(cc + new float3(-math.cos(rot) * 1.5f * s, 0.55f * s, -math.sin(rot) * 1.5f * s), new float3(2.1f, 0.6f, 2.1f) * s, seed + 5u, 0.2f, pal.acacia * (j * 1.07f));
        }

        void Bush(float3 b, float s, float j, uint seed)
        {
            SetSway(b.y, 1.6f * s);
            curMat = MatId.Leaves;
            float3 lv = pal.leaves * (j * 0.9f);
            Blob(new float3(b.x, b.y + 0.55f * s, b.z), new float3(1.05f, 0.75f, 1.05f) * s, seed, 0.28f, lv);
            Blob(new float3(b.x + 0.7f * s, b.y + 0.4f * s, b.z + 0.3f * s), new float3(0.7f, 0.5f, 0.7f) * s, seed + 9u, 0.3f, lv * 1.08f);
        }

        void Boulder(float3 p, float r, uint seed, float3 rgb)
        {
            SetSway(0f, 0f);
            curMat = MatId.Rock;
            Blob(p + new float3(0f, r * 0.2f, 0f), new float3(r * 1.1f, r * 0.75f, r * 0.95f), seed, 0.32f, rgb);
        }

        // ---------------- примитивы ----------------

        void Prism(float3 baseP, float rBot, float rTop, float height, float rot, float2 lean, float3 rgb)
        {
            float3 topC = baseP + new float3(lean.x, height, lean.y);
            for (int k = 0; k < 4; k++)
            {
                float a0 = rot + k * 1.5707963f, a1 = a0 + 1.5707963f;
                float3 p0b = baseP + new float3(rBot * math.cos(a0), 0f, rBot * math.sin(a0));
                float3 p1b = baseP + new float3(rBot * math.cos(a1), 0f, rBot * math.sin(a1));
                float3 p0t = topC + new float3(rTop * math.cos(a0), 0f, rTop * math.sin(a0));
                float3 p1t = topC + new float3(rTop * math.cos(a1), 0f, rTop * math.sin(a1));
                Tri(p0b, p0t, p1b, rgb);
                Tri(p0t, p1t, p1b, rgb);
            }
        }

        void Cone(float3 center, float r, float height, int sides, float rot, float3 rgb)
        {
            float3 apex = center + new float3(0f, height, 0f);
            float step = 6.2831853f / sides;
            for (int k = 0; k < sides; k++)
            {
                float a0 = rot + k * step, a1 = a0 + step;
                float3 p0 = center + new float3(r * math.cos(a0), 0f, r * math.sin(a0));
                float3 p1 = center + new float3(r * math.cos(a1), 0f, r * math.sin(a1));
                Tri(p0, apex, p1, rgb);
                Tri(p0, p1, center, rgb);
            }
        }

        float3 BlobPt(float3 c, float3 r, uint seed, int ring, int k, float lump)
        {
            int kk = k % 5;
            uint s = ((seed + (uint)(ring * 977 + kk * 131 + 17)) * 2654435761u) | 1u;
            float ra = LPRand.Next(ref s), rb = LPRand.Next(ref s), rc = LPRand.Next(ref s);
            float a = (kk + ring * 0.5f + (ra - 0.5f) * 0.4f) * 1.2566371f;
            float rr = 1f + (rb - 0.5f) * 2f * lump;
            float y = (ring == 0 ? 0.40f : -0.28f) * (1f + (rc - 0.5f) * 0.5f);
            float rad = ring == 0 ? 0.95f : 0.88f;
            return c + new float3(math.cos(a) * r.x * rr * rad, y * r.y, math.sin(a) * r.z * rr * rad);
        }

        /// <summary>Неровный многогранник на 20 граней: крона, куст или валун.</summary>
        void Blob(float3 c, float3 r, uint seed, float lump, float3 rgb)
        {
            uint s = (seed * 2246822519u) | 1u;
            float tj = 0.9f + 0.2f * LPRand.Next(ref s);
            float3 top = c + new float3(0f, r.y * 0.95f * tj, 0f);
            float3 bot = c - new float3(0f, r.y * 0.7f, 0f);
            for (int k = 0; k < 5; k++)
            {
                float3 u0 = BlobPt(c, r, seed, 0, k, lump), u1 = BlobPt(c, r, seed, 0, k + 1, lump);
                float3 l0 = BlobPt(c, r, seed, 1, k, lump), l1 = BlobPt(c, r, seed, 1, k + 1, lump);
                Tri(u0, top, u1, rgb);
                Tri(l0, u0, l1, rgb);
                Tri(u0, u1, l1, rgb);
                Tri(l0, l1, bot, rgb);
            }
        }

        void Tri(float3 a, float3 b, float3 c, float3 rgb)
        {
            if (vi + 3 > cap) return;
            float3 n = math.normalizesafe(math.cross(b - a, c - a), new float3(0f, 1f, 0f));
            if (curMoss > 0f) rgb = math.lerp(rgb, mossRgb, math.saturate(n.y * 2.2f - 0.9f) * curMoss);
            Put(a, n, rgb);
            Put(b, n, rgb);
            Put(c, n, rgb);
        }

        void Put(float3 p, float3 n, float3 rgb)
        {
            float w = math.saturate((p.y - swayBase) * swayInv);
            w *= w;
            float3 c = math.saturate(rgb);
            vertices[vi] = p;
            normals[vi] = n;
            colors[vi] = new Color32((byte)(c.x * 255f + 0.5f), (byte)(c.y * 255f + 0.5f), (byte)(c.z * 255f + 0.5f), 255);
            uvs[vi] = new float2(curMat, w);
            indices[vi] = (ushort)vi;
            vi++;
            minY = math.min(minY, p.y);
            maxY = math.max(maxY, p.y);
        }
    }
}
