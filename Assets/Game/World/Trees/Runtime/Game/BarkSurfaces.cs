using UnityEngine;

namespace SolarpunkTrees
{
    /// <summary>
    /// Tileable PBR bark, one layer per species. The patterns and noise are the same as in the
    /// SolarpunkChopping module (ChopSurfaces.Bark), so a standing trunk and its fallen logs match.
    /// The two copies are independent on purpose: change both if you change a pattern.
    /// Packed layer: r = shade / 2 (albedo = vertex colour * r * 2), gb = tangent normal xy, a = smoothness.
    /// </summary>
    public static class BarkSurfaces
    {
        /// <summary>One bark tile covers this many metres in both directions.</summary>
        public const float Tile = 1.02f;
        public const int Size = 256;

        private enum Pattern { Strokes, Birch, Rings, Lenticels, Plates, Scales, Fine }

        // indexed by TreeSpecies
        private static readonly Pattern[] Patterns =
            { Pattern.Strokes, Pattern.Birch, Pattern.Plates, Pattern.Scales, Pattern.Fine, Pattern.Lenticels, Pattern.Rings };

        private sealed class Maps
        {
            public int size;
            public Color32[] albedo, normal, mask;
        }

        private static Color32[][] _layers;
        private static readonly object Gate = new object();

        public static Color32[][] Layers
        {
            get
            {
                lock (Gate)
                {
                    if (_layers != null) return _layers;
                    var layers = new Color32[TreeSettings.SpeciesCount][];
                    for (int s = 0; s < layers.Length; s++) layers[s] = Pack(Patterns[s]);
                    return _layers = layers;
                }
            }
        }

        private static Color32[] Pack(Pattern pattern)
        {
            // every pattern is a multiple of the bark colour, so painting it mid grey yields the shade
            var maps = Paint(pattern, new Color(0.5f, 0.5f, 0.5f), Size);
            var packed = new Color32[Size * Size];
            for (int i = 0; i < packed.Length; i++)
                packed[i] = new Color32(maps.albedo[i].r, maps.normal[i].r, maps.normal[i].g, maps.mask[i].a);
            return packed;
        }

