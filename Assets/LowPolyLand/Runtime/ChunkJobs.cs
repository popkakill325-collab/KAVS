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

    /// <summary>Буферы одного чанка: рельеф + вода реки. Размер рассчитан на самый подробный уровень детализации.</summary>
    public sealed class ChunkBuffers
    {
        public NativeArray<float3> vertices, normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<float2> minMax;
        public NativeArray<int> counts; // 0 = вершин рельефа, 1 = вершин воды реки
        public NativeArray<float3> rVertices;
        public NativeArray<Color32> rColors;
        public NativeArray<ushort> rIndices;

        public ChunkBuffers(int terrainCap, int riverCap)
        {
            const Allocator A = Allocator.Persistent;
            const NativeArrayOptions U = NativeArrayOptions.UninitializedMemory;
            vertices = new NativeArray<float3>(terrainCap, A, U);
            normals = new NativeArray<float3>(terrainCap, A, U);
            colors = new NativeArray<Color32>(terrainCap, A, U);
            uvs = new NativeArray<float2>(terrainCap, A, U);
            indices = new NativeArray<ushort>(terrainCap, A, U);
            minMax = new NativeArray<float2>(1, A);
            counts = new NativeArray<int>(2, A);
            rVertices = new NativeArray<float3>(riverCap, A, U);
            rColors = new NativeArray<Color32>(riverCap, A, U);
            rIndices = new NativeArray<ushort>(riverCap, A, U);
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
            if (rVertices.IsCreated) rVertices.Dispose();
            if (rColors.IsCreated) rColors.Dispose();
            if (rIndices.IsCreated) rIndices.Dispose();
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
    /// Один чанк: плоские треугольники рельефа (flat shading), юбка по краям (прячет щели между уровнями
    /// детализации) и меш воды реки с направлением течения в цвете вершин.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct BuildChunkJob : IJob
    {
        public int2 coord;
        public float chunkSize;
        public int res;
        public float skirt;
        public NoiseParams noiseP;
        public PaletteParams pal;

        public NativeArray<float3> vertices;
        public NativeArray<float3> normals;
        public NativeArray<Color32> colors;
        public NativeArray<float2> uvs;
        public NativeArray<ushort> indices;
        public NativeArray<float2> minMax;
        public NativeArray<int> counts;
        public NativeArray<float3> rVertices;
        public NativeArray<Color32> rColors;
        public NativeArray<ushort> rIndices;

        int vi, ri;

        public void Execute()
        {
            int stride = res + 1;
            float step = chunkSize / res;
            float2 origin = new float2(coord.x, coord.y) * chunkSize;

            var heights = new NativeArray<float>(stride * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var surfs = new NativeArray<float>(stride * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var rms = new NativeArray<float>(stride * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);

            float lo = float.MaxValue, hi = float.MinValue;
            for (int z = 0; z < stride; z++)
            {
                for (int x = 0; x < stride; x++)
                {
                    float h = LowPolyNoise.HeightAndRiver(origin.x + x * step, origin.y + z * step, noiseP, out float s, out float rm);
                    int k = z * stride + x;
                    heights[k] = h; surfs[k] = s; rms[k] = rm;
                    lo = math.min(lo, h);
                    hi = math.max(hi, h);
                }
            }
            minMax[0] = new float2(lo, hi);

            vi = 0; ri = 0;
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
                    float rmAvg = (rms[k00] + rms[k10] + rms[k01] + rms[k11]) * 0.25f;

                    int gx = coord.x * res + x, gz = coord.y * res + z;
                    if (((gx + gz) & 1) == 0)
                    {
                        Tri(p00, p01, p10, origin, rmAvg);
                        Tri(p01, p11, p10, origin, rmAvg);
                    }
                    else
                    {
                        Tri(p00, p01, p11, origin, rmAvg);
                        Tri(p00, p11, p10, origin, rmAvg);
                    }

                    RiverCell(x0, z0, x1, z1, origin,
                        heights[k00], heights[k10], heights[k01], heights[k11],
                        surfs[k00], surfs[k10], surfs[k01], surfs[k11],
                        rms[k00], rms[k10], rms[k01], rms[k11]);
                }
            }

            // юбка по четырём краям
            for (int i = 0; i < res; i++)
            {
                float a0 = i * step, a1 = a0 + step;
                Skirt(new float3(a0, heights[i], 0f), new float3(a1, heights[i + 1], 0f), new float3(0f, 0f, -1f), origin);
                Skirt(new float3(a0, heights[res * stride + i], chunkSize), new float3(a1, heights[res * stride + i + 1], chunkSize), new float3(0f, 0f, 1f), origin);
                Skirt(new float3(0f, heights[i * stride], a0), new float3(0f, heights[(i + 1) * stride], a1), new float3(-1f, 0f, 0f), origin);
                Skirt(new float3(chunkSize, heights[i * stride + res], a0), new float3(chunkSize, heights[(i + 1) * stride + res], a1), new float3(1f, 0f, 0f), origin);
            }

            counts[0] = vi;
            counts[1] = ri;

            heights.Dispose();
            surfs.Dispose();
            rms.Dispose();
        }

        static Color32 ToC32(float3 c, byte a)
        {
            return new Color32((byte)(c.x * 255f + 0.5f), (byte)(c.y * 255f + 0.5f), (byte)(c.z * 255f + 0.5f), a);
        }

        void Tri(float3 a, float3 b, float3 c, float2 origin, float riverMask)
        {
            float3 n = math.normalizesafe(math.cross(b - a, c - a), new float3(0f, 1f, 0f));
            float hAvg = (a.y + b.y + c.y) / 3f;
            float2 cxz = origin + new float2(a.x + b.x + c.x, a.z + b.z + c.z) / 3f;
            float moisture = LowPolyNoise.Moisture(cxz.x, cxz.y, noiseP);
            float3 rgb = TerrainColor.Evaluate(hAvg, n.y, cxz, moisture, riverMask, pal, out float mat);
            Color32 col = ToC32(rgb, 255);
            float2 uv = new float2(mat, 0f);

            vertices[vi] = a; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = b; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = c; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
        }

        void Skirt(float3 a, float3 b, float3 outward, float2 origin)
        {
            float3 down = new float3(0f, skirt, 0f);
            float hAvg = (a.y + b.y) * 0.5f;
            float2 cxz = origin + new float2((a.x + b.x) * 0.5f, (a.z + b.z) * 0.5f);
            float moisture = LowPolyNoise.Moisture(cxz.x, cxz.y, noiseP);
            float3 rgb = TerrainColor.Evaluate(hAvg, 1f, cxz, moisture, 0f, pal, out float mat);
            SkirtTri(a, b, b - down, outward, ToC32(rgb, 255), mat);
            SkirtTri(a, b - down, a - down, outward, ToC32(rgb, 255), mat);
        }

        void SkirtTri(float3 a, float3 b, float3 c, float3 outward, Color32 col, float mat)
        {
            if (math.dot(math.cross(b - a, c - a), outward) < 0f) { float3 t = b; b = c; c = t; }
            float3 n = new float3(0f, 1f, 0f);
            float2 uv = new float2(mat, 0f);
            vertices[vi] = a; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = b; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
            vertices[vi] = c; normals[vi] = n; colors[vi] = col; uvs[vi] = uv; indices[vi] = (ushort)vi; vi++;
        }

        void RiverCell(float x0, float z0, float x1, float z1, float2 origin,
                       float h00, float h10, float h01, float h11,
                       float s00, float s10, float s01, float s11,
                       float r00, float r10, float r01, float r11)
        {
            if (math.max(math.max(r00, r10), math.max(r01, r11)) <= 0.35f) return;
            float S = (s00 + s10 + s01 + s11) * 0.25f;
            if (S <= 0.05f) return;
            if (math.min(math.min(h00, h10), math.min(h01, h11)) >= S) return;
            if (ri + 6 > rVertices.Length) return;

            float2 cc = origin + new float2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            float2 flow = LowPolyNoise.RiverFlow(cc.x, cc.y, noiseP) * 0.5f + 0.5f;
            byte fr = (byte)(flow.x * 255f + 0.5f), fg = (byte)(flow.y * 255f + 0.5f);

            float3 q00 = new float3(x0, S, z0), q10 = new float3(x1, S, z0), q01 = new float3(x0, S, z1), q11 = new float3(x1, S, z1);
            Color32 c00 = new Color32(fr, fg, (byte)(math.saturate((S - h00) / 1.6f) * 255f), 255);
            Color32 c10 = new Color32(fr, fg, (byte)(math.saturate((S - h10) / 1.6f) * 255f), 255);
            Color32 c01 = new Color32(fr, fg, (byte)(math.saturate((S - h01) / 1.6f) * 255f), 255);
            Color32 c11 = new Color32(fr, fg, (byte)(math.saturate((S - h11) / 1.6f) * 255f), 255);

            R(q00, c00); R(q01, c01); R(q10, c10);
            R(q01, c01); R(q11, c11); R(q10, c10);
        }

        void R(float3 p, Color32 c)
        {
            rVertices[ri] = p; rColors[ri] = c; rIndices[ri] = (ushort)ri; ri++;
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

                    float h = LowPolyNoise.HeightAndRiver(wx, wz, noiseP, out float S, out float rm);
                    float hx = LowPolyNoise.Height(wx + 1.5f, wz, noiseP);
                    float hz = LowPolyNoise.Height(wx, wz + 1.5f, noiseP);
                    float slope = math.max(math.abs(hx - h), math.abs(hz - h)) / 1.5f;
                    float moist = LowPolyNoise.Moisture(wx, wz, noiseP);

                    bool placedTree = false;

                    // ---- деревья и кусты ----
                    if (makeTrees && h >= minH && h <= treeLine && slope <= 0.6f && rm < 0.28f)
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
                        bool inRiver = rm > 0.3f && h < S + 0.4f && h > S - 1.1f;
                        float pr = rockDensity * (0.035f + 0.55f * math.smoothstep(0.35f, 0.7f, rf)
                                                 + 0.45f * math.smoothstep(0.25f, 0.8f, slope)
                                                 + 0.35f * math.smoothstep(35f, 85f, h));
                        if (inRiver) pr = rockDensity * 0.18f;
                        else if (h < pal.waterLevel - 0.3f) pr = 0f;
                        if (placedTree && r9 < 0.7f) pr = 0f;

                        if (r8 < math.min(pr, 0.8f))
                        {
                            float rs = (0.45f + 1.7f * r7 * r7) * (1f + 1.2f * math.smoothstep(40f, 90f, h));
                            if (inRiver) rs *= 0.7f;
                            float rj = 0.9f + 0.25f * r6;
                            float3 rockRgb = pal.rock * rj;
                            curMoss = math.saturate(moist * 1.2f) * 0.8f;

                            float ox = (r4 - 0.5f) * 3f, oz = (r5 - 0.5f) * 3f;
                            float3 rp = new float3(math.clamp(lx + ox, 0.2f, chunkSize - 0.2f), 0f, math.clamp(lz + oz, 0.2f, chunkSize - 0.2f));
                            rp.y = LowPolyNoise.Height(origin.x + rp.x, origin.y + rp.z, noiseP);
                            Boulder(rp, rs, seedA, rockRgb);

                            int extra = r3 < 0.35f ? 0 : (r3 < 0.75f ? 1 : 2);
                            for (int e = 0; e < extra; e++)
                            {
                                float ang = (r4 + e * 0.47f) * 6.2831853f;
                                float dist = rs * (1.2f + 0.5f * e);
                                float3 sp = new float3(math.clamp(rp.x + math.cos(ang) * dist, 0.2f, chunkSize - 0.2f), 0f,
                                                       math.clamp(rp.z + math.sin(ang) * dist, 0.2f, chunkSize - 0.2f));
                                sp.y = LowPolyNoise.Height(origin.x + sp.x, origin.y + sp.z, noiseP);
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
