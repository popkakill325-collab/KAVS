using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Mesh detail levels, nearest first. The impostor follows Lod1.</summary>
    public enum TreeDetail { Hero, Lod0, Lod1, Lod2, Lod3 }

    /// <summary>
    /// Builds one detail level inside a fixed triangle budget: the wood is built first and the
    /// remaining foliage budget is filled with large overlapping cards distributed through the crown.
    /// </summary>
    public static class GameTreeGenerator
    {
        public const int DetailCount = 3;

        // indexed by TreeDetail
        private static readonly int[] Target = { 8000, 4000, 2000, 1000, 500 };
        private static readonly int[] Minimum = { 7600, 3800, 1900, 950, 475 };
        private static readonly int[] Maximum = { 8400, 4200, 2100, 1050, 525 };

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
