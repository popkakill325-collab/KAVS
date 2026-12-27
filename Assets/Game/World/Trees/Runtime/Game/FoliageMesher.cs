using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Builds every leaf mass as a ragged opaque core wrapped in camera facing cards. Each mass gets its own
    /// bumps, so crowns are uneven; normals and colours come from the mass, not from the card.
    /// </summary>
    internal static class FoliageMesher
    {
        private const float Coverage = 2.8f;       // card area per unit of exposed crown surface
        private const float SprigShare = 0.14f;    // small cards sticking out, they break the outline
        private const float CoreScale = 0.66f;     // opaque heart of a mass, relative to its radii

        public static void Build(TreeMeshData mesh, TreeShape tree, int triangles, TreeDetail detail)
        {
            if (triangles <= 0 || tree.puffs.Count == 0) return;
            var s = tree.settings;
            var rng = new TreeRandom(s.seed).Fork(901 + (int)detail);
            var palette = TreePalette.For(s);

            int count = tree.puffs.Count;
            var bumps = new Vector4[count][];
            for (int i = 0; i < count; i++) bumps[i] = Bumps(s, i);

            int cards = Mathf.Max(0, triangles - Cores(mesh, tree, palette, bumps, triangles, detail)) / 2;

            var exposed = new List<Vector3>[count];
            var area = new float[count];
            float total = 0f;
            for (int i = 0; i < count; i++)
            {
                Puff p = tree.puffs[i];
                const int samples = 160;
                exposed[i] = new List<Vector3>(samples);
                for (int k = 0; k < samples; k++)
                {
                    Vector3 d = TreeMath.Sphere(k, samples, p.phase * 6.2832f);
                    if (Visible(tree, i, p.center + Vector3.Scale(d, p.radii))) exposed[i].Add(d);
                }
                float r = p.radii.x, h = p.radii.y;
                float surface = 4.19f * (r * r + 2f * r * h);
                area[i] = surface * exposed[i].Count / samples;
                total += area[i];
            }
            if (total <= 0f) return;

            int sprigs = Mathf.RoundToInt(cards * SprigShare);
            int shell = cards - sprigs;
            float side = Mathf.Sqrt(Coverage * total / Mathf.Max(1, shell)) * s.leafSize;
            // very dense crowns (spruce) would otherwise shrink their cards into noise
            side = Mathf.Clamp(side, 0.3f, 2.4f);

            // largest remainder: exactly "cards" cards, shared in proportion to exposed area
            float running = 0f;
            int placed = 0, stuck = 0;
            for (int i = 0; i < count; i++)
            {
                running += area[i];
                int upTo = Mathf.RoundToInt(shell * (running / total));
                int sprigUpTo = Mathf.RoundToInt(sprigs * (running / total));
                int n = upTo - placed, extra = sprigUpTo - stuck;
                placed = upTo;
                stuck = sprigUpTo;
                if (exposed[i].Count == 0) continue;
                Puff p = tree.puffs[i];
                float start = rng.Value();
                for (int j = 0; j < n; j++)
                {
                    int pick = (int)((j + start) * exposed[i].Count / n) % exposed[i].Count;
                    Vector3 d = exposed[i][pick];
                    float size = side * rng.Range(0.72f, 1.3f);
                    float inset = Mathf.Min(size * 0.2f, p.radii.y * 0.35f);
                    var radii = new Vector3(p.radii.x - inset, p.radii.y - inset, p.radii.z - inset);
                    Vector3 pos = p.center + Vector3.Scale(d, radii) * (Lump(bumps[i], d) * rng.Range(0.82f, 1.1f));
                    Card(mesh, tree, palette, rng, p, pos, d, size, rng.Range(0.92f, 1.07f));
                }
                for (int j = 0; j < extra; j++)
                {
                    Vector3 d = exposed[i][rng.Range(0, exposed[i].Count)];
                    Vector3 pos = p.center + Vector3.Scale(d, p.radii) * (Lump(bumps[i], d) * rng.Range(1.02f, 1.24f));
                    Card(mesh, tree, palette, rng, p, pos, d, side * rng.Range(0.45f, 0.72f), rng.Range(0.98f, 1.12f));
                }
            }
        }

        /// <summary>Five random bumps per mass (xyz = direction, w = height).</summary>
        private static Vector4[] Bumps(TreeSettings s, int puff)
        {
            var rng = new TreeRandom(s.seed).Fork(3100 + puff);
            // conifer tiers keep a cleaner outline so the cone still reads
            float strength = s.species == TreeSpecies.Spruce ? 0.55f : 1f;
            var bumps = new Vector4[5];
            for (int k = 0; k < bumps.Length; k++)
            {
                Vector3 d = rng.OnSphere();
                bumps[k] = new Vector4(d.x, d.y, d.z, rng.Range(0.14f, 0.36f) * strength);
            }
            return bumps;
        }

        private static float Lump(Vector4[] bumps, Vector3 d)
        {
            float r = 0.9f;
            foreach (var b in bumps)
            {
                float k = Mathf.Max(0f, d.x * b.x + d.y * b.y + d.z * b.z);
                r += b.w * k * k * k * k;
            }
            return r;
        }

        /// <summary>
        /// Solid lumpy bodies inside the masses: nothing shows through the crown. Returns the triangles used.
        /// </summary>
        private static int Cores(TreeMeshData mesh, TreeShape tree, TreePalette pal, Vector4[][] bumps,
                                 int triangles, TreeDetail detail)
        {
            int count = tree.puffs.Count;
            int allowed = (int)(triangles * (detail == TreeDetail.Lod1 ? 0.35f : 0.24f));
            // the finest solid that fits: subdivided icosahedron, icosahedron, octahedron
            int finest = detail == TreeDetail.Hero ? 80 : detail == TreeDetail.Lod0 ? 20 : 8;
            int each = finest;
            while (each > 8 && each * count > allowed) each = each == 80 ? 20 : 8;

            // when even that is too much (distant spruce), only the biggest masses get a core
            var order = new List<int>(count);
            for (int i = 0; i < count; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                int bySize = tree.puffs[b].radii.sqrMagnitude.CompareTo(tree.puffs[a].radii.sqrMagnitude);
                return bySize != 0 ? bySize : a.CompareTo(b);
            });
            int n = Mathf.Min(count, allowed / each);
            Solid.Get(each, out var points, out var faces);

            for (int k = 0; k < n; k++)
            {
                int i = order[k];
                Puff p = tree.puffs[i];
                var rng = new TreeRandom(tree.settings.seed).Fork(5200 + i);
                // a coarse solid lies inside the sphere it stands for, so it is scaled up a little
                float scale = CoreScale * (each == 8 ? 1.12f : 1f);
                int first = mesh.VertexCount;
                foreach (var d in points)
                {
                    Vector3 pos = p.center + Vector3.Scale(d, p.radii) * (scale * Lump(bumps[i], d) * rng.Range(0.86f, 1.14f));
                    Shading(tree, pal, p, pos, d, -0.3f, rng.Signed(0.06f), out var normal, out var colour, 0.82f);
                    Wind(tree, p, pos, 0.001f, out var wind);
                    mesh.Add(pos, normal, colour, new Vector4(-1f, 0f, 0f, 0f), wind);
                }
                foreach (int f in faces) mesh.foliageTriangles.Add(first + f);
            }
            return n * each;
        }

        private static bool Visible(TreeShape tree, int self, Vector3 point)
        {
            for (int i = 0; i < tree.puffs.Count; i++)
                if (i != self && tree.puffs[i].Distance(point) < 0.82f) return false;
            return true;
        }

        private static void Shading(TreeShape tree, TreePalette pal, Puff puff, Vector3 pos, Vector3 d, float offset,
                                    float noise, out Vector3 normal, out Color32 colour, float shade)
        {
            var s = tree.settings;
            Vector3 local = new Vector3(d.x / puff.radii.x, d.y / puff.radii.y, d.z / puff.radii.z).normalized;
            Vector3 global = (pos - tree.crownCenter).normalized;
            normal = (local * 0.75f + global * 0.4f + Vector3.up * 0.15f).normalized;

            float high = Mathf.Clamp01((pos.y - tree.crownBottom) / Mathf.Max(0.1f, tree.crownTop - tree.crownBottom));
            float own = Mathf.Clamp01((pos.y - puff.center.y) / puff.radii.y * 0.5f + 0.5f);
            float t = Mathf.Clamp01(own * 0.78f + high * 0.42f - 0.12f + puff.tone * 0.14f * s.colorVariation
                                    + offset + noise);
            Color col = pal.Leaf(t) * s.leafTint * shade;
            float ao = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(own * 0.7f + high * 0.6f)) * shade;
            colour = (Color32)new Color(Mathf.Clamp01(col.r), Mathf.Clamp01(col.g), Mathf.Clamp01(col.b), Mathf.Clamp01(ao));
        }

        private static void Wind(TreeShape tree, Puff puff, Vector3 pos, float flutter, out Vector4 wind)
        {
            float sway = Mathf.Pow(Mathf.Clamp01(pos.y / tree.height), 1.8f);
            float bend = 0.35f + 0.35f * Mathf.Clamp01(Mathf.Sqrt(pos.x * pos.x + pos.z * pos.z) / tree.crownRadius);
            wind = new Vector4(sway, bend, puff.phase, flutter);
        }

        private static void Card(TreeMeshData mesh, TreeShape tree, TreePalette pal, TreeRandom rng,
                                 Puff puff, Vector3 pos, Vector3 d, float size, float shade)
        {
            var s = tree.settings;
            Shading(tree, pal, puff, pos, d, 0f, rng.Signed(0.09f), out var n, out var colour, shade);
            Wind(tree, puff, pos, 1f, out var wind);
            Vector4 rect = LeafAtlas.CellRect(LeafAtlas.CellOf(s.species), rng.Range(0, LeafAtlas.Rows));

            // flat spruce and pine tufts stay nearly upright, leaves may roll freely
            bool needles = s.species == TreeSpecies.Pine || s.species == TreeSpecies.Spruce;
            float roll = needles ? rng.Signed(0.4f) : s.species == TreeSpecies.Acacia ? rng.Signed(0.55f) : rng.Value() * 6.2832f;
            float stretch = rng.Range(0.84f, 1.2f);
            float halfX = size * 0.5f * stretch, halfY = size * 0.5f / stretch;
            float cs = Mathf.Cos(roll), sn = Mathf.Sin(roll);
            float mirror = rng.Value() < 0.5f ? -1f : 1f;

            int first = mesh.VertexCount;
            for (int k = 0; k < 4; k++)
            {
                float x = k == 2 || k == 3 ? 1f : -1f, y = k == 1 || k == 2 ? 1f : -1f;
                var uv = new Vector4(rect.x + rect.z * (x * mirror * 0.5f + 0.5f), rect.y + rect.w * (y * 0.5f + 0.5f),
                    x * halfX * cs - y * halfY * sn, x * halfX * sn + y * halfY * cs);
                mesh.Add(pos, n, colour, uv, wind);
            }
            var tris = mesh.foliageTriangles;
            tris.Add(first); tris.Add(first + 1); tris.Add(first + 2);
            tris.Add(first); tris.Add(first + 2); tris.Add(first + 3);
            mesh.cardReach = Mathf.Max(mesh.cardReach, Mathf.Sqrt(halfX * halfX + halfY * halfY));
        }
    }
}
