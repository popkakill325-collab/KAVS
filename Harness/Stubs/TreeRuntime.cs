// Terrain Harness boundary: tree spawning is supplied by the Unity runtime assembly.
 // These stubs let Terrain algorithms compile without pretending to test tree lifecycle or PhysX.
using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    // Compile-time mirror of the species identifiers consumed by Terrain placement jobs.
    public enum TreeSpecies { Oak, Birch, Pine, Spruce, Acacia, Sakura, Palm }

    public struct TreeSpawnData
    {
        public float x, y, z;
        public float yawDegrees;
        public float scale;
        public int variant;
        public ulong id;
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
        public bool HasPending => false;
        public bool HasFellingTrees => false;
        public int RuntimeTreeCount => 0;
        public int PendingTreeCount => 0;

        public void BeginApply(TreeKit kit, Func<ulong, bool> isFelled,
                               Action<ulong> markFelled, bool interactive = true) { }
        public void Enqueue(TreeSpawnData spawn) { }
        public void EndApply() { }
        public void SetCollisionEnabled(bool enabled) { }
        public void SetRenderingEnabled(bool enabled) { }
        public bool PumpOne() => false;
        public void Clear() { }
    }
}
