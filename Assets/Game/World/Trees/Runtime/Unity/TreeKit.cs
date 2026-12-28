using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Read-only runtime diagnostics exposed to editor tooling without referencing gameplay assemblies.</summary>
    public interface ITreeKitRuntimeSource
    {
        TreeKit RuntimeTreeKit { get; }
        bool RuntimeTreesEnabled { get; }
        int RuntimeTreeChunkCount { get; }
        int RuntimeTreeInstanceCount { get; }
        int RuntimePendingTreeCount { get; }
    }

    /// <summary>A baked set of tree prefabs that share two materials.</summary>
    public class TreeKit : ScriptableObject
    {
        public const string DefaultResourcePath = "KAVSTreeKit/ForestKit/Kit";
        public const int FullSpeciesMask = (1 << TreeSettings.SpeciesCount) - 1;
        public static TreeKit LoadDefault() => Resources.Load<TreeKit>(DefaultResourcePath);

        // A missing version denotes a legacy Kit asset: all species remain enabled.
        [SerializeField] private int activeMaskVersion;
        [SerializeField] private int activeSpeciesMask = FullSpeciesMask;
        [SerializeField] private string buildId;
        [SerializeField] private string generatedRoot;
        [SerializeField] private string sourceFingerprint;
        [SerializeField] private string builtUtc;

        public int ActiveSpeciesMask => activeMaskVersion > 0
            ? activeSpeciesMask & FullSpeciesMask
            : FullSpeciesMask;
        public string BuildId => buildId;
        public string GeneratedRoot => generatedRoot;
        public string SourceFingerprint => sourceFingerprint;
        public string BuiltUtc => builtUtc;

        public bool IsVariantActive(int variant)
        {
            if (entries == null || variant < 0 || variant >= entries.Length) return false;
            int species = variant / ForestLayout.SeedsPerSpecies;
            return species >= 0 && species < TreeSettings.SpeciesCount &&
                   (ActiveSpeciesMask & (1 << species)) != 0;
        }

        public void SetBuildState(int speciesMask, string id, string root, string fingerprint, string utc)
        {
            activeMaskVersion = 1;
            activeSpeciesMask = speciesMask & FullSpeciesMask;
            buildId = id ?? string.Empty;
            generatedRoot = root ?? string.Empty;
            sourceFingerprint = fingerprint ?? string.Empty;
            builtUtc = utc ?? string.Empty;
        }

        [Serializable]
        public struct Entry
        {
            public GameObject prefab;
            public TreeSettings settings;
        }

        public Entry[] entries;
    }
}
