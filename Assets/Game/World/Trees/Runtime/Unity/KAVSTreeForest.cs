using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Plants kit prefabs using the deterministic forest composition.</summary>
    [DefaultExecutionOrder(-50)]
    public class KAVSTreeForest : MonoBehaviour
    {
        public TreeKit kit;
        [Range(20, 600)] public int count = 200;
        public int seed = 7;
        public bool buildOnStart = true;

        private void Start()
        {
            if (buildOnStart && transform.childCount == 0) Rebuild();
            else
                // forests saved in a scene before the trees carried data
                foreach (Transform child in transform)
                {
                    var info = child.GetComponent<KAVSTreeInfo>();
                    if (info == null || info.data == null) KAVSTreeInfo.Adopt(child.gameObject, kit);
                }
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();
            if (kit == null || kit.entries == null || kit.entries.Length == 0)
            {
                Debug.LogWarning("KAVSTreeForest: assign a Tree Kit first.", this);
                return;
            }
            foreach (var tree in ForestLayout.Generate(count, seed))
            {
                int variant = tree.variant % ForestLayout.VariantCount;
                if (!kit.IsVariantActive(variant) || !kit.TryGetEntry(variant, out TreeKit.Entry entry))
                    continue;

                var prefab = entry.prefab;
                if (prefab == null)
                    continue;

                var instance = Instantiate(prefab, transform);
                instance.transform.localPosition = tree.position;
                instance.transform.localRotation = Quaternion.Euler(0f, tree.yaw, 0f);
                instance.transform.localScale = Vector3.one * tree.scale;
            }
        }

        [ContextMenu("Clear")]
        public void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying)
                {
                    child.SetActive(false);
                    Destroy(child);
                }
                else DestroyImmediate(child);
            }
        }
    }
}
