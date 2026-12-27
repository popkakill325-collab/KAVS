using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Mip chain for alpha tested atlases. Each cell's alpha is rescaled per level so the share of texels
    /// passing the cutoff stays constant; without this, canopies thin out and vanish in the distance.
    /// </summary>
    public static class AlphaMips
    {
        public static List<Color32[]> Build(Color32[] level0, int width, int height, int cellsX, int cellsY, int levels = 6)
        {
            var mips = new List<Color32[]> { level0 };
            var target = new float[cellsX * cellsY];
            for (int c = 0; c < target.Length; c++) target[c] = Coverage(level0, width, height, c, cellsX, cellsY, 1f);

            Color32[] previous = level0;
            int w = width, h = height;
            var chain = new List<Color32[]>();
            while (w > 1 || h > 1)
            {
                int nw = Mathf.Max(1, w / 2), nh = Mathf.Max(1, h / 2);
                var next = new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                    {
                        int x1 = Mathf.Min(x * 2 + 1, w - 1), y1 = Mathf.Min(y * 2 + 1, h - 1);
                        Color32 a = previous[y * 2 * w + x * 2], b = previous[y * 2 * w + x1];
                        Color32 c = previous[y1 * w + x * 2], d = previous[y1 * w + x1];
                        next[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) / 4), (byte)((a.g + b.g + c.g + d.g + 2) / 4),
                            (byte)((a.b + b.b + c.b + d.b + 2) / 4), (byte)((a.a + b.a + c.a + d.a + 2) / 4));
                    }
                chain.Add(next);
                previous = next;
                w = nw;
                h = nh;
            }

            w = width;
            h = height;
            for (int level = 0; level < chain.Count; level++)
            {
                w = Mathf.Max(1, w / 2);
                h = Mathf.Max(1, h / 2);
                var mip = (Color32[])chain[level].Clone();
                if (level < levels && w >= cellsX * 4 && h >= cellsY * 4)
                {
                    for (int c = 0; c < target.Length; c++)
                    {
                        float lo = 0.25f, hi = 4f;
                        for (int i = 0; i < 10; i++)
                        {
                            float mid = (lo + hi) * 0.5f;
                            if (Coverage(chain[level], w, h, c, cellsX, cellsY, mid) < target[c]) lo = mid;
                            else hi = mid;
                        }
                        Scale(mip, w, h, c, cellsX, cellsY, (lo + hi) * 0.5f);
                    }
                }
                mips.Add(mip);
            }
            return mips;
        }

        private static float Coverage(Color32[] p, int w, int h, int cell, int cx, int cy, float scale)
        {
            int cw = w / cx, ch = h / cy, ox = cell % cx * cw, oy = cell / cx * ch, hit = 0;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                    if (p[(oy + y) * w + ox + x].a * scale >= 127.5f) hit++;
            return (float)hit / Mathf.Max(1, cw * ch);
        }

        private static void Scale(Color32[] p, int w, int h, int cell, int cx, int cy, float scale)
        {
            int cw = w / cx, ch = h / cy, ox = cell % cx * cw, oy = cell / cx * ch;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int i = (oy + y) * w + ox + x;
                    Color32 c = p[i];
                    c.a = (byte)Mathf.Min(255, Mathf.RoundToInt(c.a * scale));
                    p[i] = c;
                }
        }
    }
}
