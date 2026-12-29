using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    public struct TreeInstance
    {
        public int variant;
        public Vector3 position;
        public float yaw;     // degrees
        public float scale;
    }

    /// <summary>
    /// Deterministic forest composition: species groves with a few guests, a winding footpath and an open
    /// glade, spacing by crown size, gentle scale variation.
    /// </summary>
    public static class ForestLayout
    {
        // Current runtime entry layout: one canonical entry for each regular species,
        // followed by two independently selectable Palm entries.
        public const int EntryLayoutVersion = 2;
        public const int PalmVariantCount = 2;
        public const int PalmVariantStartIndex = (int)TreeSpecies.Palm;
        public const int VariantCount = TreeSettings.SpeciesCount + PalmVariantCount - 1;

        // Read-only compatibility constants for the previous serialized species × 2 Kit.
        public const int LegacySeedsPerSpecies = 2;
        public const int LegacyVariantCount = TreeSettings.SpeciesCount * LegacySeedsPerSpecies;
        public const int LegacyPalmStartIndex = (int)TreeSpecies.Palm * LegacySeedsPerSpecies;

        public static int VariantCountForSpecies(TreeSpecies species) =>
            species == TreeSpecies.Palm ? PalmVariantCount : 1;

        public static int GetVariantIndex(TreeSpecies species, int variantWithinSpecies = 0)
        {
            int speciesIndex = (int)species;
            if (speciesIndex < 0 || speciesIndex >= TreeSettings.SpeciesCount)
                return -1;
            return species == TreeSpecies.Palm
                ? PalmVariantStartIndex + (variantWithinSpecies <= 0 ? 0 : 1)
                : speciesIndex;
        }

        public static int GetSpeciesIndexForVariant(int variant)
        {
            if (variant < 0 || variant >= VariantCount)
                return -1;
            return variant < PalmVariantStartIndex ? variant : (int)TreeSpecies.Palm;
        }

        public static bool IsVariantIndexValid(int variant) =>
            variant >= 0 && variant < VariantCount;

        public static int ToLegacyVariantIndex(int variant)
        {
            int speciesIndex = GetSpeciesIndexForVariant(variant);
            if (speciesIndex < 0)
                return -1;
            return speciesIndex == (int)TreeSpecies.Palm
                ? LegacyPalmStartIndex + variant - PalmVariantStartIndex
                : speciesIndex * LegacySeedsPerSpecies;
        }
        public static TreeSettings[] DefaultVariants()
        {
            var list = new List<TreeSettings>(VariantCount);
            for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
            {
                TreeSpecies species = (TreeSpecies)speciesIndex;
                int count = VariantCountForSpecies(species);
                for (int variant = 0; variant < count; variant++)
                    list.Add(TreeSettings.Default(species, variant == 0 ? 3 : 11));
            }
            return list.ToArray();
        }

        public static float PathX(float z, float side) => Mathf.Sin(z / side * 7f) * side * 0.09f + Mathf.Sin(z / side * 2.3f) * side * 0.06f;

        public static float SideFor(int count) => Mathf.Sqrt(count * 44f);

        public static List<TreeInstance> Generate(int count, int seed)
        {
            var random = new TreeRandom(seed).Fork(99);
            float side = SideFor(count), half = side * 0.5f;
            // grove centres in unit coordinates: x, z, dominant species
            var groves = new[]
            {
                new Vector3(-0.34f, (int)TreeSpecies.Spruce, 0.32f), new Vector3(0.14f, (int)TreeSpecies.Pine, 0.4f),
                new Vector3(0.34f, (int)TreeSpecies.Birch, 0.02f), new Vector3(-0.28f, (int)TreeSpecies.Oak, -0.08f),
                new Vector3(0.24f, (int)TreeSpecies.Acacia, -0.34f), new Vector3(-0.36f, (int)TreeSpecies.Birch, -0.36f),
                new Vector3(0.38f, (int)TreeSpecies.Oak, 0.34f), new Vector3(-0.02f, (int)TreeSpecies.Sakura, -0.3f),
                new Vector3(-0.04f, (int)TreeSpecies.Palm, 0.36f)
            };
            float[] spacing = { 3.2f, 1.6f, 2.8f, 2f, 3.4f, 3.6f, 3.4f };
            var result = new List<TreeInstance>(count);
            var radii = new List<float>(count);
            float squeeze = 1f;
            for (int attempt = 0; result.Count < count && attempt < count * 400; attempt++)
            {
                if (attempt % (count * 8) == count * 8 - 1) squeeze *= 0.93f;
                float x = random.Signed(half), z = random.Signed(half);
                if (Mathf.Abs(x - PathX(z, side)) < 3.2f) continue;                                   // footpath
                float gx = x - PathX(-side * 0.12f, side), gz = z + side * 0.12f;
                if (gx * gx + gz * gz < side * side * 0.012f) continue;                               // glade

                float wx = x / side + (Mathf.PerlinNoise(x * 0.09f, z * 0.09f) - 0.5f) * 0.22f;
                float wz = z / side + (Mathf.PerlinNoise(x * 0.09f + 17f, z * 0.09f + 7f) - 0.5f) * 0.22f;
                int species = 0;
                float best = float.MaxValue;
                foreach (var g in groves)
                {
                    float d = (wx - g.x) * (wx - g.x) + (wz - g.z) * (wz - g.z);
                    if (d < best) { best = d; species = (int)g.y; }
                }
                if (random.Chance(0.1f)) species = random.Range(0, (int)TreeSpecies.Palm);   // no stray palms among the firs

                float scale = random.Range(0.78f, 1.14f);
                float radius = spacing[species] * scale * squeeze;
                bool free = true;
                for (int i = 0; i < result.Count && free; i++)
                {
                    float dx = result[i].position.x - x, dz = result[i].position.z - z, need = radius + radii[i];
                    free = dx * dx + dz * dz >= need * need;
                }
                if (!free) continue;
                result.Add(new TreeInstance
                {
                    variant = GetVariantIndex((TreeSpecies)species,
                        random.Range(0, VariantCountForSpecies((TreeSpecies)species))),
                    position = new Vector3(x, 0f, z),
                    yaw = random.Value() * 360f,
                    scale = scale
                });
                radii.Add(radius);
            }
            return result;
        }
    }
}
