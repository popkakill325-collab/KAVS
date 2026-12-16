using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>
    /// Водная поверхность рек. Строится прямо по отрезкам русла (а не по сетке рельефа), поэтому:
    /// не зависит от LOD земли, не имеет трещин между чанками разного LOD, повторяет ровно ту же геометрию русла,
    /// что вырезает WorldField (то же положение, ширина и уровень воды). Края ленты скрывает берег и глубина в шейдере.
    /// </summary>
    public static class RiverMesher
    {
        const int CapSteps = 8;

        /// <summary>Заполняет списки вершин/цветов/индексов в координатах относительно origin. Возвращает число отрезков.</summary>
        public static int Build(List<RiverSeg> segs, float2 origin, List<Vector3> verts, List<Color32> cols, List<int> tris,
                                out Vector3 bmin, out Vector3 bmax)
        {
            verts.Clear(); cols.Clear(); tris.Clear();
            bmin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            bmax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            int used = 0;

            for (int i = 0; i < segs.Count; i++)
            {
                RiverSeg s = segs[i];
                if (math.max(s.sa, s.sb) <= 0.05f) continue;     // устье уже в море: там работает морская плоскость

                float2 ab = s.b - s.a;
                float len = math.max(1e-3f, math.length(ab));
                float2 dir = ab / len;
                float slope = math.abs(s.sa - s.sb) / len;
                float spd = math.clamp(0.35f + slope * 8f, 0.35f, 1f);
                byte fr = (byte)(math.saturate(dir.x * spd * 0.5f + 0.5f) * 255f);
                byte fg = (byte)(math.saturate(dir.y * spd * 0.5f + 0.5f) * 255f);
                byte rapid = (byte)(math.saturate(slope * 14f) * 255f);
                Color32 edge = new Color32(fr, fg, 0, rapid);
                Color32 mid = new Color32(fr, fg, 128, rapid);

                float ha = 0.5f * s.wa, hb = 0.5f * s.wb;
                float2 al = s.a - s.na * ha, ar = s.a + s.na * ha;
                float2 bl = s.b - s.nb * hb, br = s.b + s.nb * hb;

                int v0 = verts.Count;
                Add(verts, cols, al, s.sa, origin, edge, ref bmin, ref bmax);   // 0
                Add(verts, cols, s.a, s.sa, origin, mid, ref bmin, ref bmax);   // 1
                Add(verts, cols, ar, s.sa, origin, edge, ref bmin, ref bmax);   // 2
                Add(verts, cols, bl, s.sb, origin, edge, ref bmin, ref bmax);   // 3
                Add(verts, cols, s.b, s.sb, origin, mid, ref bmin, ref bmax);   // 4
                Add(verts, cols, br, s.sb, origin, edge, ref bmin, ref bmax);   // 5
                Quad(tris, v0 + 0, v0 + 3, v0 + 4, v0 + 1);
                Quad(tris, v0 + 1, v0 + 4, v0 + 5, v0 + 2);
                used++;

                float2 n = new float2(-dir.y, dir.x);
                if ((s.flags & 2) != 0) Cap(verts, cols, tris, s.b, dir, n, hb, s.sb, origin, mid, edge, ref bmin, ref bmax);
                if ((s.flags & 1) != 0) Cap(verts, cols, tris, s.a, -dir, -n, ha, s.sa, origin, mid, edge, ref bmin, ref bmax);
            }
            return used;
        }

        static void Add(List<Vector3> verts, List<Color32> cols, float2 p, float y, float2 origin, Color32 c,
                        ref Vector3 bmin, ref Vector3 bmax)
        {
            var v = new Vector3(p.x - origin.x, y, p.y - origin.y);
            verts.Add(v); cols.Add(c);
            if (v.x < bmin.x) bmin.x = v.x; if (v.y < bmin.y) bmin.y = v.y; if (v.z < bmin.z) bmin.z = v.z;
            if (v.x > bmax.x) bmax.x = v.x; if (v.y > bmax.y) bmax.y = v.y; if (v.z > bmax.z) bmax.z = v.z;
        }

        static void Quad(List<int> tris, int a, int b, int c, int d)
        {
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(a); tris.Add(c); tris.Add(d);
        }

        /// <summary>Полукруг на конце русла: русло заканчивается круглой лункой радиуса в половину ширины, вода должна её закрыть.</summary>
        static void Cap(List<Vector3> verts, List<Color32> cols, List<int> tris, float2 p, float2 fwd, float2 side, float radius, float y,
                        float2 origin, Color32 mid, Color32 edge, ref Vector3 bmin, ref Vector3 bmax)
        {
            int c0 = verts.Count;
            Add(verts, cols, p, y, origin, mid, ref bmin, ref bmax);
            for (int k = 0; k <= CapSteps; k++)
            {
                float th = math.PI * k / CapSteps;
                float2 q = p + (side * math.cos(th) + fwd * math.sin(th)) * radius;
                Add(verts, cols, q, y, origin, edge, ref bmin, ref bmax);
            }
            for (int k = 0; k < CapSteps; k++)
            {
                tris.Add(c0); tris.Add(c0 + 1 + k); tris.Add(c0 + 2 + k);
            }
        }
    }
}
