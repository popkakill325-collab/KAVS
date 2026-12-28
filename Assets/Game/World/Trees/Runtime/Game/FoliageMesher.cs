using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Builds every leaf mass as a hidden core wrapped in camera facing cluster cards. The core is sunk into
    /// the mass and its rim broken up by the shader. Each vertex carries its mass and crown volume, from which
    /// the shader derives normals, colour gradient and occlusion.
    /// </summary>
    internal static class FoliageMesher
    {
        private const float Coverage = 2.0f;       // card area per unit of exposed crown surface
        private const float SprigShare = 0.14f;    // small cards sticking out, they break the outline
        private const float CoreScale = 0.72f;     // heart of a mass relative to its radii; its rim is cut ragged
        private const float Occluder = 0.82f;      // share of a core that surely blocks light (rim is ragged)

        public static void Build(TreeMeshData mesh, TreeShape tree, int triangles, TreeDetail detail)
        {
            if (triangles <= 0 || tree.puffs.Count == 0) return;
            var s = tree.settings;
            var rng = new TreeRandom(s.seed).Fork(901 + (int)detail);
            var palette = TreePalette.For(s);

            int count = tree.puffs.Count;
            var bumps = new Vector4[count][];
            for (int i = 0; i < count; i++) bumps[i] = Bumps(s, i);

            var coreFaces = new List<int>();
            var cored = new List<int>();
            int cards = Mathf.Max(0, triangles - Cores(mesh, tree, palette, bumps, triangles, detail, coreFaces, cored)) / 2;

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
            if (total <= 0f)
            {
                mesh.foliageTriangles.AddRange(coreFaces);
                return;
            }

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
                    Card(mesh, tree, palette, rng, p, pos, size, rng.Range(0.92f, 1.07f), cored);
                }
                for (int j = 0; j < extra; j++)
                {
                    Vector3 d = exposed[i][rng.Range(0, exposed[i].Count)];
                    Vector3 pos = p.center + Vector3.Scale(d, p.radii) * (Lump(bumps[i], d) * rng.Range(1.02f, 1.24f));
                    Card(mesh, tree, palette, rng, p, pos, side * rng.Range(0.45f, 0.72f), rng.Range(0.98f, 1.12f), cored);
                }
            }
            // cores last: the cards in front are drawn first and hide most of them
            mesh.foliageTriangles.AddRange(coreFaces);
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
        /// Lumpy bodies inside the masses, so nothing shows through the crown. Returns the triangles used.
        /// </summary>
        private static int Cores(TreeMeshData mesh, TreeShape tree, TreePalette pal, Vector4[][] bumps,
                                 int triangles, TreeDetail detail, List<int> faceList, List<int> cored)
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
                var volume = Volume(tree, p, -0.25f + p.tone * 0.14f * tree.settings.colorVariation + rng.Signed(0.04f),
                    CanopyKind.Core);
                // corner of the species' atlas cell: the shader cuts the rim of the core with that cluster
                Vector4 rect = LeafAtlas.CellRect(LeafAtlas.CellOf(tree.settings.species), rng.Range(0, LeafAtlas.Rows));
                foreach (var d in points)
                {
                    Vector3 pos = p.center + Vector3.Scale(d, p.radii) * (scale * Lump(bumps[i], d) * rng.Range(0.86f, 1.14f));
                    Wind(tree, p, pos, 0.001f, out var wind);
                    Leaf(mesh, tree, pal, pos, new Vector4(rect.x, rect.y, 0f, 0f), wind, volume, 0.82f);
                }
                foreach (int f in faces) faceList.Add(first + f);
                cored.Add(i);
            }
            return n * each;
        }

        private static bool Visible(TreeShape tree, int self, Vector3 point)
        {
            for (int i = 0; i < tree.puffs.Count; i++)
                if (i != self && tree.puffs[i].Distance(point) < 0.82f) return false;
            return true;
        }

        private static CanopyVolume Volume(TreeShape tree, Puff puff, float tone, CanopyKind kind)
        {
            float half = Mathf.Max(0.1f, (tree.crownTop - tree.crownBottom) * 0.5f);
            return new CanopyVolume
            {
                puffCenter = puff.center,
                puffRadii = puff.radii,
                crownCenter = new Vector3(tree.crownCenter.x, tree.crownBottom + half, tree.crownCenter.z),
                crownRadius = Mathf.Max(0.1f, tree.crownRadius),
                crownHalfHeight = half,
                crownBottom = tree.crownBottom,
                crownTop = tree.crownTop,
                tone = tone,
                kind = kind
            };
        }

        /// <summary>One canopy vertex: the three ends of its colour gradient and its volume.</summary>
        private static void Leaf(TreeMeshData mesh, TreeShape tree, TreePalette pal, Vector3 pos, Vector4 uv,
                                 Vector4 wind, in CanopyVolume volume, float shade)
        {
            var tint = tree.settings.leafTint;
            Color mid = pal.mid * tint;
            var colour = new Color(Mathf.Clamp01(mid.r), Mathf.Clamp01(mid.g), Mathf.Clamp01(mid.b),
                Mathf.Clamp01(shade / CanopyShading.ShadeRange));
            // the plain normal is kept for tools that read the data; the shader derives its own
            Vector3 normal = (pos - volume.puffCenter).normalized;
            int i = mesh.Add(pos, normal, colour, uv, wind);
            mesh.volumes[i] = volume;
            mesh.shadeColours[i] = Opaque(pal.shade * tint);
            mesh.lightColours[i] = Opaque(pal.light * tint);
        }

        private static Color32 Opaque(Color c) =>
            new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);

        /// <summary>
        /// Light octants from which cores cover the whole card: its shadow from there is already cast by
        /// them, so the shadow pass can drop it. Bit = (x &lt;= 0) + 2 (y &lt;= 0) + 4 (z &lt;= 0) of the light.
        /// </summary>
        private static int Buried(TreeShape tree, List<int> cored, Vector3 centre, float half)
        {
            int bits = 0;
            for (int octant = 0; octant < 8; octant++)
            {
                Vector3 d = new Vector3((octant & 1) == 0 ? 1f : -1f, (octant & 2) == 0 ? 1f : -1f,
                    (octant & 4) == 0 ? 1f : -1f).normalized;
                Vector3 u = Vector3.Cross(d, Vector3.up).normalized * half;
                Vector3 v = Vector3.Cross(d, u).normalized * half;
                if (Blocked(tree, cored, centre, d) && Blocked(tree, cored, centre + u, d) && Blocked(tree, cored, centre - u, d)
                    && Blocked(tree, cored, centre + v, d) && Blocked(tree, cored, centre - v, d))
                    bits |= 1 << octant;
            }
            return bits;
        }

        /// <summary>Does a ray hit any core ahead of its start.</summary>
        private static bool Blocked(TreeShape tree, List<int> cored, Vector3 from, Vector3 dir)
        {
            foreach (int i in cored)
            {
                Puff p = tree.puffs[i];
                Vector3 r = p.radii * (CoreScale * Occluder);
                var o = new Vector3((from.x - p.center.x) / r.x, (from.y - p.center.y) / r.y, (from.z - p.center.z) / r.z);
                var d = new Vector3(dir.x / r.x, dir.y / r.y, dir.z / r.z);
                float a = Vector3.Dot(d, d), b = Vector3.Dot(o, d), c = Vector3.Dot(o, o) - 1f;
                float disc = b * b - a * c;
                if (disc > 0f && (-b - Mathf.Sqrt(disc)) / a > 0.05f) return true;
            }
            return false;
        }

        private static void Wind(TreeShape tree, Puff puff, Vector3 pos, float flutter, out Vector4 wind)
        {
            float sway = Mathf.Pow(Mathf.Clamp01(pos.y / tree.height), 1.8f);
            float bend = 0.35f + 0.35f * Mathf.Clamp01(Mathf.Sqrt(pos.x * pos.x + pos.z * pos.z) / tree.crownRadius);
            wind = new Vector4(sway, bend, puff.phase, flutter);
        }

        private static void Card(TreeMeshData mesh, TreeShape tree, TreePalette pal, TreeRandom rng,
                                 Puff puff, Vector3 pos, float size, float shade, List<int> cored)
        {
            var s = tree.settings;
            float tone = puff.tone * 0.14f * s.colorVariation + rng.Signed(0.09f);
            var volume = Volume(tree, puff, tone, CanopyKind.Card);
            Wind(tree, puff, pos, 1f, out var wind);
            Vector4 rect = LeafAtlas.CellRect(LeafAtlas.CellOf(s.species), rng.Range(0, LeafAtlas.Rows));

            // flat spruce and pine tufts stay nearly upright, leaves may roll freely
            bool needles = s.species == TreeSpecies.Pine || s.species == TreeSpecies.Spruce;
            float roll = needles ? rng.Signed(0.4f) : s.species == TreeSpecies.Acacia ? rng.Signed(0.55f) : rng.Value() * 6.2832f;
            float stretch = rng.Range(0.84f, 1.2f);
            float halfX = size * 0.5f * stretch, halfY = size * 0.5f / stretch;
            float cs = Mathf.Cos(roll), sn = Mathf.Sin(roll);
            float mirror = rng.Value() < 0.5f ? -1f : 1f;

            volume.buried = Buried(tree, cored, pos, Mathf.Min(halfX, halfY) * 0.8f);
            int first = mesh.VertexCount;
            for (int k = 0; k < 4; k++)
            {
                float x = k == 2 || k == 3 ? 1f : -1f, y = k == 1 || k == 2 ? 1f : -1f;
                var uv = new Vector4(rect.x + rect.z * (x * mirror * 0.5f + 0.5f), rect.y + rect.w * (y * 0.5f + 0.5f),
                    x * halfX * cs - y * halfY * sn, x * halfX * sn + y * halfY * cs);
                Leaf(mesh, tree, pal, pos, uv, wind, volume, shade);
            }
            var tris = mesh.foliageTriangles;
            tris.Add(first); tris.Add(first + 1); tris.Add(first + 2);
            tris.Add(first); tris.Add(first + 2); tris.Add(first + 3);
            mesh.cardReach = Mathf.Max(mesh.cardReach, Mathf.Sqrt(halfX * halfX + halfY * halfY));
        }
    }
}
