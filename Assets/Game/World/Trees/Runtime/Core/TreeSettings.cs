using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    // New species go at the end so that species values saved by the previous version keep their meaning.
    public enum TreeSpecies { Oak, Birch, Pine, Spruce, Acacia, Sakura, Palm }

    public enum TreeColorway { Species, Autumn, Red, White, Lilac, Teal }

    /// <summary>Everything that defines one tree. Same settings always produce the same meshes.</summary>
    [Serializable]
    public class TreeSettings
    {
        public const int SpeciesCount = 7;

        public TreeSpecies species = TreeSpecies.Oak;
        public int seed = 1;

        [Range(0.5f, 1.6f)] public float height = 1f;
        [Range(0.6f, 1.5f)] public float crownWidth = 1f;
        [Range(0.6f, 1.6f)] public float trunkThickness = 1f;
        [Range(0.6f, 1.25f)] public float foliageDensity = 1f;
        [Range(0.6f, 1.5f)] public float leafSize = 1f;
        [Range(0f, 1f)] public float asymmetry = 0.5f;
        [Range(0f, 1f)] public float gnarliness = 0.5f;
        [Range(0f, 1f)] public float colorVariation = 0.5f;
        public TreeColorway colorway = TreeColorway.Species;
        public Color leafTint = Color.white;
        public Color barkTint = Color.white;

        public static TreeSettings Default(TreeSpecies species, int seed = 1) =>
            new TreeSettings { species = species, seed = seed };

        public TreeSettings Clone() => (TreeSettings)MemberwiseClone();
    }
}
