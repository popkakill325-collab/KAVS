using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>What stays behind. Pivot at the base, so it sinks into the ground when removed.</summary>
    public sealed class ChopStump : ChopTarget
    {
        private float _radius, _height;
        private Transform _visual;
        private Mesh _mesh, _hull;

        protected override int MaxHealth => profile.stumpHealth;
        protected override Transform ShakeRoot => _visual;

        public static ChopStump Create(TreeProfile profile, Vector3 position, Quaternion rotation, float radius, float height,
                                       MeshData shape = null, MeshData collision = null)
        {
            var go = new GameObject(profile.matchName + "_Stump");
            go.transform.SetPositionAndRotation(position, rotation);
            var stump = go.AddComponent<ChopStump>();
            stump.profile = profile;
            stump._radius = radius;
            stump._height = height;

            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            stump._visual = visual.transform;
            stump._mesh = (shape ?? ChopMeshes.Stump(profile, radius, height, Random.Range(0, 1000))).ToMesh("Stump");
            ChopAssets.AddMesh(visual, stump._mesh, ChopAssets.Surfaces(profile).Wood(stump._mesh.subMeshCount));

            stump._hull = (collision ?? ChopMeshes.Prism(radius * 1.2f, 0f, height)).ToMesh("StumpHull");
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = stump._hull;
            collider.convex = true;
            ChopAssets.TryTag(go, "ChopStump");
            stump.ResetHealth();
            if (profile.stumpLifetime > 0f) stump.Invoke(nameof(Vanish), profile.stumpLifetime);
            return stump;
        }

        protected override void OnHit(HitInfo hit)
        {
            ChopFx.Burst(ChopFx.ChipShape(profile), hit.point, 0.08f, profile.logChips, profile.sapwood, profile.ring, -hit.direction * 0.5f, 2.4f, 0.16f);
            if (profile.hitPrefab != null) ChopFx.Override(profile.hitPrefab, hit.point, -hit.direction);
        }

        protected override void OnDepleted(HitInfo hit) => Vanish();

        private void Vanish()
        {
            CancelInvoke();
            Vector3 foot = transform.position;
            float height = _height, radius = _radius;
            var p = profile;
            ShrinkAway.Begin(gameObject, 0.32f, foot, () =>
            {
                Vector3 centre = foot + Vector3.up * (height * 0.4f);
                ChopFx.Burst(ChopFx.ChipShape(p), centre, radius, p.vanishBits, p.sapwood, p.bark, Vector3.up * 0.4f, 2.2f, 0.16f);
                ChopFx.Burst(ChopShape.Dust, centre, radius, p.vanishBits, p.sapwood, p.ring, Vector3.zero, 1.4f, 0.45f);
                if (p.vanishPrefab != null) ChopFx.Override(p.vanishPrefab, centre, Vector3.up);
            });
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_hull);
        }
    }
}
