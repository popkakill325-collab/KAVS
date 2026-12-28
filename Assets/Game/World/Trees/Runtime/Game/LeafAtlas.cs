using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    public enum LeafCell { Round, Blossom, Needle, Leaflet }

    /// <summary>
    /// Procedurally painted leaf clusters: four kinds in columns, two variants of each in rows. Every cluster
    /// has a solid heart and a ragged outline. R is a shade multiplier (0.8 = neutral),
    /// A is coverage. Colour comes from vertex colours, so one atlas serves every tree.
    /// </summary>
    public static class LeafAtlas
    {
        public const int CellSize = 256;
        public const int Cells = 4;
        public const int Rows = 2;
        public const int Width = CellSize * Cells, Height = CellSize * Rows;
        public const float Cutoff = 0.5f;
        public const float ShadeScale = 1.25f;

        private static Color32[] _pixels;
        private static readonly object Gate = new object();

        /// <summary>Row 0 is the bottom row, as in Texture2D.</summary>
        public static Color32[] Pixels
        {
            get
            {
                lock (Gate) return _pixels ?? (_pixels = Paint());
            }
        }

        public static Vector4 CellRect(LeafCell cell, int variant) =>
            new Vector4((int)cell / (float)Cells, variant / (float)Rows, 1f / Cells, 1f / Rows);

        public static LeafCell CellOf(TreeSpecies s)
        {
            switch (s)
            {
                case TreeSpecies.Sakura: return LeafCell.Blossom;
                case TreeSpecies.Pine:
                case TreeSpecies.Spruce: return LeafCell.Needle;
                case TreeSpecies.Acacia: return LeafCell.Leaflet;
                default: return LeafCell.Round;
            }
        }

        private static Color32[] Paint()
        {
            var pixels = new Color32[Width * Height];
            var shade = new float[CellSize * CellSize];
            var alpha = new float[CellSize * CellSize];
            for (int slot = 0; slot < Cells * Rows; slot++)
            {
                int cell = slot % Cells, row = slot / Cells;
                for (int i = 0; i < shade.Length; i++) { shade[i] = 0.8f; alpha[i] = 0f; }
                var r = new TreeRandom(4100 + slot * 17);
                var outline = new Vector3(r.Value() * 6.2832f, r.Value() * 6.2832f, r.Value() * 6.2832f);
                Heart(shade, alpha, outline);
                switch ((LeafCell)cell)
                {
                    case LeafCell.Round: Foliage(shade, alpha, r, outline, 40, 105, 0.15f, 0.085f); break;
                    case LeafCell.Blossom: Flowers(shade, alpha, r, outline, 80, 0.052f); break;
                    case LeafCell.Needle: Tufts(shade, alpha, r, outline, 58); break;
                    default: Foliage(shade, alpha, r, outline, 60, 160, 0.12f, 0.046f); break;
                }
                for (int y = 0; y < CellSize; y++)
                    for (int x = 0; x < CellSize; x++)
                    {
                        int i = y * CellSize + x;
                        byte v = (byte)Mathf.RoundToInt(Mathf.Clamp01(shade[i]) * 255f);
                        pixels[(row * CellSize + y) * Width + cell * CellSize + x] =
                            new Color32(v, v, v, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha[i]) * 255f));
                    }
            }
            return pixels;
        }

        /// <summary>Uneven radius of a cluster in the direction a.</summary>
        private static float Outline(Vector3 phase, float a) => 0.31f * (1f + 0.17f * Mathf.Sin(3f * a + phase.x)
            + 0.13f * Mathf.Sin(5f * a + phase.y) + 0.08f * Mathf.Sin(8f * a + phase.z));

        /// <summary>Opaque shadowed middle: gaps between leaves show depth, never the sky.</summary>
        private static void Heart(float[] shade, float[] alpha, Vector3 phase)
        {
            for (int y = 0; y < CellSize; y++)
                for (int x = 0; x < CellSize; x++)
                {
                    float dx = (x + 0.5f) / CellSize - 0.5f, dy = (y + 0.5f) / CellSize - 0.5f;
                    if (Mathf.Sqrt(dx * dx + dy * dy) > Outline(phase, Mathf.Atan2(dy, dx)) * 0.74f) continue;
                    shade[y * CellSize + x] = 0.66f;
                    alpha[y * CellSize + x] = 1f;
                }
        }

        private static Vector2 Polar(float a, float d) => new Vector2(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d);

        /// <summary>Pointed leaves: a ragged fringe first, then a jumble on top.</summary>
        private static void Foliage(float[] shade, float[] alpha, TreeRandom r, Vector3 phase, int fringe, int inner,
                                    float length, float width)
        {
            for (int i = 0; i < fringe; i++)
            {
                float a = (i + r.Signed(0.45f)) * 6.2832f / fringe;
                Leaf(shade, alpha, r, Polar(a, Outline(phase, a) * r.Range(0.82f, 1.05f)), a + r.Signed(0.8f), length, width, 0f);
            }
            for (int i = 0; i < inner; i++)
            {
                float a = r.Value() * 6.2832f, d = Mathf.Sqrt(r.Value());
                // leaves near the top of the cluster catch more light
                Vector2 c = Polar(a, Outline(phase, a) * d * 0.88f);
                Leaf(shade, alpha, r, c, a + r.Signed(1.9f), length, width, (c.y - 0.5f) * 0.18f);
            }
        }

        private static void Leaf(float[] shade, float[] alpha, TreeRandom r, Vector2 c, float angle, float length,
                                 float width, float light)
        {
            float a = length * r.Range(0.75f, 1.2f) * 0.5f, tone = r.Range(0.71f, 0.9f) + light;
            Ellipse(shade, alpha, c, angle, a, width * r.Range(0.8f, 1.15f) * 0.62f, tone, true);
            // midrib
            Ellipse(shade, alpha, c, angle, a * 0.8f, 0.004f, tone + 0.09f, false);
        }

        private static void Flowers(float[] shade, float[] alpha, TreeRandom r, Vector3 phase, int n, float size)
        {
            for (int i = 0; i < n; i++)
            {
                float a = r.Value() * 6.2832f, d = i < n / 3 ? r.Range(0.88f, 1.02f) : Mathf.Sqrt(r.Value()) * 0.9f;
                Vector2 c = Polar(a, Outline(phase, a) * d);
                float spin = r.Value() * 6.2832f, tone = r.Range(0.74f, 0.92f), k = size * r.Range(0.75f, 1.25f);
                for (int p = 0; p < 5; p++)
                {
                    float b = spin + p * 1.2566f;
                    var at = new Vector2(c.x + Mathf.Cos(b) * k * 0.55f, c.y + Mathf.Sin(b) * k * 0.55f);
                    Ellipse(shade, alpha, at, b, k * 0.6f, k * 0.42f, tone, false);
                }
                Ellipse(shade, alpha, c, 0f, k * 0.24f, k * 0.24f, tone * 0.86f, false);
            }
        }

        private static void Tufts(float[] shade, float[] alpha, TreeRandom r, Vector3 phase, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a = r.Value() * 6.2832f, d = i < n / 3 ? r.Range(0.82f, 0.98f) : Mathf.Sqrt(r.Value()) * 0.85f;
                Vector2 c = Polar(a, Outline(phase, a) * d);
                float tone = r.Range(0.71f, 0.9f), up = 1.5708f + r.Signed(0.7f);
                // a fan of needles that opens upward
                for (int p = 0; p < 9; p++)
                {
                    float b = up + (p - 4) * 0.42f + r.Signed(0.18f);
                    var at = new Vector2(c.x + Mathf.Cos(b) * 0.055f, c.y + Mathf.Sin(b) * 0.055f);
                    Ellipse(shade, alpha, at, b, 0.072f, 0.013f, tone + (p % 2) * 0.05f, true);
                }
                Ellipse(shade, alpha, c, 0f, 0.04f, 0.03f, tone * 0.93f, false);
            }
        }

        private static void Ellipse(float[] shade, float[] alpha, Vector2 c, float angle, float a, float b, float tone, bool pointed)
        {
            float cs = Mathf.Cos(angle), sn = Mathf.Sin(angle), reach = Mathf.Max(a, b);
            // keep a clear border so neighbouring cells never bleed into each other
            int lo = 3, hi = CellSize - 4;
            int x0 = Mathf.Clamp((int)((c.x - reach) * CellSize), lo, hi), x1 = Mathf.Clamp((int)((c.x + reach) * CellSize) + 1, lo, hi);
            int y0 = Mathf.Clamp((int)((c.y - reach) * CellSize), lo, hi), y1 = Mathf.Clamp((int)((c.y + reach) * CellSize) + 1, lo, hi);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                        {
                            float dx = (x + (sx + 0.5f) / 3f) / CellSize - c.x, dy = (y + (sy + 0.5f) / 3f) / CellSize - c.y;
                            float u = (dx * cs + dy * sn) / a, v = (-dx * sn + dy * cs) / b;
                            if (pointed ? u * u <= 1f && Mathf.Abs(v) <= 1f - u * u : u * u + v * v <= 1f) hit++;
                        }
                    if (hit == 0) continue;
                    float cover = hit / 9f;
                    int i = y * CellSize + x;
                    shade[i] = Mathf.Lerp(shade[i], tone, alpha[i] < 0.01f ? 1f : cover);
                    alpha[i] = cover + alpha[i] * (1f - cover);
                }
        }
    }
}
