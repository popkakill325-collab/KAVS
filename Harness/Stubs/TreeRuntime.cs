// Terrain Harness boundary: tree spawning is supplied by the Unity runtime assembly.
 // These stubs let Terrain algorithms compile without pretending to test tree lifecycle or PhysX.
using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    // Compile-time mirror of the species identifiers consumed by Terrain placement jobs.
    public enum TreeSpecies { Oak, Birch, Pine, Spruce, Acacia, Sakura, Palm }

    // Compile-time mirror of the compact 8-entry runtime Tree Kit layout.
    public static class ForestLayout
    {
        public const int PalmVariantCount = 2;
        public const int PalmVariantStartIndex = (int)TreeSpecies.Palm;
        public const int VariantCount = 8;

        public static int VariantCountForSpecies(TreeSpecies species) =>
            species == TreeSpecies.Palm ? PalmVariantCount : 1;

        public static int GetVariantIndex(TreeSpecies species, int variantWithinSpecies = 0)
        {
            int speciesIndex = (int)species;
            if (speciesIndex < 0 || speciesIndex >= 7) return -1;
            return species == TreeSpecies.Palm
                ? PalmVariantStartIndex + (variantWithinSpecies <= 0 ? 0 : 1)
                : speciesIndex;
        }

        public static int GetSpeciesIndexForVariant(int variant)
        {
            if (variant < 0 || variant >= VariantCount) return -1;
            return variant < PalmVariantStartIndex ? variant : (int)TreeSpecies.Palm;
        }

        public static bool IsVariantIndexValid(int variant) =>
            variant >= 0 && variant < VariantCount;
    }

    public struct TreeSpawnData
    {
        public float x, y, z;
        public float yawDegrees;
        public float scale;
        public int variant;
        public ulong id;
    }

    // Compile-time mirror of the world-space tree representation handoff bands.
    public static class TreeLODPolicy
    {
        public const float NearRepresentationEnter = 180f;
        public const float NearRepresentationExit = 190f;
    }

    public sealed class TreeKit
    {
        public static TreeKit LoadDefault() => new TreeKit();
    }

    // Mirrors the read-only diagnostics contract implemented by InfiniteTerrain.
    public interface ITreeKitRuntimeSource
    {
        TreeKit RuntimeTreeKit { get; }
        bool RuntimeTreesEnabled { get; }
        int RuntimeTreeChunkCount { get; }
        int RuntimeTreeInstanceCount { get; }
        int RuntimePendingTreeCount { get; }
    }
}

namespace KAVS.World.Trees.Chopping
{
    public sealed class KAVSTreeChunk : MonoBehaviour
    {
        // Mirrors the production diagnostic used by InfiniteTerrain to retry failed publishes.
        public bool ApplyFailed { get; set; }
        public bool HasPending => false;
        public bool HasFellingTrees => false;
        public int RuntimeTreeCount => 0;
        public int PendingTreeCount => 0;

        public void BeginApply(TreeKit kit, Func<ulong, bool> isFelled,
                               Action<ulong> markFelled, bool interactive = true) { }
        public void Enqueue(TreeSpawnData spawn) { }
        public void EndApply() { }
        // Terrain spawn-height alignment belongs to the Unity runtime; this boundary stub
        // exposes the signature so Terrain algorithms can compile without simulating tree physics.
        public void SetTerrainSurface(TerrainData terrainData, float baseHeight, float chunkSize) { }
        public void SetCollisionEnabled(bool enabled) { }
        public void SetRenderingEnabled(bool enabled) { }
        public bool PumpOne() => false;
        public void Clear() { }
    }
}
