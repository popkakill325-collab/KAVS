using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using LowPolyLand;

public static class Program
{
    public static void Main()
    {
        foreach (float ws in new[] { 1f, 2.5f })
        {
            var shape = new TerrainNoise(); shape.riverWidthScale = ws;
            var np = shape.ToParams(1337);
            var rn = new RiverNetwork(); rn.Configure(np); rn.Request(0f, 0f, 1000f, true);
            const float C = 64f;
            int chunksWith = 0, chunksSkipped = 0, verts = 0, centerAbove = 0, edgeFloat = 0, edgeBuried = 0, dupSeg = 0, segTotal = 0;
            double worstCenterAbove = 0, worstFloat = 0;
            var seen = new HashSet<(float, float)>();
            for (int cz = -30; cz <= 30; cz++)
            for (int cx = -30; cx <= 30; cx++)
            {
                var list = new List<RiverSeg>();
                if (rn.CollectMidpointsIn(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, list) == 0) continue;
                chunksWith++;
                foreach (var sg in list) { segTotal++; if (!seen.Add((sg.a.x, sg.a.y))) dupSeg++; }
                var v = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
                int used = RiverMesher.Build(list, new float2(cx * C, cz * C), v, c, t, out var bmin, out var bmax);
                if (used == 0) { chunksSkipped++; continue; }
                var segs = rn.Gather(cx * C, cz * C, (cx + 1) * C, (cz + 1) * C, Allocator.Temp, out int sc);
                for (int i = 0; i < v.Count; i++)
                {
                    verts++;
                    float wx = v[i].x + cx * C, wz = v[i].z + cz * C, S = v[i].y;
                    float h = WorldField.Height(wx, wz, np, segs, sc);
                    bool centerVertex = c[i].b == 128;
                    if (centerVertex)
                    {
                        if (h > S + 0.05f) { centerAbove++; worstCenterAbove = Math.Max(worstCenterAbove, h - S); }
                    }
                    else if (c[i].b == 0)
                    {
                        if (h < S - 0.35f) { edgeFloat++; worstFloat = Math.Max(worstFloat, S - h); }
                        else if (h > S + 1.5f) edgeBuried++;
                    }
                }
                segs.Dispose();
            }
            Console.WriteLine("width x" + ws + ": chunks with river=" + chunksWith + " segments=" + segTotal + " (drawn twice: " + dupSeg + ") vertices=" + verts);
            Console.WriteLine("   center vertices with terrain above water: " + centerAbove + " (worst " + worstCenterAbove.ToString("0.00") + " m)");
            Console.WriteLine("   edge vertices where water would hang >35 cm above ground: " + edgeFloat + " (worst " + worstFloat.ToString("0.00") + " m), edge buried >1.5m: " + edgeBuried);
        }
    }
}
