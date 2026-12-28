using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Stumps and logs cut out of the real trunk: same rings, same bark coordinates.</summary>
    public static partial class ChopMeshes
    {
        public static int TrunkSides(TreeProfile p) => p.barkPattern == BarkPattern.Rings ? 10 : 14;

        public static Vector3 Surface(TrunkRing ring, float angle)
        {
            Vector3 dir = ring.side * Mathf.Cos(angle) + ring.up * Mathf.Sin(angle);
            float flare = 1f + ring.foot * (0.75f + 0.4f * Mathf.Max(0f, Mathf.Sin(angle * 4f)));
            return ring.center + dir * (ring.radius * flare);
        }

        private static void Wall(MeshData m, List<TrunkRing> rings, int sides)
        {
            int ring = sides + 1, start = m.v.Count;
            foreach (var r in rings)
                for (int j = 0; j < ring; j++)
                {
                    float a = (j % sides) * Tau / sides;
                    var colour = new Color(r.shade, r.shade, r.shade, 1f);
                    m.Add(Surface(r, a), r.side * Mathf.Cos(a) + r.up * Mathf.Sin(a), colour, new Vector2(r.wraps * j / sides, r.v));
                }
            for (int i = 0; i < rings.Count - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * ring + j;
                    m.Tri(a, a + 1, a + ring);
                    m.Tri(a + 1, a + ring + 1, a + ring);
                }
        }

        /// <summary>Sawn end of a ring, facing along the given direction.</summary>
        private static void End(MeshData m, TrunkRing r, Vector3 normal, int sides)
        {
            int middle = m.Add(r.center, normal, Color.white, new Vector2(0.5f, 0.5f));
            int first = m.v.Count;
            for (int j = 0; j < sides; j++)
            {
                float a = j * Tau / sides;
                m.Add(Surface(r, a), normal, Color.white, new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int j = 0; j < sides; j++) m.Tri(middle, first + j, first + (j + 1) % sides, 1);
        }

        private static Vector3 Heading(List<TrunkRing> rings, int i) =>
            (rings[Mathf.Min(rings.Count - 1, i + 1)].center - rings[Mathf.Max(0, i - 1)].center).normalized;

        public static MeshData TrunkFace(TreeProfile p, TrunkRing ring, Vector3 normal)
        {
            var m = new MeshData();
            End(m, ring, normal, TrunkSides(p));
            return m;
        }

        /// <summary>A log that keeps the curve and taper of the wood it was.</summary>
        public static MeshData TrunkLog(TreeProfile p, List<TrunkRing> rings, int seed)
        {
            var m = new MeshData();
            int sides = TrunkSides(p);
            Wall(m, rings, sides);
            End(m, rings[0], -Heading(rings, 0), sides);
            End(m, rings[rings.Count - 1], Heading(rings, rings.Count - 1), sides);
            if (p.barkPattern == BarkPattern.Rings) return m;

            int low = Mathf.Max(0, p.knotsMin), high = Mathf.Max(low, p.knotsMax);
            int count = low + Mathf.Min(high - low, (int)(Hash(seed, 200) * (high - low + 1)));
            for (int k = 0; k < count; k++)
            {
                int key = 210 + k * 8;
                int i = Mathf.Min(rings.Count - 2, (int)((k + 0.15f + Hash(seed, key) * 0.7f) / count * (rings.Count - 1)));
                var r = rings[i];
                float angle = Hash(seed, key + 1) * Tau;
                Vector3 radial = r.side * Mathf.Cos(angle) + r.up * Mathf.Sin(angle);
                Vector3 axis = (radial + Heading(rings, i) * (0.15f + Hash(seed, key + 2) * 0.75f)).normalized;
                float thick = r.radius * (0.17f + Hash(seed, key + 3) * 0.15f);
                Vector3 middle = Vector3.Lerp(r.center, rings[i + 1].center, 0.5f);
                Stub(m, middle + radial * (r.radius * 0.7f), axis, thick, r.radius * 0.42f,
                    r.radius * (0.2f + Hash(seed, key + 4) * 0.65f), seed + key);
            }
            return m;
        }

        /// <summary>The foot of the trunk up to the cut, with a splintered rim.</summary>
        public static MeshData TrunkStump(TreeProfile p, List<TrunkRing> rings, int seed)
        {
            var m = new MeshData();
            int sides = TrunkSides(p);
            Wall(m, rings, sides);
            var top = rings[rings.Count - 1];
            Vector3 heading = Heading(rings, rings.Count - 1);
            End(m, top, heading, sides);
            for (int k = 0; k < 5; k++)
            {
                int j = (int)(Hash(seed, k + 90) * sides) % sides;
                Vector3 a = Vector3.Lerp(top.center, Surface(top, j * Tau / sides), 0.97f);
                Vector3 b = Vector3.Lerp(top.center, Surface(top, (j + 1) * Tau / sides), 0.97f);
                Vector3 inner = Vector3.Lerp(top.center, (a + b) * 0.5f, 0.8f);
                Vector3 tip = (a + b) * 0.5f + heading * (top.radius * (0.3f + Hash(seed, k + 120) * 0.45f));
                Vector3 mid = (a + b + inner) / 3f;
                Splinter(m, a, b, tip, (a + b) * 0.5f - mid);
                Splinter(m, b, inner, tip, (b + inner) * 0.5f - mid);
                Splinter(m, inner, a, tip, (inner + a) * 0.5f - mid);
            }
            return m;
        }

        /// <summary>Collision shape: at most four eight sided sections; PhysX takes its convex hull.</summary>
        public static MeshData TrunkHull(List<TrunkRing> rings)
        {
            var picked = new List<TrunkRing>(4);
            int n = Mathf.Min(4, rings.Count);
            for (int i = 0; i < n; i++)
            {
                var r = rings[i * (rings.Count - 1) / (n - 1)];
                r.foot *= 0.5f;
                picked.Add(r);
            }
            var m = new MeshData();
            Wall(m, picked, 8);
            End(m, picked[0], -Heading(picked, 0), 8);
            End(m, picked[n - 1], Heading(picked, n - 1), 8);
            // one sub mesh is enough for collision
            m.tris[0].AddRange(m.tris[1]);
            m.tris[1].Clear();
            return m;
        }
    }
}
