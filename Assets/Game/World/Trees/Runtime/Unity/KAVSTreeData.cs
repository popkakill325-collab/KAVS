using UnityEngine;
using UnityEngine.Scripting;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Facts about one tree variant, in its local space. Saved next to its meshes and rewritten in place with
    /// them, so trees already standing in a scene can never describe an older mesh. KAVS Tree Chopping reads this typed data contract through KAVSTreeInfo.
    /// </summary>
    public sealed class KAVSTreeData : ScriptableObject
    {
        [Preserve] public string species = "Oak";
        [Preserve] public float height, trunkRadius, crownRadius;
        [Preserve] public Vector3 crownCenter;
        [Preserve] public SpineRing[] spine;
        /// <summary>sRGB colours, tints already applied. Foliage: the darker and lighter side of the crown.</summary>
        [Preserve] public Color bark, foliageA, foliageB;

        public void Fill(TreeShape tree)
        {
            Fill(tree, GameTreeGenerator.Build(tree, TreeDetail.Lod0));
        }

        // TreeKitBuilder already has the generated LOD0 mesh while baking the levels and impostor.
        // Reuse it for colour metadata instead of generating the full canopy a second time.
        public void Fill(TreeShape tree, TreeMeshData lod0Mesh)
        {
            var s = tree.settings;
            species = s.species.ToString();
            height = tree.height;
            trunkRadius = tree.trunkRadius;
            crownRadius = tree.crownRadius;
            crownCenter = tree.crownCenter;
            spine = BarkMesher.Spine(tree);
            var colour = TreePalette.For(s).bark * s.barkTint;
            bark = new Color(Mathf.Clamp01(colour.r), Mathf.Clamp01(colour.g), Mathf.Clamp01(colour.b), 1f);
            CrownColours(lod0Mesh, out foliageA, out foliageB);
        }

        /// <summary>
        /// What the crown really shows (the middle of its darker and lighter halves), so that loose twigs and
        /// falling leaves match it.
        /// </summary>
        private static void CrownColours(TreeMeshData mesh, out Color darker, out Color lighter)
        {
            var seen = new bool[mesh.VertexCount];
            var colours = new System.Collections.Generic.List<Color>(mesh.VertexCount);
            foreach (int i in mesh.foliageTriangles)
            {
                if (seen[i]) continue;
                seen[i] = true;
                colours.Add(mesh.colors[i]);
            }
            colours.Sort((a, b) => (a.r + a.g + a.b).CompareTo(b.r + b.g + b.b));
            darker = Mean(colours, 0, colours.Count / 2);
            lighter = Mean(colours, colours.Count / 2, colours.Count);
        }

        private static Color Mean(System.Collections.Generic.List<Color> list, int from, int to)
        {
            float r = 0f, g = 0f, b = 0f;
            for (int i = from; i < to; i++) { r += list[i].r; g += list[i].g; b += list[i].b; }
            float n = Mathf.Max(1, to - from);
            return new Color(r / n, g / n, b / n, 1f);
        }
    }
}
