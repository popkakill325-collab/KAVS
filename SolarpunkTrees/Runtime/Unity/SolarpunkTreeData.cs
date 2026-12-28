using UnityEngine;
using UnityEngine.Scripting;

namespace SolarpunkTrees
{
    /// <summary>
    /// Facts about one tree variant, in its local space. Saved next to its meshes and rewritten in place with
    /// them, so trees already standing in a scene can never describe an older mesh. SolarpunkChopping reads
    /// these fields by name, without referencing this assembly.
    /// </summary>
    public sealed class SolarpunkTreeData : ScriptableObject
    {
        [Preserve] public string species = "Oak";
        [Preserve] public float height, trunkRadius, crownRadius;
        [Preserve] public Vector3 crownCenter;
        [Preserve] public SpineRing[] spine;
        /// <summary>sRGB colours, tints already applied. Foliage: the darker and lighter side of the crown.</summary>
        [Preserve] public Color bark, foliageA, foliageB;

        public void Fill(TreeShape tree)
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
            CrownColours(GameTreeGenerator.Build(tree, TreeDetail.Lod0), out foliageA, out foliageB);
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
                var v = mesh.volumes[i];
                if (v.kind == CanopyKind.Core) continue;   // hidden behind the cards
                if (v.kind == CanopyKind.None)
                {
                    colours.Add(mesh.colors[i]);           // palm leaflets
                    continue;
                }
                float t = CanopyShading.Banded(CanopyShading.Height(v, mesh.positions[i]));
                Color c = CanopyShading.Gradient(mesh.shadeColours[i], mesh.colors[i], mesh.lightColours[i], t);
                colours.Add(c * (mesh.colors[i].a / 255f * CanopyShading.ShadeRange));
            }
            colours.Sort((a, b) => (a.r + a.g + a.b).CompareTo(b.r + b.g + b.b));
            darker = Mean(colours, 0, colours.Count / 2);
            lighter = Mean(colours, colours.Count / 2, colours.Count);
        }

        // averaged as light (gamma 2.2): the crown's bands would otherwise make the twigs too dark
        private static Color Mean(System.Collections.Generic.List<Color> list, int from, int to)
        {
            float r = 0f, g = 0f, b = 0f;
            for (int i = from; i < to; i++)
            {
                r += Mathf.Pow(Mathf.Clamp01(list[i].r), 2.2f);
                g += Mathf.Pow(Mathf.Clamp01(list[i].g), 2.2f);
                b += Mathf.Pow(Mathf.Clamp01(list[i].b), 2.2f);
            }
            float n = Mathf.Max(1, to - from);
            return new Color(Mathf.Pow(r / n, 1f / 2.2f), Mathf.Pow(g / n, 1f / 2.2f), Mathf.Pow(b / n, 1f / 2.2f), 1f);
        }
    }
}
