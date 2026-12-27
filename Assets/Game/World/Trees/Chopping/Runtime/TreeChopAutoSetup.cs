using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Put on a forest root: every child named after a tree type becomes choppable.</summary>
    [DefaultExecutionOrder(100)]   // after KAVSForest has spawned its trees
    public sealed class TreeChopAutoSetup : MonoBehaviour
    {
        [Tooltip("Optional. Trees without a match here use the built in profile.")]
        public List<TreeProfile> profiles = new List<TreeProfile>();

        private bool _changed;

        private void Start() => Apply();

        // a forest rebuilt while the game runs gets its new trees set up as well
        private void OnTransformChildrenChanged() => _changed = true;

        private void LateUpdate()
        {
            if (!_changed) return;
            _changed = false;
            Apply();
        }

        [ContextMenu("Apply")]
        public void Apply()
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i).gameObject;
                if (child.GetComponent<ChoppableTree>() != null || !ChopProfiles.Recognises(child, profiles)) continue;
                child.AddComponent<ChoppableTree>().profile = ChopProfiles.ForTree(child, profiles);
            }
        }
    }
}
