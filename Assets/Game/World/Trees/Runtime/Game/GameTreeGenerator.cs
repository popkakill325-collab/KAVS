using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Mesh detail levels, nearest first. The impostor follows Lod1.</summary>
    public enum TreeDetail { Hero, Lod0, Lod1 }

    /// <summary>
    /// Builds one detail level inside a fixed triangle budget: the wood is built first and the crown
    /// (solid cores and leaf cards) takes what is left.
    /// </summary>
    public static class GameTreeGenerator
    {
        public const int DetailCount = 3;

        // indexed by TreeDetail
        private static readonly int[] Target = { 5900, 1950, 490 };
        private static readonly int[] Minimum = { 5000, 1200, 300 };
        private static readonly int[] Maximum = { 6000, 2000, 500 };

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
