using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>Отрезок русла: концы, уровень воды и полная ширина на концах.</summary>
    public struct RiverSeg
    {
        public float2 a, b;
        public float sa, sb;   // уровень воды (м), монотонно убывает вниз по течению
        public float wa, wb;   // ширина воды (м)
        public float2 na, nb;  // смещение к краю русла в узлах (боковая нормаль с учётом излома), для ленты воды
        public int flags;      // 1 — начало реки (круглая заглушка), 2 — конец реки (устье/озеро)
    }

    /// <summary>Результат запроса «что здесь с рекой».</summary>
    public struct RiverSample
    {
        public float surface;  // уровень воды реки
        public float mask;     // 1 в русле, плавно к 0 на берегу
        public float slope;    // уклон русла (для порогов и пены)
        public float width;
        public float2 flow;    // единичный вектор течения
    }

    /// <summary>
    /// Прокладывает русла: из родников в горах вниз по склону, с изгибами, до моря (с устьем)
    /// или до озера, если море далеко. Один родник на клетку — результат не зависит от чанков.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast, CompileSynchronously = true)]
    struct TraceRiversJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int2> cells;
        [NativeDisableParallelForRestriction] public NativeArray<float4> pts;   // x, z, уровень воды, ширина
        [NativeDisableParallelForRestriction] public NativeArray<int> lens;
        public NoiseParams noiseP;

        public void Execute(int i)
        {
            lens[i] = 0;
            int2 cell = cells[i];
            uint s = math.hash(new int3(cell.x, cell.y, 4421)) | 1u;
            LPRand.Next(ref s);
            float r0 = LPRand.Next(ref s), r1 = LPRand.Next(ref s), r2 = LPRand.Next(ref s), r3 = LPRand.Next(ref s);

            float2 p = (new float2(cell.x, cell.y) + 0.1f + 0.8f * new float2(r0, r1)) * RiverNetwork.CellSize;
            float h0 = LowPolyNoise.NaturalHeight(p.x, p.y, noiseP);
            if (h0 < 14f) return;
            float moist = LowPolyNoise.Moisture(p.x, p.y, noiseP);
            float prob = noiseP.riverDensity * math.smoothstep(-0.35f, 0.3f, moist) * math.smoothstep(14f, 40f, h0);
            if (r2 > prob) return;

            const float step = RiverNetwork.Step;
            const float ring = 220f;      // на сколько метров вперёд ищем самую низкую сторону
            const float inertia = 6f;     // инерция: реки не петляют на месте
            float wScale = noiseP.riverWidthScale;
            int baseIdx = i * RiverNetwork.MaxPts;
            int n = 0;
            float travelled = 0f;
            float S = h0 - 0.4f;
            float2 dir = float2.zero;
            bool sea = false;
            float lastW = 2f;
            var hist = new NativeArray<float2>(RiverNetwork.MaxPts + 2, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            hist[0] = p;

            for (int k = 0; k < RiverNetwork.MaxPts; k++)
            {
                float hk = LowPolyNoise.NaturalHeight(p.x, p.y, noiseP);
                S = math.min(S, hk - 0.5f);
                float w = math.lerp(2.4f, 22f, 1f - math.exp(-travelled / 4000f)) * wScale;
                lastW = w;

                pts[baseIdx + n] = new float4(p.x, p.y, math.max(S, 0f), w);
                n++;

                if (hk <= 0.35f)
                {
                    sea = true;
                    if (math.lengthsq(dir) < 1e-6f) dir = new float2(1f, 0f);
                    // устье: русло расширяется и уходит в море
                    for (int q = 1; q <= 3 && n < RiverNetwork.MaxPts; q++)
                    {
                        p += dir * step;
                        pts[baseIdx + n] = new float4(p.x, p.y, 0f, w * (1f + 0.6f * q));
                        n++;
                    }
                    break;
                }

                // самая низкая сторона на «кольце» впереди (выбирается из ям), с инерцией по текущему курсу
                float bestScore = float.MaxValue;
                float2 dg = math.lengthsq(dir) > 0f ? dir : new float2(math.cos(r3 * 6.2831853f), math.sin(r3 * 6.2831853f));
                for (int a = 0; a < 16; a++)
                {
                    float ang0 = a * (6.2831853f / 16f);
                    float2 u = new float2(math.cos(ang0), math.sin(ang0));
                    float hv = LowPolyNoise.NaturalHeight(p.x + u.x * ring, p.y + u.y * ring, noiseP);
                    float da = math.lengthsq(dir) > 0f ? math.acos(math.clamp(math.dot(u, dir), -1f, 1f)) : 0f;
                    float score = hv + inertia * da;
                    if (score < bestScore) { bestScore = score; dg = u; }
                }
                if (k == 0) dir = dg;

                float2 nd = math.normalizesafe(dir * 0.55f + dg * 0.45f, dg);
                float am = noise.snoise(p / 320f + noiseP.offset) * 0.3f;
                float cs = math.cos(am), sn = math.sin(am);
                nd = math.normalizesafe(new float2(nd.x * cs - nd.y * sn, nd.x * sn + nd.y * cs), dg);

                // ограничение поворота за шаг: плавные изгибы без петель
                float turn = math.clamp(math.atan2(dir.x * nd.y - dir.y * nd.x, math.dot(dir, nd)), -0.40f, 0.40f);
                float ct = math.cos(turn), st = math.sin(turn);
                dir = math.normalizesafe(new float2(dir.x * ct - dir.y * st, dir.x * st + dir.y * ct), nd);

                p += dir * step;
                travelled += step;
                hist[k + 1] = p;
                // застряла в котловине: кончится озером
                if (k >= 30 && math.distance(p, hist[k + 1 - 30]) < 260f) break;
            }
            hist.Dispose();

            if (!sea && n > 8)
            {
                // до моря не дотекла: впадает в озеро
                float Sl = pts[baseIdx + n - 1].z;
                for (int q = 1; q <= 4 && n < RiverNetwork.MaxPts; q++)
                {
                    p += dir * (step * 0.5f);
                    pts[baseIdx + n] = new float4(p.x, p.y, Sl, lastW * (1.5f + 1.6f * q));
                    n++;
                }
            }
            lens[i] = n;
        }
    }

    /// <summary>Кэш русел вокруг игрока. Считает асинхронно и отдаёт отрезки для любого куска мира.</summary>
    public sealed class RiverNetwork
    {
        public const float CellSize = 700f;
        public const int MaxPts = 320;
        public const float Step = 40f;
        public const float Reach = MaxPts * Step;
        const float Margin = 1500f;
        const int ResetCells = 110;
        const float Bucket = 128f;
        const float GatherMargin = 64f;

        readonly Dictionary<int2, List<RiverSeg>> buckets = new Dictionary<int2, List<RiverSeg>>();
        readonly List<RiverSeg> tmp = new List<RiverSeg>();
        int2 boxMin, boxMax;
        bool hasBox, pending;
        JobHandle handle;
        NativeArray<int2> pCells;
        NativeArray<float4> pPts;
        NativeArray<int> pLens;
        int2 pMin, pMax;
        NoiseParams np;
        bool enabled;
        float maxInfluence;

        public int Rivers { get; private set; }

        /// <summary>Радиус (м), дальше которого ни один отрезок уже проложенных рек не меняет высоту мира.</summary>
        public float MaxInfluence => maxInfluence;

        public void Configure(NoiseParams n)
        {
            Clear();
            np = n;
            enabled = n.riverOn != 0;
        }

        public void Clear()
        {
            if (pending) { handle.Complete(); Dispose(); pending = false; }
            buckets.Clear();
            hasBox = false;
            Rivers = 0;
            maxInfluence = 0f;
        }

        void Dispose()
        {
            if (pCells.IsCreated) pCells.Dispose();
            if (pPts.IsCreated) pPts.Dispose();
            if (pLens.IsCreated) pLens.Dispose();
        }

        static int2 CellOf(float x, float z)
        {
            return new int2(Mathf.FloorToInt(x / CellSize), Mathf.FloorToInt(z / CellSize));
        }

        /// <summary>Все ли русла, что могут пройти через этот прямоугольник, уже проложены.</summary>
        public bool Covers(float minX, float minZ, float maxX, float maxZ)
        {
            if (!enabled) return true;
            if (!hasBox) return false;
            int2 lo = CellOf(minX - Reach, minZ - Reach), hi = CellOf(maxX + Reach, maxZ + Reach);
            return lo.x >= boxMin.x && lo.y >= boxMin.y && hi.x <= boxMax.x && hi.y <= boxMax.y;
        }

        public void Tick()
        {
            if (pending && handle.IsCompleted) Ingest();
        }

        /// <summary>Заранее прокладывает русла вокруг точки (асинхронно).</summary>
        public void Request(float x, float z, float radius, bool sync)
        {
            if (!enabled) return;
            if (pending)
            {
                if (!sync) return;
                Ingest();
            }

            int2 lo = CellOf(x - radius - Reach - Margin, z - radius - Reach - Margin);
            int2 hi = CellOf(x + radius + Reach + Margin, z + radius + Reach + Margin);
            if (hasBox && lo.x >= boxMin.x && lo.y >= boxMin.y && hi.x <= boxMax.x && hi.y <= boxMax.y) return;

            int2 nmin = hasBox ? math.min(boxMin, lo) : lo;
            int2 nmax = hasBox ? math.max(boxMax, hi) : hi;
            bool had = hasBox;
            if (nmax.x - nmin.x > ResetCells || nmax.y - nmin.y > ResetCells)
            {
                Clear();
                nmin = lo; nmax = hi; had = false;
            }

            var list = new List<int2>();
            for (int cz = nmin.y; cz <= nmax.y; cz++)
                for (int cx = nmin.x; cx <= nmax.x; cx++)
                {
                    if (had && cx >= boxMin.x && cx <= boxMax.x && cz >= boxMin.y && cz <= boxMax.y) continue;
                    list.Add(new int2(cx, cz));
                }
            if (list.Count == 0) { boxMin = nmin; boxMax = nmax; hasBox = true; return; }

            pCells = new NativeArray<int2>(list.Count, Allocator.Persistent);
            for (int i = 0; i < list.Count; i++) pCells[i] = list[i];
            pPts = new NativeArray<float4>(list.Count * MaxPts, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            pLens = new NativeArray<int>(list.Count, Allocator.Persistent);
            pMin = nmin; pMax = nmax;

            var job = new TraceRiversJob { cells = pCells, pts = pPts, lens = pLens, noiseP = np };
            handle = job.Schedule(list.Count, 4);
            pending = true;
            if (sync) Ingest();
            else JobHandle.ScheduleBatchedJobs();
        }

        static float2 SegNormal(float4 p0, float4 p1)
        {
            float2 d = math.normalizesafe(new float2(p1.x - p0.x, p1.y - p0.y), new float2(1f, 0f));
            return new float2(-d.y, d.x);
        }

        /// <summary>Боковой вектор в узле ломаной: среднее нормалей соседних отрезков с поправкой на излом (миттер).</summary>
        static float2 NodeNormal(NativeArray<float4> pts, int b0, int k, int len)
        {
            if (k == 0) return SegNormal(pts[b0], pts[b0 + 1]);
            if (k == len - 1) return SegNormal(pts[b0 + len - 2], pts[b0 + len - 1]);
            float2 nA = SegNormal(pts[b0 + k - 1], pts[b0 + k]);
            float2 nB = SegNormal(pts[b0 + k], pts[b0 + k + 1]);
            float2 avg = math.normalizesafe(nA + nB, nB);
            return avg / math.max(0.7f, math.dot(avg, nA));
        }

        void Ingest()
        {
            handle.Complete();
            for (int i = 0; i < pCells.Length; i++)
            {
                int len = pLens[i];
                if (len < 2) continue;
                Rivers++;
                int b0 = i * MaxPts;
                for (int j = 0; j < len - 1; j++)
                {
                    float4 p0 = pPts[b0 + j], p1 = pPts[b0 + j + 1];
                    var seg = new RiverSeg
                    {
                        a = new float2(p0.x, p0.y), b = new float2(p1.x, p1.y),
                        sa = p0.z, sb = p1.z, wa = p0.w, wb = p1.w,
                        na = NodeNormal(pPts, b0, j, len), nb = NodeNormal(pPts, b0, j + 1, len),
                        flags = (j == 0 ? 1 : 0) | (j == len - 2 ? 2 : 0)
                    };
                    float segLen = math.length(seg.b - seg.a);
                    float infl = WorldField.InfluenceRadius(math.max(seg.wa, seg.wb)) + 0.5f * segLen;
                    if (infl > maxInfluence) maxInfluence = infl;

                    float2 mid = (seg.a + seg.b) * 0.5f;
                    var key = new int2(Mathf.FloorToInt(mid.x / Bucket), Mathf.FloorToInt(mid.y / Bucket));
                    if (!buckets.TryGetValue(key, out var lst)) { lst = new List<RiverSeg>(); buckets[key] = lst; }
                    lst.Add(seg);
                }
            }
            Dispose();
            boxMin = pMin; boxMax = pMax; hasBox = true;
            pending = false;
        }

        /// <summary>Отрезки русел рядом с прямоугольником мира. Память отдаёт вызывающему (для задач — TempJob).</summary>
        public NativeArray<RiverSeg> Gather(float minX, float minZ, float maxX, float maxZ, Allocator alloc, out int count)
        {
            tmp.Clear();
            if (enabled && hasBox)
            {
                // Окно обязано накрывать радиус влияния самого «широкого» отрезка, иначе высота на стыке чанков
                // зависит от того, каким из них её считают (швы до десятков метров на устьях и озёрах).
                float margin = Mathf.Max(GatherMargin, maxInfluence);
                int bx0 = Mathf.FloorToInt((minX - margin) / Bucket), bx1 = Mathf.FloorToInt((maxX + margin) / Bucket);
                int bz0 = Mathf.FloorToInt((minZ - margin) / Bucket), bz1 = Mathf.FloorToInt((maxZ + margin) / Bucket);
                for (int bz = bz0; bz <= bz1; bz++)
                    for (int bx = bx0; bx <= bx1; bx++)
                    {
                        if (!buckets.TryGetValue(new int2(bx, bz), out var lst)) continue;
                        for (int i = 0; i < lst.Count; i++)
                        {
                            // оставляем только отрезки, чьё собственное влияние достаёт до прямоугольника:
                            // это точно тот же результат, но заданиям не приходится перебирать лишнее
                            RiverSeg sg = lst[i];
                            float r = WorldField.InfluenceRadius(Mathf.Max(sg.wa, sg.wb));
                            if (Mathf.Max(sg.a.x, sg.b.x) + r < minX || Mathf.Min(sg.a.x, sg.b.x) - r > maxX) continue;
                            if (Mathf.Max(sg.a.y, sg.b.y) + r < minZ || Mathf.Min(sg.a.y, sg.b.y) - r > maxZ) continue;
                            tmp.Add(sg);
                        }
                    }
            }
            count = tmp.Count;
            var arr = new NativeArray<RiverSeg>(Mathf.Max(1, count), alloc);
            for (int i = 0; i < count; i++) arr[i] = tmp[i];
            return arr;
        }

        /// <summary>
        /// Отрезки, середина которых лежит в прямоугольнике [min, max). Каждый отрезок принадлежит ровно одному чанку,
        /// поэтому лента воды не дублируется и не имеет швов по границам чанков.
        /// </summary>
        public int CollectMidpointsIn(float minX, float minZ, float maxX, float maxZ, List<RiverSeg> dst)
        {
            int added = 0;
            if (!enabled || !hasBox) return 0;
            int bx0 = Mathf.FloorToInt(minX / Bucket), bx1 = Mathf.FloorToInt(maxX / Bucket);
            int bz0 = Mathf.FloorToInt(minZ / Bucket), bz1 = Mathf.FloorToInt(maxZ / Bucket);
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (!buckets.TryGetValue(new int2(bx, bz), out var lst)) continue;
                    for (int i = 0; i < lst.Count; i++)
                    {
                        float2 m = (lst[i].a + lst[i].b) * 0.5f;
                        if (m.x >= minX && m.x < maxX && m.y >= minZ && m.y < maxZ) { dst.Add(lst[i]); added++; }
                    }
                }
            return added;
        }
    }
}