        // ------------------------------------------------------------------ noise

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
            }
        }

        private static int Wrap(int v, int period) => ((v % period) + period) % period;
        private static float Ease(float t) => t * t * (3f - 2f * t);
        private static float Step(float a, float b, float x) => Ease(Mathf.Clamp01((x - a) / (b - a)));
        private static float Frac(float x) => x - Mathf.Floor(x);

        /// <summary>Value noise on u, v in 0..1 that repeats after px by py cells.</summary>
        private static float Noise(float u, float v, int px, int py, int seed)
        {
            float x = u * px, y = v * py;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = Ease(x - ix), fy = Ease(y - iy);
            int x0 = Wrap(ix, px), x1 = Wrap(ix + 1, px), y0 = Wrap(iy, py), y1 = Wrap(iy + 1, py);
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Fbm(float u, float v, int px, int py, int seed) =>
            Noise(u, v, px, py, seed) * 0.57f + Noise(u, v, px * 2, py * 2, seed + 1) * 0.29f + Noise(u, v, px * 4, py * 4, seed + 2) * 0.14f;

        /// <summary>Tileable cells. Returns distance to the border between the two nearest points.</summary>
        private static float Cells(float u, float v, int cu, int cv, int seed, out float id, out float localY)
        {
            float x = u * cu, y = v * cv;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float first = 9f, second = 9f;
            id = 0f;
            localY = 0f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int wx = Wrap(ix + i, cu), wy = Wrap(iy + j, cv);
                    float dx = ix + i + 0.15f + Hash(wx, wy, seed) * 0.7f - x;
                    float dy = iy + j + 0.15f + Hash(wx, wy, seed + 9) * 0.7f - y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < first)
                    {
                        second = first;
                        first = d;
                        id = Hash(wx, wy, seed + 23);
                        localY = -dy;
                    }
                    else if (d < second) second = d;
                }
            return second - first;
        }

        // ------------------------------------------------------------------ helpers

        private static Color Shade(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);

        private struct Canvas
        {
            public readonly int size;
            public readonly float[] height, smooth, occlusion;
            public readonly Color32[] albedo;

            public Canvas(int size)
            {
                this.size = size;
                height = new float[size * size];
                smooth = new float[size * size];
                occlusion = new float[size * size];
                albedo = new Color32[size * size];
            }

            public void Set(int i, Color colour, float h, float smoothness, float ao)
            {
                albedo[i] = colour;
                height[i] = h;
                smooth[i] = smoothness;
                occlusion[i] = ao;
            }

            /// <param name="depth">Height of one unit of the height field, as a share of the tile.</param>
            public Maps Finish(float depth, bool tiles)
            {
                var maps = new Maps
                {
                    size = size, albedo = albedo,
                    normal = new Color32[size * size], mask = new Color32[size * size]
                };
                float k = size * 0.5f * depth;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int l = tiles ? Wrap(x - 1, size) : Mathf.Max(0, x - 1), r = tiles ? Wrap(x + 1, size) : Mathf.Min(size - 1, x + 1);
                        int d = tiles ? Wrap(y - 1, size) : Mathf.Max(0, y - 1), u = tiles ? Wrap(y + 1, size) : Mathf.Min(size - 1, y + 1);
                        float sx = (height[y * size + r] - height[y * size + l]) * k;
                        float sy = (height[u * size + x] - height[d * size + x]) * k;
                        float len = Mathf.Sqrt(sx * sx + sy * sy + 1f);
                        int i = y * size + x;
                        maps.normal[i] = new Color(-sx / len * 0.5f + 0.5f, -sy / len * 0.5f + 0.5f, 1f / len * 0.5f + 0.5f, 1f);
                        maps.mask[i] = new Color(0f, Mathf.Clamp01(occlusion[i]), 0f, Mathf.Clamp01(smooth[i]));
                    }
                return maps;
            }
        }

        // ------------------------------------------------------------------ pattern

        private static Maps Paint(Pattern pattern, Color bark, int size)
        {
            var c = new Canvas(size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float grain = Fbm(u, v, 24, 24, 3) - 0.5f;
                    float tone = Fbm(u, v, 3, 3, 8) - 0.5f;
                    Color colour;
                    float h, smoothness, ao = 1f;
                    switch (pattern)
                    {
                        case Pattern.Birch:
                        {
                            float streak = Fbm(u, v, 3, 28, 12) - 0.5f;
                            h = 0.6f + grain * 0.15f + streak * 0.2f;
                            colour = Shade(bark, 1f + streak * 0.16f + tone * 0.1f);
                            smoothness = 0.34f;
                            // lenticels: thin dark dashes; patches: a few rough dark scars
                            int cx = Mathf.FloorToInt(u * 4f), cy = Mathf.FloorToInt(v * 14f);
                            if (Hash(cx, cy, 31) < 0.45f)
                            {
                                float dx = (Frac(u * 4f) - 0.5f) / (0.22f + Hash(cx, cy, 32) * 0.24f);
                                float dy = (Frac(v * 14f) - 0.5f) / 0.2f;
                                float dash = 1f - Step(0.6f, 1.1f, dx * dx + dy * dy);
                                colour = Color.Lerp(colour, Shade(bark, 0.25f), dash);
                                h -= dash * 0.3f;
                                smoothness -= dash * 0.2f;
                            }
                            Cells(u + grain * 0.04f, v + grain * 0.05f, 3, 3, 41, out float id, out float ly);
                            float scar = id < 0.16f ? Step(0.35f, 0.6f, Fbm(u, v, 9, 12, 44) + 0.15f - Mathf.Abs(ly) * 0.5f) : 0f;
                            colour = Color.Lerp(colour, Shade(bark, 0.2f + grain * 0.2f), scar);
                            h -= scar * 0.25f;
                            smoothness = Mathf.Lerp(smoothness, 0.08f, scar);
                            break;
                        }
                        case Pattern.Rings:
                        {
                            float t = Frac(v * 3f + (Noise(u, v, 6, 3, 5) - 0.5f) * 0.14f);
                            float ridge = t < 0.12f ? t / 0.12f : 1f - (t - 0.12f) * 0.55f;
                            float fibre = Noise(u, v, 56, 7, 17) - 0.5f;
                            h = ridge * 0.8f + fibre * 0.3f;
                            float seam = 1f - Step(0.02f, 0.14f, t);
                            colour = Shade(bark, (0.82f + ridge * 0.3f + fibre * 0.35f + tone * 0.15f) * (1f - seam * 0.4f));
                            smoothness = 0.14f;
                            ao = 1f - seam * 0.45f;
                            break;
                        }
                        case Pattern.Lenticels:
                        {
                            float band = Fbm(u, v, 2, 12, 21) - 0.5f;
                            h = 0.45f + band * 0.25f + grain * 0.1f;
                            colour = Shade(bark, 1f + band * 0.3f + tone * 0.12f);
                            smoothness = 0.44f + band * 0.12f;
                            int cx = Mathf.FloorToInt(u * 4f), cy = Mathf.FloorToInt(v * 17f);
                            if (Hash(cx, cy, 51) < 0.5f)
                            {
                                float dx = (Frac(u * 4f) - 0.5f) / (0.2f + Hash(cx, cy, 52) * 0.27f);
                                float dy = (Frac(v * 17f) - 0.5f) / 0.22f;
                                float dash = 1f - Step(0.55f, 1.1f, dx * dx + dy * dy);
                                colour = Color.Lerp(colour, Shade(bark, 1.42f), dash);
                                h += dash * 0.45f;
                                smoothness -= dash * 0.2f;
                            }
                            break;
                        }
                        default:
                        {
                            // furrowed, plated, scaled or fine: elongated cells separated by grooves
                            int cu = 9, cv = 2;
                            float groove = 0.36f;
                            if (pattern == Pattern.Plates) { cu = 6; cv = 3; groove = 0.22f; }
                            else if (pattern == Pattern.Scales) { cu = 11; cv = 11; groove = 0.3f; }
                            else if (pattern == Pattern.Fine) { cu = 15; cv = 3; groove = 0.34f; }
                            float wu = u + (Fbm(u, v, 4, 4, 61) - 0.5f) * 0.09f, wv = v + (Fbm(u, v, 5, 5, 62) - 0.5f) * 0.07f;
                            float edge = Cells(wu, wv, cu, cv, 71, out float id, out float ly);
                            float plate = Step(0.02f, groove, edge);
                            float flake = Fbm(u, v, 12, 36, 73) - 0.5f;
                            h = plate * (0.78f + flake * 0.45f + (pattern == Pattern.Scales ? -ly * 0.35f : 0f)) + grain * 0.14f;
                            float light = Mathf.Lerp(0.5f, 1.08f + (id - 0.5f) * 0.34f, plate) + flake * 0.3f * plate + grain * 0.22f + tone * 0.14f;
                            colour = Shade(bark, light);
                            smoothness = 0.06f + plate * 0.14f;
                            ao = Mathf.Lerp(0.45f, 1f, plate);
                            break;
                        }
                    }
                    c.Set(y * size + x, colour, h, smoothness, ao);
                }
            return c.Finish(pattern == Pattern.Birch || pattern == Pattern.Lenticels ? 0.012f : 0.04f, true);
        }
    }
}
