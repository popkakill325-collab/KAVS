using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Smooth tapered tubes with a flared foot. Resolution depends on the detail level.</summary>
    internal static class BarkMesher
    {
        public static void Build(TreeMeshData mesh, TreeShape tree, TreeDetail detail)
        {
            var palette = TreePalette.For(tree.settings);
            foreach (var limb in tree.limbs)
            {
                int sides, segments;
                switch (detail)
                {
                    case TreeDetail.Hero:
                        sides = limb.level == 0 ? 14 : limb.level == 1 ? 8 : 5;
                        segments = limb.level == 0 ? 18 : limb.level == 1 ? 9 : 6;
                        break;
                    case TreeDetail.Lod0:
                        sides = limb.level == 0 ? 8 : limb.level == 1 ? 5 : 3;
                        segments = limb.level == 0 ? 7 : limb.level == 1 ? 4 : 2;
                        break;
                    default:
                        if (limb.level > 1) continue;
                        sides = limb.level == 0 ? 5 : 3;
                        segments = limb.level == 0 ? 3 : 2;
                        break;
                }
                if (tree.settings.species == TreeSpecies.Palm)
                {
                    sides = detail == TreeDetail.Hero ? 10 : detail == TreeDetail.Lod0 ? 8 : 5;
                    segments = detail == TreeDetail.Hero ? PalmRings(limb) * 2 : detail == TreeDetail.Lod0 ? 12 : 4;
                }
                // a crowded species keeps only its trunk and main limbs inside the smaller budgets
                if (detail >= TreeDetail.Lod1 && limb.level == 1 && limb.r0 < 0.11f) continue;
                Tube(mesh, tree, limb, sides, segments, palette, detail == TreeDetail.Hero);
            }
        }

        /// <summary>
        /// The rings of the close-up trunk, continued along the most upright limb that leaves its top.
        /// </summary>
        public static SpineRing[] Spine(TreeShape tree)
        {
            var palette = TreePalette.For(tree.settings);
            var scratch = new TreeMeshData();
            var rings = new List<SpineRing>(32);
            var trunk = tree.limbs[0];
            bool palm = tree.settings.species == TreeSpecies.Palm;
            Tube(scratch, tree, trunk, palm ? 10 : 14, palm ? PalmRings(trunk) * 2 : 18, palette, true, rings);

            Limb leader = null;
            float best = 0f;
            foreach (var limb in tree.limbs)
            {
                if (limb.level != 1 || Vector3.Distance(limb.a, trunk.d) > 0.05f) continue;
                float upright = (limb.d - limb.a).normalized.y;
                if (upright > best) { best = upright; leader = limb; }
            }
            if (leader != null && !palm) Tube(scratch, tree, leader, 8, 9, palette, true, rings);
            return rings.ToArray();
        }

        /// <summary>Number of leaf scars up a palm trunk.</summary>
        private static int PalmRings(Limb trunk) => Mathf.RoundToInt(trunk.d.y * 2.1f);

        private static void Tube(TreeMeshData mesh, TreeShape tree, Limb limb, int sides, int segments, TreePalette pal, bool closeUp,
                                 List<SpineRing> spine = null)
        {
            int ring = sides + 1, start = mesh.VertexCount;
            bool palm = tree.settings.species == TreeSpecies.Palm;
            // whole tiles around the limb so the seam closes; thin limbs stretch along to keep the aspect
            float circumference = Mathf.PI * 2f * limb.r0;
            float wraps = Mathf.Max(1, Mathf.RoundToInt(circumference / BarkSurfaces.Tile));
            float stretch = limb.level == 0 ? 1f : Mathf.Clamp(wraps * BarkSurfaces.Tile / circumference, 1f, 2.5f);
            float layer = (int)tree.settings.species;
            int rings = palm ? PalmRings(limb) : 0;
            Vector3 normal = TreeMath.Perpendicular((limb.Point(0.05f) - limb.a).normalized);
            Vector3 previous = limb.a;
            float length = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                // rings crowd toward the foot of the trunk, where the flare bends fastest
                if (limb.level == 0 && !(palm && closeUp)) t = Mathf.Lerp(t, t * t, 0.55f);
                Vector3 p = limb.Point(t);
                Vector3 tangent = (limb.Point(Mathf.Min(1f, t + 0.03f)) - limb.Point(Mathf.Max(0f, t - 0.03f))).normalized;
                // the flared foot stays level with the ground even when the trunk leaves it at an angle
                float level = limb.level == 0 ? Mathf.Clamp01(1f - p.y / (limb.r0 * 2.6f)) : 0f;
                tangent = Vector3.Lerp(tangent, Vector3.up, level).normalized;
                normal = (normal - tangent * Vector3.Dot(normal, tangent)).normalized;
                if (normal.sqrMagnitude < 0.5f) normal = TreeMath.Perpendicular(tangent);
                Vector3 binormal = Vector3.Cross(normal, tangent);
                length += Vector3.Distance(previous, p);
                previous = p;

                float radius = limb.Radius(t);
                float foot = limb.level == 0 ? Mathf.Clamp01(1f - Mathf.Max(0f, p.y) / (limb.r0 * 2.6f)) : 0f;
                foot *= foot;
                // darker where the wood disappears into the leaves, a little darker at the ground
                float inside = palm ? Mathf.Clamp01((p.y - limb.d.y + 1.4f) / 1.4f)
                    : Mathf.Clamp01((p.y - tree.crownBottom + 0.6f) / 1.8f);
                // close up every ring gets a raised lip
                if (palm && closeUp) radius *= i % 2 == 0 ? 1.09f : 0.93f;
                float ao = Mathf.Lerp(1f, 0.45f, inside);
                float ground = limb.level == 0 ? Mathf.Lerp(0.82f, 1f, Mathf.Clamp01(p.y / 0.8f)) : 1f;
                Color color = pal.bark * tree.settings.barkTint * ground;
                float sway = Mathf.Pow(Mathf.Clamp01(p.y / tree.height), 1.8f);
                var wind = new Vector4(sway, limb.Bend(t), limb.phase, 0f);

                // palm: the texture holds three rings per tile, one for each ring of the trunk
                float v = palm ? t * rings / 3f : length * stretch / BarkSurfaces.Tile;
                spine?.Add(new SpineRing
                {
                    center = p, side = normal, up = binormal, radius = radius, foot = foot, v = v, wraps = wraps,
                    shade = ground
                });

                for (int j = 0; j < ring; j++)
                {
                    float a = (j % sides) / (float)sides * Mathf.PI * 2f;
                    Vector3 dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                    float r = radius * (1f + foot * (0.75f + 0.4f * Mathf.Max(0f, Mathf.Sin(a * 4f))));
                    Vector3 around = binormal * Mathf.Cos(a) - normal * Mathf.Sin(a);
                    mesh.Add(p + dir * r, dir, new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), ao),
                        new Vector4(wraps * j / sides, v, 0f, 0f), wind,
                        // w: the sign is the bitangent sign, the size carries the bark layer
                        new Vector4(around.x, around.y, around.z, -1f - layer));
                }
            }

            var tris = mesh.barkTriangles;
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * ring + j, c = a + 1, d = a + ring, e = d + 1;
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    tris.Add(c); tris.Add(d); tris.Add(e);
                }
        }
    }
}
