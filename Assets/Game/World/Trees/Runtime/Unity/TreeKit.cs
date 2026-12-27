using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>A baked set of tree prefabs that share two materials.</summary>
    public class TreeKit : ScriptableObject
    {
        public const string DefaultResourcePath = "KAVSTreeKit/ForestKit/Kit";
        public static TreeKit LoadDefault() => Resources.Load<TreeKit>(DefaultResourcePath);

        [Serializable]
        public struct Entry
        {
            public GameObject prefab;
            public TreeSettings settings;
        }

        public Entry[] entries;
    }
}
