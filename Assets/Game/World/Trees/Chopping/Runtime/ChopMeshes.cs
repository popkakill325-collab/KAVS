using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Plain buffers. Wood: 0 bark, 1 end grain, 2 split grain. Leafy branches: 0 bark/stem, 1 foliage, 2 end grain.</summary>
    public sealed class MeshData
    {
        public readonly List<Vector3> v = new List<Vector3>(256);
        public readonly List<Vector3> n = new List<Vector3>(256);
        public readonly List<Color32> c = new List<Color32>(256);
        public readonly List<Vector2> uv = new List<Vector2>(256);
        public readonly List<int>[] tris = { new List<int>(512), new List<int>(128), new List<int>(64) };

        public int Add(Vector3 p, Vector3 normal, Color color, Vector2 map = default)
        {
            v.Add(p); n.Add(normal); c.Add(color); uv.Add(map);
            return v.Count - 1;
        }

        /// <summary>Winds the triangle so its front face agrees with the vertex normals.</summary>
        public void Tri(int a, int b, int d, int sub = 0)
        {
            Vector3 face = Vector3.Cross(v[b] - v[a], v[d] - v[a]);
            if (Vector3.Dot(face, n[a] + n[b] + n[d]) < 0f) { int t = b; b = d; d = t; }
            tris[sub].Add(a); tris[sub].Add(b); tris[sub].Add(d);
        }

        public void FlatTri(Vector3 a, Vector3 b, Vector3 d, Vector3 outward, Color color, int sub = 0,
                            Vector2 ua = default, Vector2 ub = default, Vector2 ud = default)
        {
            Vector3 normal = Vector3.Cross(b - a, d - a).normalized;
            if (Vector3.Dot(normal, outward) < 0f) normal = -normal;
            Tri(Add(a, normal, color, ua), Add(b, normal, color, ub), Add(d, normal, color, ud), sub);
        }

        /// <summary>Sub meshes in use; renderers need exactly this many materials.</summary>
        public int SubMeshes => tris[2].Count > 0 ? 3 : tris[1].Count > 0 ? 2 : 1;

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetColors(c);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = SubMeshes;
            for (int i = 0; i < SubMeshes; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }

    public static partial class ChopMeshes
    {
        private const float Tau = Mathf.PI * 2f;

        private static float Hash(int seed, int i)
        {
            float x = Mathf.Sin(seed * 12.9898f + i * 78.233f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        private static Vector3 Around(float a, float r, float y) => new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);

        // ------------------------------------------------------------------ logs

        /// <summary>A log along Y, centred on the origin, with growth rings on both cuts.</summary>
        public static MeshData Log(TreeProfile p, float radius, float length, int seed)
        {
            var m = new MeshData();
            const int sides = 10;
            bool ringed = p.barkPattern == BarkPattern.Rings;
            int segments = Mathf.Max(2, Mathf.CeilToInt(length / (ringed ? 0.17f : 0.45f)));
            var rim = new Vector3[2][] { new Vector3[sides], new Vector3[sides] };
            // whole tiles around the trunk, so the seam closes
            float wraps = Mathf.Max(1, Mathf.RoundToInt(Tau * radius / ChopSurfaces.Tile));
            int start = m.v.Count, ring = sides + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments, y = (t - 0.5f) * length;
                float bump = ringed ? (i % 2 == 0 ? 0.93f : 1.08f) : 1f + (Hash(seed, i + 40) - 0.5f) * 0.05f;
                for (int j = 0; j < ring; j++)
                {
                    float a = (j % sides) * Tau / sides;
                    float r = radius * bump * (0.96f + Hash(seed, j % sides) * 0.09f);
                    Vector3 pos = Around(a, r, y);
                    m.Add(pos, Around(a, 1f, 0f), Color.white, new Vector2(wraps * j / sides, (y + length * 0.5f) / ChopSurfaces.Tile));
                    if (j < sides && (i == 0 || i == segments)) rim[i == 0 ? 0 : 1][j] = pos;
                }
            }
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * ring + j;
                    m.Tri(a, a + 1, a + ring);
                    m.Tri(a + 1, a + ring + 1, a + ring);
                }
            Cut(m, rim[0], Vector3.down);
            Cut(m, rim[1], Vector3.up);
            if (!ringed) Knots(m, p, radius, length, seed);
            return m;
        }

        /// <summary>Sawn face with the end grain texture: the rim maps onto the circle of the texture.</summary>
        private static void Cut(MeshData m, Vector3[] rim, Vector3 normal)
        {
            int sides = rim.Length;
            var centre = Vector3.zero;
            foreach (var q in rim) centre += q;
            centre /= sides;
            int middle = m.Add(centre, normal, Color.white, new Vector2(0.5f, 0.5f));
            int first = m.v.Count;
            for (int j = 0; j < sides; j++)
            {
                Vector3 d = rim[j] - centre;
                float len = Mathf.Sqrt(d.x * d.x + d.z * d.z);
                // the underside is mirrored so its texture is not seen reversed
                float mirror = normal.y < 0f ? -1f : 1f;
                m.Add(rim[j], normal, Color.white, new Vector2(0.5f + d.x / len * 0.5f * mirror, 0.5f + d.z / len * 0.5f));
            }
            for (int j = 0; j < sides; j++) m.Tri(middle, first + j, first + (j + 1) % sides, 1);
        }

        /// <summary>Branch stubs: a swollen collar, a short bark sleeve and a slanted broken end.</summary>
        private static void Knots(MeshData m, TreeProfile p, float radius, float length, int seed)
        {
            int low = Mathf.Max(0, p.knotsMin), high = Mathf.Max(low, p.knotsMax);
            int count = low + Mathf.Min(high - low, (int)(Hash(seed, 200) * (high - low + 1)));
            float turn = Hash(seed, 201) * Tau;
            for (int k = 0; k < count; k++)
            {
                int key = 210 + k * 8;
                // one stub per slice of the log, so they never grow into each other
                float along = ((k + 0.15f + Hash(seed, key) * 0.7f) / count - 0.5f) * length * 0.82f;
                float angle = turn + k * 2.4f + (Hash(seed, key + 1) - 0.5f) * 1.2f;
                Vector3 radial = Around(angle, 1f, 0f);
                // branches point toward the top of the tree, which is +Y of the log
                Vector3 axis = (radial + Vector3.up * (0.15f + Hash(seed, key + 2) * 0.75f)).normalized;
                float thick = radius * (0.17f + Hash(seed, key + 3) * 0.15f);
                thick = Mathf.Min(thick, length * 0.3f / Mathf.Max(1, count));
                float reach = radius * (0.2f + Hash(seed, key + 4) * 0.65f);
                Stub(m, radial * (radius * 0.7f) + Vector3.up * along, axis, thick, radius * 0.42f, reach, seed + key);
            }
        }

        private static void Stub(MeshData m, Vector3 root, Vector3 axis, float thick, float collar, float reach, int seed)
        {
            const int sides = 7, ring = sides + 1;
            Vector3 x = Vector3.Cross(axis, Vector3.up).normalized;
            Vector3 y = Vector3.Cross(axis, x);
            float[] at = { 0f, collar, collar + reach };
            float[] wide = { thick * 1.7f, thick, thick * 0.78f };
            float wraps = Tau * thick / ChopSurfaces.Tile;
            var rim = new Vector3[sides];
            int start = m.v.Count;
            for (int i = 0; i < at.Length; i++)
                for (int j = 0; j < ring; j++)
                {
                    float a = (j % sides) * Tau / sides;
                    Vector3 d = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                    // the end is broken off at a slant, with a few uneven fibres
                    float jag = i == 2 ? (Mathf.Sin(a) * 0.45f + (Hash(seed, j % sides) - 0.5f) * 0.6f) * thick : 0f;
                    Vector3 pos = root + axis * (at[i] + jag) + d * wide[i];
                    m.Add(pos, d, Color.white, new Vector2(wraps * j / sides, at[i] / ChopSurfaces.Tile));
                    if (i == 2 && j < sides) rim[j] = pos;
                }
            for (int i = 0; i < at.Length - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * ring + j;
                    m.Tri(a, a + 1, a + ring);
                    m.Tri(a + 1, a + ring + 1, a + ring);
                }
            Vector3 centre = Vector3.zero;
            foreach (var q in rim) centre += q;
            centre = centre / sides;
            Vector2 Face(int j) => new Vector2(0.5f + Mathf.Cos(j * Tau / sides) * 0.5f, 0.5f + Mathf.Sin(j * Tau / sides) * 0.5f);
            for (int j = 0; j < sides; j++)
                m.FlatTri(centre, rim[j], rim[(j + 1) % sides], axis, Color.white, 1, new Vector2(0.5f, 0.5f), Face(j), Face((j + 1) % sides));
        }

        /// <summary>Flared stump, pivot at its base, with a splintered rim.</summary>
        public static MeshData Stump(TreeProfile p, float radius, float height, int seed)
        {
            var m = new MeshData();
            const int sides = 12;
            float[] ys = { -0.08f, 0.14f, 0.45f, 1f };
            float[] rs = { 1.85f, 1.48f, 1.22f, 1.1f };
            int ring = sides + 1, start = m.v.Count;
            var rim = new Vector3[sides];
            float wraps = Mathf.Max(1, Mathf.RoundToInt(Tau * radius * 1.3f / ChopSurfaces.Tile));
            for (int i = 0; i < ys.Length; i++)
                for (int j = 0; j < ring; j++)
                {
                    int s = j % sides;
                    float a = s * Tau / sides;
                    float lobe = i < 2 ? 1f + Mathf.Max(0f, Mathf.Sin(a * 4f + seed)) * (i == 0 ? 0.3f : 0.14f) : 1f;
                    float y = ys[i] * height + (i == 3 ? (Hash(seed, s) - 0.5f) * height * 0.12f : 0f);
                    Vector3 pos = Around(a, radius * rs[i] * lobe, y);
                    m.Add(pos, Around(a, 1f, i < 2 ? 0.45f : 0f).normalized, Color.white, new Vector2(wraps * j / sides, y / ChopSurfaces.Tile));
                    if (i == 3 && j < sides) rim[j] = pos;
                }
            for (int i = 0; i < ys.Length - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * ring + j;
                    m.Tri(a, a + 1, a + ring);
                    m.Tri(a + 1, a + ring + 1, a + ring);
                }
            Cut(m, rim, Vector3.up);
            for (int k = 0; k < 5; k++)
            {
                int j = (int)(Hash(seed, k + 90) * sides) % sides;
                Vector3 a = rim[j] * 0.97f, b = rim[(j + 1) % sides] * 0.97f;
                a.y = rim[j].y; b.y = rim[(j + 1) % sides].y;
                Vector3 inner = new Vector3((a.x + b.x) * 0.4f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.4f);
                Vector3 tip = (a + b) * 0.5f + Vector3.up * (radius * (0.3f + Hash(seed, k + 120) * 0.45f));
                Vector3 mid = (a + b + inner) / 3f;
                Vector3 outA = (a + b) * 0.5f - mid, outB = (b + inner) * 0.5f - mid, outC = (inner + a) * 0.5f - mid;
                Splinter(m, a, b, tip, outA);
                Splinter(m, b, inner, tip, outB);
                Splinter(m, inner, a, tip, outC);
            }
            return m;
        }

        private static void Splinter(MeshData m, Vector3 a, Vector3 b, Vector3 tip, Vector3 outward)
        {
            Vector2 Map(Vector3 q) => new Vector2((q.x + q.z) / ChopSurfaces.Tile * 2f, q.y / ChopSurfaces.Tile * 2f);
            m.FlatTri(a, b, tip, outward, Color.white, 2, Map(a), Map(b), Map(tip));
        }

        /// <summary>Split firewood: half a log along Y with a flat sawn side.</summary>
        public static MeshData SplitWood(TreeProfile p, float radius, float length, int seed)
        {
            var m = new MeshData();
            const int sides = 6;
            float h = length * 0.5f;
            var shift = new Vector3(0f, 0f, -radius * 0.42f);
            var low = new Vector3[sides + 1];
            var high = new Vector3[sides + 1];
            for (int j = 0; j <= sides; j++)
            {
                float a = Mathf.PI * j / sides;
                low[j] = Around(a, radius, -h) + shift;
                high[j] = Around(a, radius, h) + shift;
                float arc = a * radius / ChopSurfaces.Tile;
                m.Add(low[j], Around(a, 1f, 0f), Color.white, new Vector2(arc, 0f));
                m.Add(high[j], Around(a, 1f, 0f), Color.white, new Vector2(arc, length / ChopSurfaces.Tile));
            }
            for (int j = 0; j < sides; j++)
            {
                int a = j * 2;
                m.Tri(a, a + 1, a + 2);
                m.Tri(a + 2, a + 1, a + 3);
            }
            Vector3 down = new Vector3(0f, -h, 0f) + shift, up = new Vector3(0f, h, 0f) + shift;
            Vector2 End(Vector3 q) => new Vector2(0.5f + (q.x - shift.x) / (radius * 2f), 0.5f + (q.z - shift.z) / (radius * 2f));
            for (int j = 0; j < sides; j++)
            {
                m.FlatTri(low[j], low[j + 1], down, Vector3.down, Color.white, 1, End(low[j]), End(low[j + 1]), End(down));
                m.FlatTri(high[j], high[j + 1], up, Vector3.up, Color.white, 1, End(high[j]), End(high[j + 1]), End(up));
            }
            // split face with the long grain
            Vector3 a0 = new Vector3(-radius, -h, 0f) + shift, b0 = new Vector3(radius, -h, 0f) + shift;
            Vector3 rise = Vector3.up * length;
            float wide = radius * 2f / ChopSurfaces.Tile, tall = length / ChopSurfaces.Tile;
            m.FlatTri(a0, b0, a0 + rise, Vector3.back, Color.white, 2, new Vector2(0f, 0f), new Vector2(wide, 0f), new Vector2(0f, tall));
            m.FlatTri(b0, b0 + rise, a0 + rise, Vector3.back, Color.white, 2, new Vector2(wide, 0f), new Vector2(wide, tall), new Vector2(0f, tall));
            return m;
        }

        /// <summary>Convex eight sided prism: rolls far less than a capsule and settles on a flat.</summary>
        public static MeshData Prism(float radius, float yMin, float yMax)
        {
            var m = new MeshData();
            const int sides = 8;
            for (int j = 0; j < sides; j++)
            {
                float a = (j + 0.5f) * Tau / sides;
                m.Add(Around(a, radius, yMin), Around(a, 1f, 0f), Color.white);
                m.Add(Around(a, radius, yMax), Around(a, 1f, 0f), Color.white);
            }
            for (int j = 0; j < sides; j++)
            {
                int a = j * 2, b = (j + 1) % sides * 2;
                m.Tri(a, b, a + 1);
                m.Tri(b, b + 1, a + 1);
            }
            for (int j = 1; j < sides - 1; j++)
            {
                m.FlatTri(m.v[0], m.v[j * 2], m.v[j * 2 + 2], Vector3.down, Color.white);
                m.FlatTri(m.v[1], m.v[j * 2 + 1], m.v[j * 2 + 3], Vector3.up, Color.white);
            }
            return m;
        }

        // ------------------------------------------------------------------ branches

        private static void Stick(MeshData m, Vector3 a, Vector3 b, float r0, float r1, bool capStart = false, bool capEnd = false)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 y = Vector3.Cross(axis, x);
            const int sides = 4;
            int start = m.v.Count;
            float length = Vector3.Distance(a, b) / ChopSurfaces.Tile;
            // one extra column closes the texture seam
            for (int j = 0; j <= sides; j++)
            {
                float an = (j % sides) * Tau / sides;
                Vector3 d = x * Mathf.Cos(an) + y * Mathf.Sin(an);
                m.Add(a + d * r0, d, Color.white, new Vector2(j * 0.25f / sides, 0f));
                m.Add(b + d * r1, d, Color.white, new Vector2(j * 0.25f / sides, length));
            }
            for (int j = 0; j < sides; j++)
            {
                int p = start + j * 2, q = p + 2;
                m.Tri(p, q, p + 1);
                m.Tri(q, q + 1, p + 1);
            }
            if (capStart) EndGrain(m, a, -axis, x, r0);
            if (capEnd) EndGrain(m, b, axis, x, r1);
        }

        /// <summary>Closed sawn face for a detached branch end, stored in the end-grain submesh.</summary>
        private static void EndGrain(MeshData m, Vector3 centre, Vector3 outward, Vector3 axisU, float radius)
        {
            const int sides = 8;
            Vector3 axisV = Vector3.Cross(outward, axisU).normalized;
            Vector2 centreUv = new Vector2(0.5f, 0.5f);
            for (int j = 0; j < sides; j++)
            {
                float a0 = j * Tau / sides;
                float a1 = (j + 1) * Tau / sides;
                Vector3 p0 = centre + (axisU * Mathf.Cos(a0) + axisV * Mathf.Sin(a0)) * radius;
                Vector3 p1 = centre + (axisU * Mathf.Cos(a1) + axisV * Mathf.Sin(a1)) * radius;
                Vector2 uv0 = new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f);
                Vector2 uv1 = new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f);
                m.FlatTri(centre, p0, p1, outward, Color.white, 2, centreUv, uv0, uv1);
            }
        }

        /// <summary>Flat pointed blade, seen from both sides (the shader does not cull).</summary>
        private static void Blade(MeshData m, Vector3 root, Vector3 along, Vector3 side, float length, float width, float shade)
        {
            var colour = new Color(shade, shade, shade, 1f);
            Vector3 tip = root + along * length;
            Vector3 l = root + along * (length * 0.45f) + side * (width * 0.5f);
            Vector3 r = root + along * (length * 0.45f) - side * (width * 0.5f);
            Vector3 up = Vector3.Cross(along, side).normalized;
            if (up.y < 0f) up = -up;
            Vector2 ur = new Vector2(0.5f, 0f), ul = new Vector2(0f, 0.45f), urr = new Vector2(1f, 0.45f), ut = new Vector2(0.5f, 1f);
            m.FlatTri(root, l, tip, up, colour, 1, ur, ul, ut);
            m.FlatTri(root, tip, r, up, colour, 1, ur, ut, urr);
        }

        /// <summary>One twig layout shared by every type; only the shape of what grows on it differs.</summary>
        public static MeshData Sprig(FoliageKind kind)
        {
            if (kind == FoliageKind.Fronds) return Frond();
            var m = new MeshData();
            Vector3 a = Vector3.zero, b = new Vector3(0.05f, 0.45f, 0f), c = new Vector3(0f, 0.9f, 0.05f);
            Vector3 d = new Vector3(0.34f, 0.66f, 0.1f), e = new Vector3(-0.3f, 0.8f, -0.08f);
            Stick(m, a, b, 0.05f, 0.035f);
            Stick(m, b, c, 0.035f, 0.012f);
            Stick(m, Vector3.Lerp(a, b, 0.7f), d, 0.025f, 0.01f);
            Stick(m, b, e, 0.025f, 0.01f);
            Vector3[] spots = { c, d, e, Vector3.Lerp(b, c, 0.55f), Vector3.Lerp(b, d, 0.6f), Vector3.Lerp(b, e, 0.55f) };
            for (int s = 0; s < spots.Length; s++)
                for (int k = 0; k < 4; k++)
                {
                    float an = s * 2.4f + k * Tau / 4f;
                    Vector3 along = new Vector3(Mathf.Cos(an), 0.35f + Hash(s, k) * 0.5f, Mathf.Sin(an)).normalized;
                    Vector3 side = Vector3.Cross(along, Vector3.up).normalized;
                    float shade = 0.82f + Hash(k, s + 7) * 0.18f;
                    if (kind == FoliageKind.Leaves)
                        Blade(m, spots[s], along, side, 0.34f, 0.23f, shade);
                    else if (kind == FoliageKind.Petals)
                    {
                        Vector3 centre = spots[s] + along * 0.09f;
                        Vector3 x = side, y = Vector3.Cross(along, side).normalized;
                        for (int q = 0; q < 5; q++)
                        {
                            float pa = q * Tau / 5f;
                            Vector3 dir = x * Mathf.Cos(pa) + y * Mathf.Sin(pa);
                            Blade(m, centre, dir, Vector3.Cross(dir, along).normalized, 0.12f, 0.1f, shade);
                        }
                    }
                    else
                        for (int q = -2; q <= 2; q++)
                            Blade(m, spots[s], (along + side * (q * 0.32f)).normalized, side, 0.29f, 0.036f, shade);
                }
            return m;
        }

        /// <summary>One ordinary branch along +Y: a limb, two side shoots and a leafy sprig on each tip.</summary>
        public static MeshData Branch(FoliageKind kind)
        {
            if (kind == FoliageKind.Fronds) return Frond();
            var m = new MeshData();
            var twig = Sprig(kind);
            Vector3 a = Vector3.zero, b = new Vector3(0.06f, 0.6f, 0f), c = new Vector3(-0.02f, 1.15f, 0.06f);
            Vector3 left = new Vector3(-0.42f, 0.86f, -0.08f), right = new Vector3(0.45f, 1.08f, 0.12f);
            Stick(m, a, b, 0.095f, 0.068f, true, false);
            Stick(m, b, c, 0.068f, 0.035f, false, true);
            Stick(m, Vector3.Lerp(a, b, 0.75f), left, 0.045f, 0.022f, false, true);
            Stick(m, Vector3.Lerp(b, c, 0.3f), right, 0.042f, 0.022f, false, true);
            Append(m, twig, c, c - b, 0.8f);
            Append(m, twig, left, left - a, 0.7f);
            Append(m, twig, right, right - b, 0.7f);
            return m;
        }

        /// <summary>Copies src with its +Y turned to the given direction.</summary>
        private static void Append(MeshData m, MeshData src, Vector3 origin, Vector3 direction, float scale)
        {
            Vector3 up = direction.normalized;
            Vector3 x = Vector3.Cross(up, Vector3.forward).normalized;
            Vector3 z = Vector3.Cross(x, up);
            Vector3 Turn(Vector3 q) => x * q.x + up * q.y + z * q.z;
            int start = m.v.Count;
            for (int i = 0; i < src.v.Count; i++) m.Add(origin + Turn(src.v[i]) * scale, Turn(src.n[i]), src.c[i], src.uv[i]);
            for (int sub = 0; sub < src.tris.Length; sub++)
                foreach (int index in src.tris[sub]) m.tris[sub].Add(start + index);
        }

        private static MeshData Frond()
        {
            var m = new MeshData();
            Vector3 previous = Vector3.zero;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                var point = new Vector3(0f, t * 1.5f, -t * t * 0.35f);
                Stick(m, previous, point, 0.035f * (1.1f - t * 0.8f), 0.035f * (1f - t * 0.8f));
                Vector3 along = (point - previous).normalized;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 dir = (new Vector3(side, 0.55f, -0.3f - t * 0.3f) + along * 0.4f).normalized;
                    Blade(m, point, dir, along, 0.62f * Mathf.Sin(Mathf.PI * (0.18f + t * 0.72f)), 0.11f, 0.82f + Hash(i, side + 2) * 0.18f);
                }
                previous = point;
            }
            return m;
        }
    }
}

