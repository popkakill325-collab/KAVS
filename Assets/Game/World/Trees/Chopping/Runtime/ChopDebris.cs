using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>
    /// Twigs and split wood: a ballistic arc with one soft bounce and a ground snap. No rigidbody and no
    /// collider, so any number of them costs the physics engine nothing and they never push each other.
    /// </summary>
    public sealed class ChopDebris : MonoBehaviour
    {
        private const float Gravity = 9.81f;

        private TreeProfile _profile;
        private Vector3 _velocity, _spin;
        private Quaternion _flat;
        private float _age, _probe, _ground, _clearance, _life, _pull;
        private bool _resting, _bounced, _wood;
        private Mesh _owned;

        public static void Branch(TreeProfile profile, Mesh sprig, Vector3 position, Quaternion rotation, Vector3 velocity, float scale, float floor)
        {
            var go = new GameObject(profile.matchName + "_Branch");
            go.transform.localScale = Vector3.one * scale;
            var set = ChopAssets.Surfaces(profile);
            var leaves = set.Leaf;
            // a palm's rib is green like its leaflets, not ringed bark
            var wood = profile.foliage == FoliageKind.Fronds ? leaves : set.bark;
            var materials = sprig.subMeshCount > 1 ? new[] { wood, leaves } : new[] { leaves };
            ChopAssets.AddMesh(go, sprig, materials);
            var d = go.AddComponent<ChopDebris>();
            d.Init(profile, position, rotation, velocity, floor, 0.12f * scale);
            d._life = profile.branchLifetime * Random.Range(0.8f, 1.3f);
        }

        /// <summary>Turns an attached branch into falling debris.</summary>
        public static void Drop(GameObject branch, TreeProfile profile, Vector3 velocity, float floor)
        {
            var t = branch.transform;
            t.SetParent(null, true);
            var d = branch.AddComponent<ChopDebris>();
            d.Init(profile, t.position, t.rotation, velocity, floor, 0.12f * t.localScale.y);
            d._spin *= 0.35f;   // a big branch turns lazily
            d._life = profile.branchLifetime * 1.6f;
        }

        public static void Wood(TreeProfile profile, Vector3 position, Quaternion rotation, Vector3 velocity, float radius, float length, float floor)
        {
            var go = new GameObject(profile.matchName + "_Wood");
            var mesh = ChopMeshes.SplitWood(profile, radius, length, Random.Range(0, 1000)).ToMesh("SplitWood");
            ChopAssets.AddMesh(go, mesh, ChopAssets.Surfaces(profile).Wood(mesh.subMeshCount));
            var d = go.AddComponent<ChopDebris>();
            d.Init(profile, position, rotation, velocity, floor, radius * 0.55f);
            d._owned = mesh;
            d._wood = true;
            d._life = 60f;
        }

        private void Init(TreeProfile profile, Vector3 position, Quaternion rotation, Vector3 velocity, float floor, float clearance)
        {
            _profile = profile;
            transform.SetPositionAndRotation(position, rotation);
            _velocity = velocity;
            _spin = Random.insideUnitSphere * 360f;
            _ground = floor;
            _clearance = clearance;
            if (GroundProbe.Find(position, out float g, out _)) _ground = g;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_wood && _age > 0.6f && Collect(dt)) return;
            if (_age > _life) { Vanish(); return; }
            if (_resting)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, _flat, 1f - Mathf.Exp(-dt * 14f));
                return;
            }

            _velocity.y -= Gravity * dt;
            _velocity *= 1f - 0.6f * dt;
            Vector3 p = transform.position + _velocity * dt;
            transform.Rotate(_spin * dt, Space.World);

            _probe -= dt;
            if (_probe <= 0f)
            {
                _probe = 0.1f;
                if (GroundProbe.Find(p, out float g, out _)) _ground = g;
            }
            if (_velocity.y < 0f && p.y <= _ground + _clearance)
            {
                p.y = _ground + _clearance;
                if (!_bounced && _velocity.y < -2.5f)
                {
                    _bounced = true;
                    _velocity = new Vector3(_velocity.x * 0.35f, -_velocity.y * 0.2f, _velocity.z * 0.35f);
                    _spin *= 0.35f;
                }
                else Rest();
            }
            transform.position = p;
        }

        /// <summary>Lay the long axis flat on the ground.</summary>
        private void Rest()
        {
            _resting = true;
            Vector3 normal = GroundProbe.Find(transform.position, out _, out Vector3 n) ? n : Vector3.up;
            Vector3 along = transform.up;
            Vector3 target = Vector3.ProjectOnPlane(along, normal);
            if (target.sqrMagnitude < 0.01f) target = Vector3.ProjectOnPlane(transform.right, normal);
            _flat = Quaternion.FromToRotation(along, target.normalized) * transform.rotation;
        }

        private bool Collect(float dt)
        {
            var inventory = WoodInventory.Active;
            if (inventory == null) return false;
            Vector3 target = inventory.transform.position + Vector3.down * 0.5f;
            Vector3 flat = target - transform.position;
            flat.y = 0f;
            if (_pull <= 0f && flat.magnitude > inventory.magnetRadius) return false;
            _pull += 25f * dt;
            transform.position = Vector3.MoveTowards(transform.position, target, _pull * dt);
            if ((transform.position - target).sqrMagnitude > 0.16f) return true;
            inventory.Add(_profile, 1);
            ShrinkAway.Begin(gameObject, 0.15f, transform.position);
            enabled = false;
            return true;
        }

        private void Vanish()
        {
            enabled = false;
            var p = _profile;
            Vector3 position = transform.position;
            ShrinkAway.Begin(gameObject, 0.3f, position, () =>
                ChopFx.Burst(ChopFx.FoliageShape(p.foliage), position, 0.25f, p.vanishBits, p.foliageA, p.foliageB, Vector3.up * 0.6f, 1f, 0.2f));
        }

        private void OnDestroy()
        {
            if (_owned != null) Destroy(_owned);
        }
    }
}
