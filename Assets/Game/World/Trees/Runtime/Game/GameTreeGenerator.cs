using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Generated mesh detail levels, nearest first. The baked impostor is LOD4.</summary>
    public enum TreeDetail { Lod0, Lod1, Lod2 }

    /// <summary>
    /// Builds one detail level inside a fixed triangle budget: the wood is built first and the
    /// remaining foliage budget is filled with large overlapping cards distributed through the crown.
    /// </summary>
    public static class GameTreeGenerator
    {
        public const int DetailCount = 3;

        // Whole-tree triangle targets, including bark and foliage. The ±5% range
        // accommodates species-specific branch topology while keeping each LOD bounded.
        private static readonly int[] Target = { 5600, 2500, 700 };
        private static readonly int[] Minimum = { 5320, 2375, 665 };
        private static readonly int[] Maximum = { 5880, 2625, 735 };

        public static int MinTriangles(TreeDetail d) => Minimum[(int)d];
        public static int MaxTriangles(TreeDetail d) => Maximum[(int)d];

        public static TreeMeshData Build(TreeShape tree, TreeDetail detail)
        {
            if (tree == null) throw new ArgumentNullException(nameof(tree));
            var mesh = new TreeMeshData();
            BarkMesher.Build(mesh, tree, detail);
            int d = (int)detail;
            int wanted = Mathf.Clamp(Mathf.RoundToInt(Target[d] * Mathf.Lerp(1f, tree.settings.foliageDensity, 0.6f)),
                Minimum[d], Maximum[d]);
            if (tree.settings.species == TreeSpecies.Palm)
                PalmMesher.Build(mesh, tree, Mathf.Max(wanted, Minimum[d] + 8) - mesh.barkTriangles.Count / 3, detail);
            else
                FoliageMesher.Build(mesh, tree, wanted - mesh.barkTriangles.Count / 3, detail);
            return mesh;
        }

        public static TreeMeshData Build(TreeSettings settings, TreeDetail detail) =>
            Build(ShapeBuilder.Build(settings), detail);
    }
}
