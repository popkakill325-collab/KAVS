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

        // A missing active-mask version denotes a legacy Kit: all species remain enabled.
        [SerializeField] private int activeMaskVersion;
        [SerializeField] private int activeSpeciesMask = FullSpeciesMask;
        // Zero identifies the previous serialized layout. New bakes write entry layout version 2.
        [SerializeField] private int entryLayoutVersion;
        [SerializeField] private string buildId;
        [SerializeField] private string generatedRoot;
        [SerializeField] private string sourceFingerprint;
        [SerializeField] private string builtUtc;

        public int ActiveSpeciesMask => activeMaskVersion > 0
            ? activeSpeciesMask & FullSpeciesMask
            : FullSpeciesMask;
        public int EntryLayoutVersion => entryLayoutVersion;
        public bool HasCurrentEntryLayout => entryLayoutVersion >= ForestLayout.EntryLayoutVersion &&
                                             entries != null && entries.Length == ForestLayout.VariantCount;
        public string BuildId => buildId;
        public string GeneratedRoot => generatedRoot;
        public string SourceFingerprint => sourceFingerprint;
        public string BuiltUtc => builtUtc;

        /// <summary>Resolve a compact logical slot to either the current or old serialized Kit entry.</summary>
        public bool TryResolveEntryIndex(int variant, out int entryIndex)
        {
            entryIndex = -1;
            if (entries == null || !ForestLayout.IsVariantIndexValid(variant))
                return false;

            if (entryLayoutVersion >= ForestLayout.EntryLayoutVersion ||
                entries.Length == ForestLayout.VariantCount)
            {
                if (variant >= entries.Length)
                    return false;
                entryIndex = variant;
                return true;
            }

            if (entries.Length == ForestLayout.LegacyVariantCount)
            {
                int legacyIndex = ForestLayout.ToLegacyVariantIndex(variant);
                if (legacyIndex < 0 || legacyIndex >= entries.Length)
                    return false;
                entryIndex = legacyIndex;
                return true;
            }

            return false;
        }

        public bool TryGetEntry(int variant, out Entry entry)
        {
            entry = default;
            if (!TryResolveEntryIndex(variant, out int entryIndex))
                return false;
            entry = entries[entryIndex];
            return true;
        }

        public bool IsVariantActive(int variant)
        {
            if (!TryResolveEntryIndex(variant, out _))
                return false;
            int species = ForestLayout.GetSpeciesIndexForVariant(variant);
            return species >= 0 && species < TreeSettings.SpeciesCount &&
                   (ActiveSpeciesMask & (1 << species)) != 0;
        }

        public void SetBuildState(int speciesMask, string id, string root, string fingerprint, string utc)
        {
            activeMaskVersion = 1;
            activeSpeciesMask = speciesMask & FullSpeciesMask;
            entryLayoutVersion = ForestLayout.EntryLayoutVersion;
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
