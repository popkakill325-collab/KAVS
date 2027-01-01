using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Grows the seven species: a clean, curving, forking trunk under a crown of soft rounded masses.
    /// Entry point is Build(); pure data, safe to call from a worker thread.
    /// </summary>
    public static class ShapeBuilder
    {
        private sealed class Grow
        {
            public TreeShape tree;
            public TreeSettings s;
            public TreeRandom rng;
            public float H, W, R;
            public float side;      // direction of the heavier half of the crown

            public float Jitter(float amount) => 1f + rng.Signed(amount);

            /// <summary>Horizontal offset, wider on the heavy side.</summary>
            public Vector3 Around(float angle, float reach)
            {
                float k = 1f + s.asymmetry * 0.3f * Mathf.Cos(angle - side);
                return TreeMath.Horizontal(angle) * (reach * k);
            }

            public Puff Mass(Vector3 center, float radius, float flat)
            {
                var p = new Puff
                {
                    center = center, radii = new Vector3(radius, radius * flat, radius),
                    phase = rng.Value(), tone = rng.Signed()
                };
                tree.puffs.Add(p);
                return p;
            }

            public Limb Trunk(Vector3 top, Vector3 lean, float topRadius, float curve)
            {
                // two opposed control points give the painted S curve
                float wobble = curve * (0.35f + s.gnarliness);
                Vector3 across = TreeMath.Horizontal(rng.Value() * 6.2832f) * (top.y * 0.22f * wobble);
                var a = new Vector3(0f, -0.15f, 0f);
                var limb = new Limb
                {
                    a = a,
                    b = a + new Vector3(0f, top.y * 0.35f, 0f) + across,
                    c = top - new Vector3(0f, top.y * 0.3f, 0f) - across * 0.7f - lean,
                    d = top, r0 = R, r1 = R * topRadius, level = 0
                };
                tree.limbs.Add(limb);
                return limb;
            }

            /// <summary>Limb leaving parent at t and ending inside a leaf mass.</summary>
            public Limb Reach(Limb parent, float t, Puff to, float radiusScale, int level)
            {
                Vector3 start = parent.Point(t);
                Vector3 end = to.center - new Vector3(0f, to.radii.y * 0.2f, 0f);
                Vector3 delta = end - start;
                float horizontalReach = new Vector3(delta.x, 0f, delta.z).magnitude;
                float distance = delta.magnitude;
                Vector3 direction = distance > 0.0001f ? delta / distance : Vector3.up;

                // Bend in a plane perpendicular to the actual start-to-end direction.
                // The old horizontal-only handles forced every branch to rise, even when its
                // target mass was lower than the attachment. That made downward branches
                // reverse along their chord and form hooked/S-shaped stems.
                Vector3 lateral = TreeMath.Horizontal(rng.Value() * 6.2832f);
                lateral = (lateral - direction * Vector3.Dot(lateral, direction)).normalized;
                if (lateral.sqrMagnitude < 0.5f)
                    lateral = TreeMath.Perpendicular(direction);
                Vector3 kink = lateral * (distance * 0.10f * s.gnarliness);

                float r0 = Mathf.Max(0.05f, parent.Radius(t) * radiusScale);
                var limb = new Limb
                {
                    a = start,
                    b = start + delta * 0.34f + kink,
                    c = end - delta * 0.22f - kink * 0.45f,
                    d = end, r0 = r0, r1 = Mathf.Max(0.03f, r0 * 0.35f),
                    bend0 = parent.Bend(t), bend1 = 0.35f + 0.35f * Mathf.Clamp01(horizontalReach / W),
                    phase = level == 1 ? to.phase : parent.phase, level = level
                };
                limb.parentIndex = tree.limbs.IndexOf(parent);
                limb.parentT = Mathf.Clamp01(t);
                if (limb.parentIndex < 0)
                    throw new InvalidOperationException("A child limb must reference a parent already present in the tree skeleton.");
                tree.limbs.Add(limb);
                return limb;
            }
        }

        public static TreeShape Build(TreeSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var g = new Grow
            {
                s = settings,
                tree = new TreeShape { settings = settings.Clone() },
                rng = new TreeRandom(unchecked(settings.seed * 31 + (int)settings.species * 7919))
            };
            g.side = g.rng.Value() * 6.2832f;
            switch (settings.species)
            {
                case TreeSpecies.Oak: Oak(g); break;
                case TreeSpecies.Birch: Birch(g); break;
                case TreeSpecies.Pine: Pine(g); break;
                case TreeSpecies.Spruce: Spruce(g); break;
                case TreeSpecies.Acacia: Acacia(g); break;
                case TreeSpecies.Sakura: Sakura(g); break;
                case TreeSpecies.Palm: Palm(g); break;
                default: throw new ArgumentOutOfRangeException(nameof(settings), settings.species, "Unknown species");
            }
            ValidateLimbHierarchy(g.tree);
            if (settings.species == TreeSpecies.Palm) MeasurePalm(g.tree, g);
            else Measure(g.tree, g);
            return g.tree;
        }

        /// <summary>Rejects broken skeleton links before any mesh builder consumes the shape.</summary>
        private static void ValidateLimbHierarchy(TreeShape tree)
        {
            if (tree.limbs.Count == 0 || tree.limbs[0] == null || tree.limbs[0].level != 0 || tree.limbs[0].parentIndex != -1)
                throw new InvalidOperationException("Tree skeleton must begin with one unparented trunk.");

            for (int i = 1; i < tree.limbs.Count; i++)
            {
                Limb limb = tree.limbs[i];
                if (limb == null || limb.parentIndex < 0 || limb.parentIndex >= i)
                    throw new InvalidOperationException("Tree limb " + i + " has an invalid or forward parent reference.");
                if (limb.level != tree.limbs[limb.parentIndex].level + 1)
                    throw new InvalidOperationException("Tree limb " + i + " does not follow its parent's skeleton level.");
                if (limb.parentT < 0f || limb.parentT > 1f || float.IsNaN(limb.parentT) || float.IsInfinity(limb.parentT))
                    throw new InvalidOperationException("Tree limb " + i + " has an invalid parent attachment parameter.");
                Vector3 expected = tree.limbs[limb.parentIndex].Point(limb.parentT);
                if ((limb.a - expected).sqrMagnitude > 0.000001f)
                    throw new InvalidOperationException("Tree limb " + i + " does not start at its recorded parent attachment.");
            }
        }

        private static void Size(Grow g, float height, float width, float trunk)
        {
            g.H = height * g.s.height * g.Jitter(0.07f);
            g.W = width * g.s.crownWidth * g.Jitter(0.07f);
            g.R = trunk * g.s.trunkThickness * g.Jitter(0.08f);
        }

        private static void Measure(TreeShape t, Grow g)
        {
            float bottom = float.MaxValue, top = 0f, radius = 0f;
            foreach (var p in t.puffs)
            {
                bottom = Mathf.Min(bottom, p.center.y - p.radii.y);
                top = Mathf.Max(top, p.center.y + p.radii.y);
                radius = Mathf.Max(radius, Mathf.Sqrt(p.center.x * p.center.x + p.center.z * p.center.z) + p.radii.x);
            }
            t.crownBottom = bottom;
            t.crownTop = top;
            t.height = top;
            t.crownRadius = radius;
            t.trunkRadius = g.R;
            t.crownCenter = new Vector3(0f, Mathf.Lerp(bottom, top, 0.4f), 0f);
        }

        private static void MeasurePalm(TreeShape t, Grow g)
        {
            float bottom = float.MaxValue, top = 0f, radius = 0f;
            foreach (var f in t.fronds)
                for (int i = 0; i <= 8; i++)
                {
                    Vector3 p = f.Point(i / 8f);
                    bottom = Mathf.Min(bottom, p.y - f.r0 * 0.4f);
                    top = Mathf.Max(top, p.y + f.r0 * 0.15f);
                    radius = Mathf.Max(radius, Mathf.Sqrt(p.x * p.x + p.z * p.z) + f.r0 * 0.4f);
                }
            t.crownBottom = bottom;
            t.crownTop = top;
            t.height = top;
            t.crownRadius = radius;
            t.trunkRadius = g.R;
            t.crownCenter = t.limbs[0].d;
        }

        // ------------------------------------------------------------------ species

        /// <summary>Coconut palm: a sweeping ringed trunk and three tiers of arching fronds.</summary>
        private static void Palm(Grow g)
        {
            Size(g, 9.5f, 4.8f, 0.3f);
            float H = g.H, W = g.W;
            var lean = TreeMath.Horizontal(g.side) * (H * (0.05f + g.s.asymmetry * 0.2f) * g.Jitter(0.2f));
            var head = new Vector3(0f, H, 0f) + lean;
            var foot = new Vector3(0f, -0.15f, 0f);
            var trunk = new Limb
            {
                a = foot,
                // leaves the ground at a slant, then turns upright
                b = foot + new Vector3(0f, H * 0.3f, 0f) + lean * (0.55f + g.s.gnarliness * 0.35f),
                c = head - new Vector3(0f, H * 0.35f, 0f) - lean * 0.05f,
                d = head, r0 = g.R, r1 = g.R * 0.64f, level = 0
            };
            g.tree.limbs.Add(trunk);

            Tier(g, head, 0, 6, 1.2f, 0.55f, 0.46f, 0.82f);
            Tier(g, head, 1, 9, 0.75f, 0.88f, 0.04f, 1f);
            Tier(g, head, 2, 7, 0.25f, 0.8f, -0.48f, 0.95f);

            g.tree.nuts.Add(new Puff
            {
                center = head + new Vector3(0f, 0.1f, 0f),
                radii = new Vector3(trunk.r1 * 1.35f, 0.55f, trunk.r1 * 1.35f), tone = 2f
            });
            int nuts = 3 + g.rng.Range(0, 4);
            for (int i = 0; i < nuts; i++)
            {
                float a = g.side + i * TreeMath.GoldenAngle;
                float size = g.rng.Range(0.26f, 0.33f) * g.s.trunkThickness;
                g.tree.nuts.Add(new Puff
                {
                    center = head + TreeMath.Horizontal(a) * (trunk.r1 + size * 0.75f)
                             + new Vector3(0f, -g.rng.Range(0.65f, 1.05f), 0f),
                    radii = new Vector3(size, size * 1.18f, size), phase = g.rng.Value()
                });
            }
        }

        private static void Tier(Grow g, Vector3 head, int level, int count, float elevation, float reach, float drop, float size)
        {
            float spin = g.side + level * 0.85f;
            for (int i = 0; i < count; i++)
            {
                float a = spin + i * (6.2832f / count) + g.rng.Signed(0.42f);
                Vector3 h = TreeMath.Horizontal(a);
                float L = g.W * size * g.Jitter(0.22f) * (1f + g.s.asymmetry * 0.15f * Mathf.Cos(a - g.side));
                float end = drop + g.rng.Signed(0.17f);
                Vector3 start = head + h * 0.08f + new Vector3(0f, 0.25f - level * 0.12f, 0f);
                Vector3 tip = start + h * (L * reach) + new Vector3(0f, L * end, 0f);
                g.tree.fronds.Add(new Limb
                {
                    a = start,
                    b = start + (h * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation)
                         + Vector3.Cross(Vector3.up, h) * g.rng.Signed(0.3f)) * (L * 0.42f),
                    c = tip - h * (L * reach * 0.22f) + new Vector3(0f, L * 0.3f, 0f),
                    d = tip, r0 = L * 0.27f, r1 = 0.02f, phase = g.rng.Value(), level = level
                });
            }
        }

        /// <summary>Round dome on a Y shaped trunk.</summary>
        private static void Oak(Grow g)
        {
            Size(g, 10f, 4.9f, 0.46f);
            float H = g.H, W = g.W;
            var lean = TreeMath.Horizontal(g.rng.Value() * 6.2832f) * (H * 0.035f);
            var trunk = g.Trunk(new Vector3(0f, H * 0.3f, 0f) + lean, lean, 0.7f, 0.55f);

            var top = g.Mass(new Vector3(0f, H * 0.77f, 0f) + lean, W * 0.54f * g.Jitter(0.06f), 0.86f);
            int ring = 6;
            float spin = g.side;
            var masses = new Puff[ring];
            for (int i = 0; i < ring; i++)
            {
                float a = spin + i * (6.2832f / ring) + g.rng.Signed(0.22f);
                float y = H * (i % 2 == 0 ? 0.57f : 0.63f) * g.Jitter(0.05f);
                masses[i] = g.Mass(g.Around(a, W * 0.54f) + new Vector3(0f, y, 0f) + lean, W * g.rng.Range(0.4f, 0.47f), 0.82f);
            }
            for (int i = 0; i < 2; i++)
            {
                float a = spin + 1f + i * 3.1f + g.rng.Signed(0.4f);
                g.Mass(g.Around(a, W * 0.34f) + new Vector3(0f, H * 0.76f * g.Jitter(0.04f), 0f) + lean, W * 0.37f, 0.84f);
            }

            var left = g.Reach(trunk, 1f, masses[0], 0.96f, 1);
            var right = g.Reach(trunk, 1f, masses[3], 0.86f, 1);
            g.Reach(left, 0.45f, top, 0.7f, 2);
            g.Reach(left, 0.55f, masses[1], 0.55f, 2);
            g.Reach(left, 0.35f, masses[5], 0.55f, 2);
            g.Reach(right, 0.5f, masses[2], 0.6f, 2);
            g.Reach(right, 0.4f, masses[4], 0.55f, 2);
        }

        /// <summary>Wide, low, layered pink cloud on a strongly curved trunk.</summary>
        private static void Sakura(Grow g)
        {
            Size(g, 8.8f, 6f, 0.46f);
            float H = g.H, W = g.W;
            var lean = TreeMath.Horizontal(g.side + 3.1416f) * (H * 0.06f);
            var trunk = g.Trunk(new Vector3(0f, H * 0.37f, 0f) + lean, -lean * 2.2f, 0.7f, 0.85f);

            var top = g.Mass(new Vector3(0f, H * 0.75f, 0f) + lean, W * 0.46f, 0.76f);
            var mid = new Puff[5];
            for (int i = 0; i < 5; i++)
            {
                float a = g.side + i * 1.2566f + g.rng.Signed(0.25f);
                mid[i] = g.Mass(g.Around(a, W * 0.55f) + new Vector3(0f, H * (0.64f + 0.07f * (i % 2)), 0f) + lean,
                    W * g.rng.Range(0.34f, 0.41f), 0.74f);
            }
            for (int i = 0; i < 3; i++)
            {
                float a = g.side + 0.6f + i * 2.0944f + g.rng.Signed(0.3f);
                g.Mass(g.Around(a, W * 0.8f) + new Vector3(0f, H * g.rng.Range(0.57f, 0.66f), 0f) + lean, W * 0.25f, 0.76f);
            }

            var main = g.Reach(trunk, 1f, mid[0], 0.94f, 1);
            var other = g.Reach(trunk, 0.96f, mid[2], 0.82f, 1);
            g.Reach(trunk, 0.82f, mid[4], 0.45f, 1);
            g.Reach(main, 0.4f, top, 0.65f, 2);
            g.Reach(main, 0.6f, mid[1], 0.55f, 2);
            g.Reach(other, 0.5f, mid[3], 0.6f, 2);
        }

        /// <summary>Tall narrow column of small masses on a slim pale trunk.</summary>
        private static void Birch(Grow g)
        {
            Size(g, 10.5f, 2.3f, 0.24f);
            float H = g.H, W = g.W;
            var lean = TreeMath.Horizontal(g.rng.Value() * 6.2832f) * (H * 0.03f);
            var trunk = g.Trunk(new Vector3(0f, H * 0.74f, 0f) + lean, lean, 0.35f, 0.3f);
            int n = 9;
            for (int i = 0; i < n; i++)
            {
                float k = i / (n - 1f);
                float a = g.side + i * TreeMath.GoldenAngle;
                float reach = W * Mathf.Lerp(0.56f, 0.06f, k * k);
                var m = g.Mass(g.Around(a, reach) + new Vector3(0f, H * Mathf.Lerp(0.46f, 0.89f, k), 0f) + lean * k,
                    W * Mathf.Lerp(0.55f, 0.4f, k) * g.Jitter(0.1f), 1.08f);
                if (i < n - 2 && i % 2 == 0) g.Reach(trunk, Mathf.Lerp(0.55f, 0.95f, k), m, 0.6f, 1);
            }
            g.Reach(trunk, 0.98f, g.tree.puffs[g.tree.puffs.Count - 1], 0.9f, 1);
        }

        /// <summary>Stone pine: tall clean trunk under a flat umbrella.</summary>
        private static void Pine(Grow g)
        {
            Size(g, 10.5f, 4.5f, 0.38f);
            float H = g.H, W = g.W;
            var lean = TreeMath.Horizontal(g.rng.Value() * 6.2832f) * (H * 0.05f);
            var trunk = g.Trunk(new Vector3(0f, H * 0.62f, 0f) + lean, lean, 0.72f, 0.3f);
            var top = g.Mass(new Vector3(0f, H * 0.87f, 0f) + lean, W * 0.52f, 0.46f);
            int ring = 6;
            for (int i = 0; i < ring; i++)
            {
                float a = g.side + i * (6.2832f / ring) + g.rng.Signed(0.2f);
                var m = g.Mass(g.Around(a, W * 0.62f) + new Vector3(0f, H * (0.79f + 0.03f * (i % 2)), 0f) + lean,
                    W * g.rng.Range(0.36f, 0.43f), 0.46f);
                if (i % 2 == 0) g.Reach(trunk, 1f, m, 0.62f, 1);
                else g.Reach(trunk, 0.86f, m, 0.4f, 1);
            }
            g.Reach(trunk, 1f, top, 0.7f, 1);
        }

        /// <summary>Cone of flattened tiers around a straight mast.</summary>
        private static void Spruce(Grow g)
        {
            Size(g, 10.8f, 2.9f, 0.3f);
            float H = g.H, W = g.W;
            var trunk = g.Trunk(new Vector3(0f, H * 0.86f, 0f), Vector3.zero, 0.2f, 0.04f);
            int tiers = 7;
            float spacing = H * 0.65f / (tiers - 1);
            for (int t = 0; t < tiers; t++)
            {
                float k = t / (float)(tiers - 1);
                float reach = Mathf.Lerp(W, W * 0.24f, k);
                int count = t < 3 ? 6 : t < 5 ? 5 : 3;
                float tierY = H * Mathf.Lerp(0.2f, 0.85f, k);
                for (int i = 0; i < count; i++)
                {
                    float a = g.side + t * 0.7f + i * (6.2832f / count) + g.rng.Signed(0.18f);
                    float y = tierY + g.rng.Signed(H * 0.012f);
                    float radius = reach * g.rng.Range(0.46f, 0.54f);
                    var mass = g.Mass(TreeMath.Horizontal(a) * (reach * 0.6f) + new Vector3(0f, y, 0f),
                        radius, Mathf.Max(0.56f, spacing * 0.6f / radius));

                    // The previous spruce was only a mast surrounded by foliage masses:
                    // it had no woody branch limbs at all. Add a restrained set of radial
                    // branches so each tier has a visible structural connection to the trunk.
                    bool carriesBranch = count <= 3 ? i % 2 == 0 : i % 3 == 0;
                    if (carriesBranch)
                    {
                        float attach = Mathf.Clamp01(Mathf.Lerp(0.16f, 0.84f, k) + g.rng.Signed(0.018f));
                        g.Reach(trunk, attach, mass, 0.72f, 1);
                    }
                }
                g.Mass(new Vector3(0f, H * Mathf.Lerp(0.23f, 0.87f, k), 0f), reach * 0.55f,
                    Mathf.Max(0.75f, spacing * 0.85f / (reach * 0.55f)));
            }
            g.Mass(new Vector3(0f, H * 0.93f, 0f), W * 0.17f, 1.9f);
        }

        /// <summary>Flat layered pads carried by several leaning stems.</summary>
        private static void Acacia(Grow g)
        {
            Size(g, 8f, 5.1f, 0.38f);
            float H = g.H, W = g.W;
            var lean = TreeMath.Horizontal(g.side) * (H * 0.03f);
            var trunk = g.Trunk(new Vector3(0f, H * 0.24f, 0f) + lean, lean, 0.8f, 0.3f);
            var cap = g.Mass(new Vector3(0f, H * 0.91f, 0f) + lean, W * 0.5f, 0.34f);
            int stems = 4;
            for (int i = 0; i < stems; i++)
            {
                float a = g.side + i * (6.2832f / stems) + g.rng.Signed(0.3f);
                var high = g.Mass(g.Around(a, W * 0.6f) + new Vector3(0f, H * g.rng.Range(0.76f, 0.86f), 0f), W * g.rng.Range(0.36f, 0.43f), 0.34f);
                var low = g.Mass(g.Around(a + 0.8f, W * 0.66f) + new Vector3(0f, H * g.rng.Range(0.64f, 0.72f), 0f), W * 0.26f, 0.36f);
                var stem = g.Reach(trunk, 1f - i * 0.05f, high, 0.62f, 1);
                g.Reach(stem, 0.55f, low, 0.55f, 2);
                if (i == 0) g.Reach(stem, 0.4f, cap, 0.7f, 2);
            }
        }
    }
}
