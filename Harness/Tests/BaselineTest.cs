using System;
using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using LowPolyLand;

public static class Program
{
    public static void Main()
    {
        var shape = new TerrainNoise(); float ws = 1f; var env = Environment.GetEnvironmentVariable("WS"); if (env != null) ws = float.Parse(env, System.Globalization.CultureInfo.InvariantCulture); shape.riverWidthScale = ws; Console.WriteLine("riverWidthScale=" + ws);
        var np = shape.ToParams(1337);
        var rn = new RiverNetwork();
        rn.Configure(np);
        var sw = Stopwatch.StartNew();
        rn.Request(0f, 0f, 14 * 64 + 64, true);
        Console.WriteLine("rivers=" + rn.Rivers + " trace ms=" + sw.ElapsedMilliseconds);

        const float C = 64f;
        // 1) ищем чанки с реками
        int found = 0, mismatchChunks = 0, tested = 0;
        double worstEdge = 0; int2 worstChunk = default;
        for (int cz = -25; cz <= 25; cz++)
        for (int cx = -25; cx <= 25; cx++)
        {
            var segsA = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Temp, out int na);
            if (na == 0) { segsA.Dispose(); continue; }
            found++;
            // соседний чанк справа: сравниваем высоты вдоль общего ребра x = (cx+1)*C, каждый чанк со своим набором отрезков
            var segsB = rn.Gather((cx + 1) * C, cz * C, (cx + 2) * C, (cz + 1) * C, Allocator.Temp, out int nb);
            double edgeMax = 0;
            for (int i = 0; i <= 64; i++)
            {
                float x = (cx + 1) * C, z = cz * C + i;
                float hA = LowPolyNoise.HeightRivers(x, z, np, segsA, na);
                float hB = LowPolyNoise.HeightRivers(x, z, np, segsB, nb);
                edgeMax = Math.Max(edgeMax, Math.Abs(hA - hB));
            }
            tested++;
            if (edgeMax > 1e-3) { mismatchChunks++; if (edgeMax > worstEdge) { worstEdge = edgeMax; worstChunk = new int2(cx, cz); } }
            segsA.Dispose(); segsB.Dispose();
        }
        Console.WriteLine("chunks with rivers=" + found + " edges tested=" + tested + " edges with height mismatch>1mm=" + mismatchChunks + " worst=" + worstEdge.ToString("0.000") + " m at " + worstChunk.x + "," + worstChunk.y);

        // 2) зависимость от окна выборки: высота в точке с узким окном и с широким
        var rnd = new Unity.Mathematics.Random(12345);
        int bad = 0, total = 0; double worst = 0;
        for (int k = 0; k < 4000; k++)
        {
            float x = rnd.NextFloat(-1600f, 1600f), z = rnd.NextFloat(-1600f, 1600f);
            int cx = (int)Math.Floor(x / C), cz = (int)Math.Floor(z / C);
            var sNarrow = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Temp, out int n1);
            var sWide = rn.Gather(x - 1500f, z - 1500f, x + 1500f, z + 1500f, Allocator.Temp, out int n2);
            if (n1 == 0 && n2 == 0) { sNarrow.Dispose(); sWide.Dispose(); continue; }
            total++;
            float h1 = LowPolyNoise.HeightRivers(x, z, np, sNarrow, n1);
            float h2 = LowPolyNoise.HeightRivers(x, z, np, sWide, n2);
            double d = Math.Abs(h1 - h2);
            if (d > 1e-3) { bad++; worst = Math.Max(worst, d); }
            sNarrow.Dispose(); sWide.Dispose();
        }
        // 3) окрестности самых широких отрезков (устья и озёра)
        {
            var big = rn.Gather(-26000, -26000, 26000, 26000, Allocator.Temp, out int nall);
            int cand = 0, badW = 0; double worstW = 0; float maxW = 0;
            var rnd2 = new Unity.Mathematics.Random(777);
            for (int i = 0; i < nall; i++) { var sg = big[i]; maxW = Math.Max(maxW, Math.Max(sg.wa, sg.wb)); }
            Console.WriteLine("segments=" + nall + " max width=" + maxW.ToString("0.0") + " m");
            for (int i = 0; i < nall; i++)
            {
                var sg = big[i];
                if (Math.Max(sg.wa, sg.wb) < 40f) continue;
                for (int k = 0; k < 20; k++)
                {
                    float2 mid = (sg.a + sg.b) * 0.5f;
                    float x = mid.x + rnd2.NextFloat(-90f, 90f), z = mid.y + rnd2.NextFloat(-90f, 90f);
                    int cx = (int)Math.Floor(x / C), cz = (int)Math.Floor(z / C);
                    var sN = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Temp, out int n1);
                    var sW = rn.Gather(x - 1500f, z - 1500f, x + 1500f, z + 1500f, Allocator.Temp, out int n2);
                    cand++;
                    double d = Math.Abs(LowPolyNoise.HeightRivers(x, z, np, sN, n1) - LowPolyNoise.HeightRivers(x, z, np, sW, n2));
                    if (d > 1e-3) { badW++; worstW = Math.Max(worstW, d); }
                    sN.Dispose(); sW.Dispose();
                }
            }
            Console.WriteLine("near wide river parts: points=" + cand + " window-dependent=" + badW + " worst=" + worstW.ToString("0.00") + " m");
            big.Dispose();
        }
        Console.WriteLine("window-dependence: points with rivers nearby=" + total + " height differs between chunk-window and wide-window=" + bad + " worst=" + worst.ToString("0.000") + " m");
    }
}
