using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Palm crown: feather fronds with real leaflet geometry (no cards, no alpha), coconuts and the green
    /// bulb that hides the joints. Vertices use uv0.x = -1 (solid colour) and a flutter weight above zero,
    /// which is how the shader tells them from bark.
    /// </summary>
    internal static class PalmMesher
    {
        private const float Bare = 0.08f;                        // leafless stalk at the base of a frond
        private static readonly Vector4 Solid = new Vector4(-1f, 0f, 0f, 0f);

        public static void Build(TreeMeshData mesh, TreeShape tree, int triangles, TreeDetail detail)
        {
            if (tree.fronds.Count == 0) return;
            var s = tree.settings;
            var rng = new TreeRandom(s.seed).Fork(1700 + (int)detail);
            var palette = TreePalette.For(s);
            Vector3 head = tree.limbs[0].d;
            // the whole crown sways exactly like the top of the trunk, so nothing comes apart
            float sway = Mathf.Pow(Mathf.Clamp01(head.y / tree.height), 1.8f);

            int before = mesh.foliageTriangles.Count;
            Nuts(mesh, tree, palette, sway, detail);
            if (detail <= TreeDetail.Lod0)
                foreach (var f in tree.fronds) Stalk(mesh, f, head, palette, sway, detail);

            int perLeaflet = detail <= TreeDetail.Lod0 ? 3 : 1;
            int total = Mathf.Max(0, triangles - (mesh.foliageTriangles.Count - before) / 3) / perLeaflet;
            int placed = 0;
            for (int i = 0; i < tree.fronds.Count; i++)
            {
                int upTo = total * (i + 1) / tree.fronds.Count;
                Leaflets(mesh, tree, tree.fronds[i], upTo - placed, head, palette, sway, rng, detail);
                placed = upTo;
            }
        }

        private static void Frame(Limb f, Vector3 head, float t, out Vector3 p, out Vector3 along, out Vector3 side, out Vector3 up)
        {
            p = f.Point(t);
            along = (f.Point(Mathf.Min(1f, t + 0.02f)) - f.Point(Mathf.Max(0f, t - 0.02f))).normalized;
            var outward = new Vector3(f.d.x - head.x, 0f, f.d.z - head.z).normalized;
            side = Vector3.Cross(Vector3.up, outward).normalized;
            up = Vector3.Cross(along, side).normalized;
            if (up.y < 0f) up = -up;
        }

        private static Vector4 Wind(float sway, float t, float phase) =>
            new Vector4(sway, t * t * 0.9f, phase, 0.001f + t);

        private static Color32 Paint(Color c, float ao) =>
            new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(ao));

        /// <summary>Base colour position in the palette: upper fronds are light, hanging ones darker.</summary>
        private static Color Shade(TreeShape tree, TreePalette pal, Limb f, float t)
        {
            var s = tree.settings;
            Color c = pal.Leaf(Mathf.Clamp01(t)) * s.leafTint;
            // a few of the oldest fronds start to dry out
            if (f.level == 2 && f.phase > 0.45f && s.colorway == TreeColorway.Species)
                c = Color.Lerp(c, new Color(0.8f, 0.68f, 0.28f), s.colorVariation * 0.65f);
            return c;
        }

        private static float Tone(Limb f) => f.level == 0 ? 0.74f : f.level == 1 ? 0.55f : 0.36f;

        private static void Leaflets(TreeMeshData mesh, TreeShape tree, Limb f, int count, Vector3 head,
                                     TreePalette pal, float sway, TreeRandom rng, TreeDetail detail)
        {
            var s = tree.settings;
            float length = 0f;
            Vector3 previous = f.a;
            for (int i = 1; i <= 12; i++)
            {
                Vector3 next = f.Point(i / 12f);
                length += Vector3.Distance(previous, next);
                previous = next;
            }
            float tone = Tone(f) + (f.phase - 0.5f) * 0.2f * s.colorVariation;
            float overlap = detail == TreeDetail.Hero ? 1.35f : detail == TreeDetail.Lod0 ? 1.5f : 1.75f;

            for (int half = 0; half < 2; half++)
            {
                int m = half == 0 ? (count + 1) / 2 : count / 2;
                if (m == 0) continue;
                float sign = half == 0 ? 1f : -1f;
                float width = length * (1f - Bare) / m * overlap * Mathf.Sqrt(s.leafSize);
                for (int k = 0; k < m; k++)
                {
                    float u = (k + 0.5f + sign * 0.2f) / m;
                    float t = Mathf.Lerp(Bare, 0.98f, u);
                    Frame(f, head, t, out var p, out var along, out var side, out var up);
                    float reach = f.r0 * s.leafSize * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.16f, 0.9f, u)) * rng.Range(0.7f, 1.22f);
                    float sweep = Mathf.Lerp(0.55f, 1.15f, u * u) + rng.Signed(0.24f);
                    Vector3 dir = (side * (sign * Mathf.Cos(sweep)) + along * Mathf.Sin(sweep) + up * rng.Range(-0.1f, 0.42f)).normalized;
                    Vector3 drop = Vector3.down * (reach * rng.Range(0.2f, 0.75f));

                    Vector3 n = Vector3.Cross(along, dir).normalized;
                    if (n.y < 0f) n = -n;
                    n = (n * 0.65f + (p - head).normalized * 0.3f + Vector3.up * 0.3f).normalized;

                    float ao = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(u * 1.8f + 0.2f));
                    var inner = Paint(Shade(tree, pal, f, tone - 0.12f), ao);
                    var outer = Paint(Shade(tree, pal, f, tone + 0.2f), ao);
                    var w0 = Wind(sway, t, f.phase);
                    var w1 = w0 + new Vector4(0f, 0.08f, 0f, 0.5f);

                    int first = mesh.VertexCount;
                    Vector3 half0 = along * (width * 0.5f);
                    mesh.Add(p - half0, n, inner, Solid, w0);
                    mesh.Add(p + half0, n, inner, Solid, w0);
                    int rows = detail <= TreeDetail.Lod0 ? 1 : 0;
                    for (int r = 1; r <= rows; r++)
                    {
                        const float q = 0.5f;
                        float w = width * 0.44f;
                        Vector3 at = p + dir * (reach * q) + drop * (q * q);
                        var colour = Color32.Lerp(inner, outer, q);
                        mesh.Add(at - along * w, n, colour, Solid, Vector4.Lerp(w0, w1, q));
                        mesh.Add(at + along * w, n, colour, Solid, Vector4.Lerp(w0, w1, q));
                    }
                    mesh.Add(p + dir * reach + drop, n, outer, Solid, w1);

                    var tris = mesh.foliageTriangles;
                    int b = first;
                    for (int r = 0; r < rows; r++, b += 2)
                    {
                        tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                        tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
                    }
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                }
            }
        }

        /// <summary>Midrib: a thin three sided tube up close, a flat strip further away.</summary>
        private static void Stalk(TreeMeshData mesh, Limb f, Vector3 head, TreePalette pal, float sway, TreeDetail detail)
        {
            bool tube = detail == TreeDetail.Hero;
            int segments = tube ? 8 : 6, ring = tube ? 4 : 2, start = mesh.VertexCount;
            var colour = Paint(Color.Lerp(pal.light, new Color(0.82f, 0.76f, 0.36f), 0.35f), 0.85f);
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                Frame(f, head, t, out var p, out _, out var side, out var up);
                float r = Mathf.Lerp(0.085f, 0.012f, t);
                for (int j = 0; j < ring; j++)
                {
                    float a = j % 3 * 2.0944f + 1.5708f;
                    Vector3 dir = tube ? side * Mathf.Cos(a) + up * Mathf.Sin(a) : side * (j == 0 ? -1f : 1f);
                    mesh.Add(p + dir * r, tube ? dir : up, colour, Solid, Wind(sway, t, f.phase));
                }
            }
            var tris = mesh.foliageTriangles;
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < ring - 1; j++)
                {
                    int a = start + i * ring + j, c = a + 1, d = a + ring, e = d + 1;
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    tris.Add(c); tris.Add(d); tris.Add(e);
                }
        }

        /// <summary>Coconuts and the crown bulb (tone 2 marks the bulb).</summary>
        private static void Nuts(TreeMeshData mesh, TreeShape tree, TreePalette pal, float sway, TreeDetail detail)
        {
            int lon = detail == TreeDetail.Hero ? 8 : detail == TreeDetail.Lod0 ? 5 : 4;
            int lat = detail == TreeDetail.Hero ? 5 : detail == TreeDetail.Lod0 ? 3 : 2;
            var wind = new Vector4(sway, 0f, 0f, 0.001f);
            foreach (var nut in tree.nuts)
            {
                Color c = nut.tone > 1.5f ? Color.Lerp(pal.mid, pal.light, 0.45f)
                    : nut.phase < 0.55f ? new Color(0.55f, 0.6f, 0.2f) : new Color(0.62f, 0.43f, 0.18f);
                int start = mesh.VertexCount, ring = lon + 1;
                for (int y = 0; y <= lat; y++)
                {
                    float v = Mathf.PI * y / lat;
                    for (int x = 0; x < ring; x++)
                    {
                        float a = Mathf.PI * 2f * (x % lon) / lon;
                        var d = new Vector3(Mathf.Cos(a) * Mathf.Sin(v), -Mathf.Cos(v), Mathf.Sin(a) * Mathf.Sin(v));
                        mesh.Add(nut.center + Vector3.Scale(d, nut.radii), d,
                            Paint(c * Mathf.Lerp(0.75f, 1.1f, (float)y / lat), 0.9f), Solid, wind);
                    }
                }
                var tris = mesh.foliageTriangles;
                for (int y = 0; y < lat; y++)
                    for (int x = 0; x < lon; x++)
                    {
                        int a = start + y * ring + x, b = a + 1, d = a + ring, e = d + 1;
                        if (y > 0) { tris.Add(a); tris.Add(d); tris.Add(b); }
                        if (y < lat - 1) { tris.Add(b); tris.Add(d); tris.Add(e); }
                    }
            }
        }
    }
}
