using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>
    /// One PBR map set. albedo is sRGB. normal is a tangent space map. mask follows the URP Lit layout:
    /// R metallic (always 0), G occlusion, A smoothness. Row 0 is the bottom row, as in Texture2D.
    /// </summary>
    public sealed class PbrMaps
    {
        public int size;
        public Color32[] albedo, normal, mask;
    }

    /// <summary>Procedural, tileable surfaces. Pure data, so it also runs in the editor bake.</summary>
    public static class ChopSurfaces
    {
        /// <summary>One bark tile covers this many metres in both directions.</summary>
        public const float Tile = 1.02f;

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
            public PbrMaps Finish(float depth, bool tiles)
            {
                var maps = new PbrMaps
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

        // ------------------------------------------------------------------ surfaces

        public static PbrMaps Bark(TreeProfile p, int size)
        {
            var c = new Canvas(size);
            Color bark = p.bark;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float grain = Fbm(u, v, 24, 24, 3) - 0.5f;
                    float tone = Fbm(u, v, 3, 3, 8) - 0.5f;
                    Color colour;
                    float h, smoothness, ao = 1f;
                    switch (p.barkPattern)
                    {
                        case BarkPattern.Birch:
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
                        case BarkPattern.Rings:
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
                        case BarkPattern.Lenticels:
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
                            if (p.barkPattern == BarkPattern.Plates) { cu = 6; cv = 3; groove = 0.22f; }
                            else if (p.barkPattern == BarkPattern.Scales) { cu = 11; cv = 11; groove = 0.3f; }
                            else if (p.barkPattern == BarkPattern.Fine) { cu = 15; cv = 3; groove = 0.34f; }
                            float wu = u + (Fbm(u, v, 4, 4, 61) - 0.5f) * 0.09f, wv = v + (Fbm(u, v, 5, 5, 62) - 0.5f) * 0.07f;
                            float edge = Cells(wu, wv, cu, cv, 71, out float id, out float ly);
                            float plate = Step(0.02f, groove, edge);
                            float flake = Fbm(u, v, 12, 36, 73) - 0.5f;
                            h = plate * (0.78f + flake * 0.45f + (p.barkPattern == BarkPattern.Scales ? -ly * 0.35f : 0f)) + grain * 0.14f;
                            float light = Mathf.Lerp(0.5f, 1.08f + (id - 0.5f) * 0.34f, plate) + flake * 0.3f * plate + grain * 0.22f + tone * 0.14f;
                            colour = Shade(bark, light);
                            smoothness = 0.06f + plate * 0.14f;
                            ao = Mathf.Lerp(0.45f, 1f, plate);
                            break;
                        }
                    }
                    c.Set(y * size + x, colour, h, smoothness, ao);
                }
            return c.Finish(p.barkPattern == BarkPattern.Birch || p.barkPattern == BarkPattern.Lenticels ? 0.012f : 0.04f, true);
        }

        /// <summary>Sawn cross section. The bark rim reaches the circle inscribed in the texture.</summary>
        public static PbrMaps EndGrain(TreeProfile p, int size)
        {
            var c = new Canvas(size);
            bool palm = p.barkPattern == BarkPattern.Rings;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float dx = u - 0.5f, dy = v - 0.5f;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float turn = Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 0.5f;
                    float wobble = (Fbm(turn, radius * 0.5f, 7, 4, 81) - 0.5f) * 0.11f * Mathf.Clamp01(radius * 1.6f);
                    float r = radius + wobble;
                    float grain = Fbm(u, v, 40, 40, 83) - 0.5f;
                    // saw marks: parallel strokes across the whole face
                    float saw = Mathf.Sin((u * 0.92f + v * 0.39f) * 150f + Noise(u, v, 8, 8, 85) * 7f);

                    Color colour;
                    float h = 0.5f + saw * 0.05f + grain * 0.08f, smoothness = 0.2f + grain * 0.1f, ao = 1f;
                    if (radius > 0.9f)
                    {
                        colour = Shade(p.bark, 0.9f + grain * 0.6f);
                        h = 0.55f + grain * 0.5f;
                        smoothness = 0.08f;
                    }
                    else if (radius > 0.855f) colour = Color.Lerp(p.core, p.bark, 0.4f);
                    else if (palm)
                    {
                        // palms have no growth rings: pale pith full of dark fibre ends
                        Cells(u, v, 26, 26, 87, out float id, out _);
                        float dot = id < 0.35f ? Step(0.45f, 0.75f, Noise(u, v, 52, 52, 88)) : 0f;
                        colour = Color.Lerp(Shade(p.sapwood, 1f + grain * 0.2f + saw * 0.03f), p.core, dot * 0.8f + Step(0.55f, 0.85f, r) * 0.25f);
                        h -= dot * 0.12f;
                    }
                    else
                    {
                        float phase = Frac(r * 9.5f + Noise(u, v, 5, 5, 89) * 0.5f);
                        float late = Mathf.Pow(phase, 3.5f) * (1f - Step(0.93f, 1f, phase));
                        colour = Color.Lerp(p.sapwood, p.ring, late);
                        colour = Color.Lerp(colour, p.core, (1f - Step(0.26f, 0.46f, r)) * 0.55f);
                        if (radius < 0.06f) colour = Shade(p.core, 0.75f);
                        colour = Shade(colour, 1f + grain * 0.14f + saw * 0.028f);
                        h += late * 0.09f;
                        smoothness += late * 0.08f;
                        // drying cracks from the heart
                        for (int k = 0; k < 3; k++)
                        {
                            float at = Hash(k, 1, 91), reach = 0.35f + Hash(k, 2, 91) * 0.4f;
                            float off = Mathf.Abs(Frac(turn - at + wobble * 0.3f + 0.5f) - 0.5f) * Mathf.PI * radius;
                            float width = 0.015f * Mathf.Clamp01((reach - radius) / reach);
                            if (width <= 0f || off >= width) continue;
                            float cut = 1f - off / width;
                            colour = Color.Lerp(colour, Shade(p.core, 0.45f), Mathf.Clamp01(cut * 1.6f));
                            h -= cut * 0.4f;
                            ao = 1f - cut * 0.5f;
                        }
                    }
                    c.Set(y * size + x, colour, h, smoothness, ao);
                }
            return c.Finish(0.025f, false);
        }

        /// <summary>Split face: long grain running along v, with raised splinters.</summary>
        public static PbrMaps SplitGrain(TreeProfile p, int size)
        {
            var c = new Canvas(size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float warp = (Fbm(u, v, 3, 2, 93) - 0.5f) * 0.16f;
                    float phase = Frac((u + warp) * 11f);
                    float late = Mathf.Pow(phase, 4f) * (1f - Step(0.92f, 1f, phase));
                    float splinter = Fbm(u + warp, v, 48, 3, 95) - 0.5f;
                    float tone = Fbm(u, v, 4, 2, 97) - 0.5f;
                    Color colour = Shade(Color.Lerp(p.sapwood, p.ring, late * 0.9f), 1f + splinter * 0.28f + tone * 0.14f);
                    c.Set(y * size + x, colour, 0.5f + splinter * 0.7f - late * 0.12f, 0.24f + late * 0.1f - Mathf.Abs(splinter) * 0.2f, 0.9f + splinter * 0.2f);
                }
            return c.Finish(0.022f, true);
        }
    }
}
