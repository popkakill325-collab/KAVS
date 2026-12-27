using System;
using UnityEngine;

namespace SolarpunkTrees
{
    /// <summary>A baked set of tree prefabs that share two materials.</summary>
    public class TreeKit : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public GameObject prefab;
            public TreeSettings settings;
        }

        public Entry[] entries;
    }
}