namespace KAVS.World.Trees.Chopping
{
    public static partial class ChopMeshes
    {
        /// <summary>Unit sized particle meshes, white so the particle colour shows.</summary>
        public static MeshData Particle(ChopShape shape)
        {
            var m = new MeshData();
            switch (shape)
            {
                case ChopShape.Chip:
                {
                    Vector3 a = new Vector3(-0.5f, 0f, -0.25f), b = new Vector3(0.5f, 0f, -0.12f), c = new Vector3(-0.1f, 0f, 0.3f);
                    Vector3 up = Vector3.up * 0.24f, mid = (a + b + c) / 3f + up * 0.5f;
                    m.FlatTri(a, b, c, Vector3.down, Color.white);
                    m.FlatTri(a + up, b + up * 0.5f, c + up, Vector3.up, Color.white);
                    Vector3[] low = { a, b, c }, high = { a + up, b + up * 0.5f, c + up };
                    for (int i = 0; i < 3; i++)
                    {
                        int j = (i + 1) % 3;
                        Vector3 outward = (low[i] + low[j]) * 0.5f - mid;
                        m.FlatTri(low[i], low[j], high[j], outward, Color.white);
                        m.FlatTri(low[i], high[j], high[i], outward, Color.white);
                    }
                    break;
                }
                case ChopShape.Leaf:
                    Fan(m, new[] { new Vector2(-0.5f, 0f), new Vector2(-0.18f, 0.3f), new Vector2(0.2f, 0.24f), new Vector2(0.5f, 0f), new Vector2(0.2f, -0.24f), new Vector2(-0.18f, -0.3f) });
                    break;
                case ChopShape.Petal:
                    Fan(m, new[] { new Vector2(-0.5f, 0f), new Vector2(0f, 0.36f), new Vector2(0.45f, 0.22f), new Vector2(0.28f, 0f), new Vector2(0.45f, -0.22f), new Vector2(0f, -0.36f) });
                    break;
                case ChopShape.Needle:
                    Fan(m, new[] { new Vector2(-0.6f, 0f), new Vector2(0f, 0.055f), new Vector2(0.6f, 0f), new Vector2(0f, -0.055f) });
                    break;
                case ChopShape.Fiber:
                    Fan(m, new[] { new Vector2(-0.7f, 0.03f), new Vector2(0f, 0.1f), new Vector2(0.7f, 0.02f), new Vector2(0f, -0.02f) });
                    break;
                case ChopShape.Frond:
                    Fan(m, new[] { new Vector2(-0.7f, 0f), new Vector2(-0.2f, 0.13f), new Vector2(0.75f, 0f), new Vector2(-0.2f, -0.13f) });
                    break;
                default:
                {
                    // an octahedron reads as a small toon puff at this size
                    Vector3[] p = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 a = p[i] * 0.5f, b = p[(i + 1) % 4] * 0.5f, top = Vector3.up * 0.42f;
                        m.FlatTri(a, b, top, a + b + top, Color.white);
                        m.FlatTri(a, b, -top, a + b - top, Color.white);
                    }
                    break;
                }
            }
            return m;
        }

        private static void Fan(MeshData m, Vector2[] outline)
        {
            for (int i = 1; i < outline.Length - 1; i++)
                m.FlatTri(new Vector3(outline[0].x, 0f, outline[0].y), new Vector3(outline[i].x, 0f, outline[i].y),
                    new Vector3(outline[i + 1].x, 0f, outline[i + 1].y), Vector3.up, Color.white);
        }
    }
}
