using Unity.Collections;
using Unity.Mathematics;

namespace LowPolyLand
{
    /// <summary>
    /// Всё, что мир знает о вертикали (x, z). Это ЕДИНСТВЕННЫЙ источник правды: поверхностные чанки любого LOD,
    /// подземные блоки, деревья, копание, спавн объектов и запросы высоты берут данные только отсюда.
    /// </summary>
    public struct Column
    {
        /// <summary>Рельеф без рек.</summary>
        public float natural;
        /// <summary>Итоговая высота поверхности (с руслами и берегами).</summary>
        public float height;
        /// <summary>Река в этой точке: уровень воды, маска русла, течение.</summary>
        public RiverSample river;
    }

    /// <summary>
    /// Мир — чистая функция (seed, x, z): результат НЕ зависит от того, каким чанком, на каком LOD и
    /// с каким набором отрезков рек его считают. Это главное свойство, которое гарантирует отсутствие швов.
    /// Для этого вклад каждого отрезка реки считается независимо, а вклады объединяются коммутативно (min/max).
    /// </summary>
    public static class WorldField
    {
        const float BankMin = 3.5f;

        /// <summary>Максимальный радиус влияния отрезка реки шириной w (русло + берег). Верхняя оценка.</summary>
        public static float InfluenceRadius(float width)
        {
            return 0.5f * width * 1.6f + 17f;
        }

        public static Column Sample(float x, float z, in NoiseParams n, NativeArray<RiverSeg> segs, int segCount)
        {
            float natural = LowPolyNoise.NaturalHeight(x, z, n);
            var col = new Column { natural = natural, height = natural };
            if (segCount > 0) ApplyRivers(ref col, new float2(x, z), n, segs, segCount);
            return col;
        }

        public static float Height(float x, float z, in NoiseParams n, NativeArray<RiverSeg> segs, int segCount)
        {
            return Sample(x, z, n, segs, segCount).height;
        }

        /// <summary>
        /// Русло и берега. Каждый отрезок даёт поправку к высоте (дельту), равную нулю на внешнем краю берега.
        /// Углубление берётся как минимум из всех дельт, насыпь берега — как максимум: порядок отрезков не важен,
        /// поэтому любой набор, содержащий все отрезки с влиянием на точку, даёт один и тот же результат.
        /// </summary>
        static void ApplyRivers(ref Column col, float2 p, in NoiseParams n, NativeArray<RiverSeg> segs, int count)
        {
            float h = col.natural;
            float dMin = 0f, dMax = 0f;
            float bestMask = 0f, bestS = float.MaxValue, bestW = 0f, bestSlope = 0f;
            float2 bestFlow = float2.zero;
            float depthK = n.riverDepth / 1.8f;

            for (int i = 0; i < count; i++)
            {
                RiverSeg s = segs[i];
                float2 ab = s.b - s.a;
                float ab2 = math.dot(ab, ab);
                float t = math.saturate(math.dot(p - s.a, ab) / math.max(1e-4f, ab2));
                float d = math.length(p - (s.a + ab * t));
                float w = math.lerp(s.wa, s.wb, t);
                float half = 0.5f * w;
                if (d >= 1.6f * half + 17f) continue;               // дальше верхней оценки влияния

                float S = math.lerp(s.sa, s.sb, t);
                float B = math.max(0.55f * half, BankMin) + 0.45f * math.clamp(h - S, 0f, 30f);
                if (d >= half + B) continue;

                float target, mask;
                if (d < half)
                {
                    float depth = math.clamp(0.6f + 0.09f * w, 0.6f, 3f) * depthK;
                    float u = d / half;
                    target = S - depth * (1f - u * u);
                    mask = 1f;
                }
                else
                {
                    float e = (d - half) / B;
                    float tt = math.smoothstep(0f, 1f, e);
                    float lift = math.smoothstep(S - 1f, S + 0.2f, h);
                    float bank = math.lerp(h, math.max(h, S + 0.4f), lift);
                    bank = math.lerp(bank, h, math.smoothstep(0.55f, 1f, e));   // насыпь плавно сходит на нет у внешнего края
                    target = math.lerp(S, bank, tt);
                    mask = 1f - tt;
                }

                float delta = target - h;
                if (delta < dMin) dMin = delta;
                if (delta > dMax) dMax = delta;

                if (mask > 0f && (mask > bestMask || (mask == bestMask && (S < bestS || (S == bestS && w > bestW)))))
                {
                    float len = math.max(1e-3f, math.sqrt(ab2));
                    bestMask = mask; bestS = S; bestW = w;
                    bestSlope = math.abs(s.sa - s.sb) / len;
                    bestFlow = ab / len;
                }
            }

            col.height = h + dMin + dMax;
            if (bestMask > 0f)
            {
                col.river = new RiverSample
                {
                    surface = bestS,
                    mask = bestMask,
                    slope = bestSlope,
                    width = bestW,
                    flow = bestFlow
                };
            }
        }
    }
}
