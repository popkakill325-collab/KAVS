using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Ties a tree object to its KAVSTreeData and keeps the trunk colliders in step with it. Other
    /// systems use the typed data contract; raise ContractVersion when its meaning changes.
    /// </summary>
    public sealed class KAVSTreeInfo : MonoBehaviour
    {
        public const int ContractVersion = 2;
        public const string ColliderName = "TrunkCollider";
        private const int Pieces = 4;

        [Preserve] public int contract = ContractVersion;
        [Preserve] public KAVSTreeData data;

        // Distant trees need no PhysX objects. The chunk manager creates these only inside colliderRadius.
        private bool _collidersRequested;

        private void OnEnable()
        {
            if (_collidersRequested)
                SyncColliders();
        }

        public void SetCollidersEnabled(bool enabled)
        {
            _collidersRequested = enabled;
            if (enabled)
            {
                SyncColliders();
                return;
            }

            foreach (var capsule in GetComponentsInChildren<CapsuleCollider>(true))
                if (capsule.name == ColliderName)
                    capsule.enabled = false;
        }

        /// <summary>Capsules that follow the curve of the trunk (palms and sakura lean far off centre).</summary>
        public void SyncColliders()
        {
            if (data == null || data.spine == null || data.spine.Length < 2) return;
            int found = 0;
            var capsules = new CapsuleCollider[Pieces];
            foreach (var c in GetComponentsInChildren<CapsuleCollider>(true))
                if (c.name == ColliderName && found < Pieces) capsules[found++] = c;

            // the first run of the spine is the trunk itself; a limb may follow it
            var spine = data.spine;
            int last = 1;
            while (last < spine.Length - 1 && spine[last + 1].v >= spine[last].v) last++;
            for (int i = 0; i < Pieces; i++)
            {
                var low = spine[last * i / Pieces];
                var high = spine[last * (i + 1) / Pieces];
                Vector3 a = low.center, b = high.center;
                if (i == 0) a.y = Mathf.Max(0f, a.y);
                var capsule = capsules[i];
                if (capsule == null)
                {
                    var child = new GameObject(ColliderName);
                    child.transform.SetParent(transform, false);
                    capsule = child.AddComponent<CapsuleCollider>();
                }
                float radius = (low.radius + high.radius) * 0.575f;
                capsule.transform.localPosition = (a + b) * 0.5f;
                capsule.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
                capsule.radius = radius;
                capsule.height = Vector3.Distance(a, b) + radius * 2f;
                capsule.enabled = true;
            }
        }

        /// <summary>
        /// Upgrades a tree that was placed by an earlier version of the kit: no rebuild, so components added
        /// to it by hand survive. Returns false when the object is not a tree of this kit.
        /// </summary>
        public static bool Adopt(GameObject tree, TreeKit kit)
        {
            if (kit == null || kit.entries == null) return false;
            var mesh = FirstMesh(tree);
            if (mesh == null) return false;
            foreach (var entry in kit.entries)
            {
                if (entry.prefab == null || FirstMesh(entry.prefab) != mesh) continue;
                var source = entry.prefab.GetComponent<KAVSTreeInfo>();
                if (source == null) return false;
                var info = tree.GetComponent<KAVSTreeInfo>();
                if (info == null) info = tree.AddComponent<KAVSTreeInfo>();
                info.contract = ContractVersion;
                info.data = source.data;
                info.SetCollidersEnabled(true);
                foreach (var r in tree.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.lightProbeUsage = LightProbeUsage.BlendProbes;
                    r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                }
                return true;
            }
            return false;
        }

        private static Mesh FirstMesh(GameObject tree)
        {
            var filter = tree.GetComponentInChildren<MeshFilter>(true);
            return filter != null ? filter.sharedMesh : null;
        }
    }
}
