using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>A rigid log with its own hit box. Settles quickly and then stops simulating.</summary>
    public sealed class ChopLog : ChopTarget
    {
        private const float MaxSpeed = 6f, MaxSpin = 7f;

        private Rigidbody _body;
        private Collider _collider;
        private Transform _visual;
        private Mesh _mesh, _hull;
        private float _radius, _length, _floor, _age, _calm, _lastContact = -10f;
        private bool _hasGround;
        private GameObject _branch;

        private static readonly Collider[] Nearby = new Collider[32];

        protected override int MaxHealth => profile.logHealth;
        protected override Transform ShakeRoot => _visual;
        protected override float ShakeAngle => 6f;

        public static ChopLog Create(TreeProfile profile, Vector3 position, Quaternion rotation, float radius, float length, float floor, int seed,
                                     MeshData shape = null, MeshData collision = null)
        {
            var go = new GameObject(profile.matchName + "_Log");
            go.transform.SetPositionAndRotation(position, rotation);
            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            var mesh = (shape ?? ChopMeshes.Log(profile, radius, length, seed)).ToMesh("Log");
            ChopAssets.AddMesh(visual, mesh, ChopAssets.Surfaces(profile).Wood(mesh.subMeshCount));

            var hull = (collision ?? ChopMeshes.Prism(radius, -length * 0.5f, length * 0.5f)).ToMesh("LogHull");
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = hull;
            collider.convex = true;
            collider.sharedMaterial = ChopAssets.Wood;

            var body = go.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(2f, Mathf.PI * radius * radius * length * 60f);
            body.linearDamping = 0.5f;
            body.angularDamping = 2.2f;
            body.maxLinearVelocity = MaxSpeed;
            body.maxAngularVelocity = MaxSpin;
            body.maxDepenetrationVelocity = 1.5f;
            body.sleepThreshold = 0.05f;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var log = go.AddComponent<ChopLog>();
            log.profile = profile;
            log._body = body;
            log._collider = collider;
            log._visual = visual.transform;
            log._mesh = mesh;
            log._hull = hull;
            log._radius = radius;
            log._length = length;
            log._floor = floor;
            log._hasGround = GroundProbe.Find(position, out _, out _);
            ChopAssets.TryTag(go, "ChopLog");
            log.ResetHealth();
            return log;
        }

        /// <summary>One leafy branch on the log's local +X side, leaning toward the old crown.</summary>
        public void AddBranch(float scale) =>
            AddBranch(scale, new Vector3(_radius * 0.75f, _length * 0.1f, 0f), Quaternion.Euler(0f, 0f, -Random.Range(40f, 60f)));

        public void AddBranch(float scale, Vector3 position, Quaternion rotation)
        {
            _branch = new GameObject(profile.matchName + "_LogBranch");
            _branch.transform.SetParent(_visual, false);
            _branch.transform.localPosition = position;
            _branch.transform.localRotation = rotation;
            _branch.transform.localScale = Vector3.one * scale;

            var set = ChopAssets.Surfaces(profile);
            var leaf = set.Leaf;
            bool frond = profile.foliage == FoliageKind.Fronds;
            Mesh branchMesh = ChopAssets.Branch(profile.foliage);
            if (frond)
                ChopAssets.AddMesh(_branch, branchMesh, leaf, leaf);
            else
                ChopAssets.AddMesh(_branch, branchMesh, set.bark, leaf, set.end);
        }

        public void Ignore(Collider other)
        {
            if (other != null) Physics.IgnoreCollision(_collider, other, true);
        }

        /// <summary>Neighbouring logs touch end to end; let them part before they may collide.</summary>
        public void Part(Collider other, float seconds)
        {
            Ignore(other);
            StartCoroutine(Rejoin(other, seconds));
        }

        private System.Collections.IEnumerator Rejoin(Collider other, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
            if (other != null && other.enabled && _collider.enabled) Physics.IgnoreCollision(_collider, other, false);
        }

        public Collider Box => _collider;

        public void Launch(Vector3 velocity, Vector3 spin)
        {
            _body.linearVelocity = Vector3.ClampMagnitude(velocity, MaxSpeed);
            _body.angularVelocity = Vector3.ClampMagnitude(spin, MaxSpin);
        }

        /// <summary>Lets a frozen log fall again, for when its support has gone.</summary>
        public void Wake()
        {
            if (!IsAlive) return;
            _body.isKinematic = false;
            _body.WakeUp();
            _age = 0f;
            _calm = 0f;
        }

        private void Freeze()
        {
            if (_body.isKinematic) return;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.interpolation = RigidbodyInterpolation.None;
            _body.isKinematic = true;
        }

        private void OnCollisionEnter(Collision collision) => _lastContact = Time.fixedTime;
        private void OnCollisionStay(Collision collision) => _lastContact = Time.fixedTime;

        private void FixedUpdate()
        {
            if (!IsAlive || _body.isKinematic) return;
            _age += Time.fixedDeltaTime;

            // no ground collider under the tree: rest on the height the tree stood at
            // (with a ground collider this is only a safety net far below it)
            if (_body.position.y < (_hasGround ? _floor - 3f : _floor + _radius))
            {
                Vector3 p = _body.position;
                p.y = _floor + _radius;
                Freeze();
                _body.position = p;
                transform.position = p;
                return;
            }

            bool grounded = Time.fixedTime - _lastContact < 0.15f || _body.IsSleeping();
            bool still = _body.linearVelocity.sqrMagnitude < 0.05f && _body.angularVelocity.sqrMagnitude < 0.2f;
            _calm = grounded && still ? _calm + Time.fixedDeltaTime : 0f;
            // a log that keeps creeping down a slope is damped harder, then pinned
            bool late = _age > 2.5f;
            _body.linearDamping = late ? 3f : 0.5f;
            _body.angularDamping = late ? 8f : 2.2f;
            if (_calm > 0.35f || (_age > 4f && grounded)) Freeze();
        }

        protected override void OnHit(HitInfo hit)
        {
            ChopFx.Burst(ChopFx.ChipShape(profile), hit.point, 0.08f, profile.logChips, profile.sapwood, profile.ring,
                Vector3.up * 0.6f - hit.direction * 0.3f, 2.4f, 0.15f);
            ChopFx.Burst(ChopShape.Dust, hit.point, 0.1f, 3, profile.sapwood, profile.ring, Vector3.up * 0.3f, 1f, 0.3f);
            if (profile.hitPrefab != null) ChopFx.Override(profile.hitPrefab, hit.point, -hit.direction);
        }

        protected override void OnDepleted(HitInfo hit)
        {
            Vector3 centre = transform.position, axis = transform.up;
            var p = profile;
            if (_branch != null)
            {
                // the branch outlives the log: it tumbles off on its own
                Vector3 away = _branch.transform.position - centre;
                ChopDebris.Drop(_branch, p, away.normalized * 1.2f + Vector3.up * 2.5f, _floor);
                _branch = null;
            }
            float radius = _radius;
            int pieces = Mathf.Max(0, p.woodPerLog);
            for (int i = 0; i < pieces; i++)
            {
                float t = pieces > 1 ? i / (pieces - 1f) - 0.5f : 0f;
                Vector3 position = centre + axis * (t * _length * 0.6f) + Vector3.up * radius;
                Vector3 velocity = Vector3.up * Random.Range(2f, 3f) + Random.insideUnitSphere * 1.2f;
                ChopDebris.Wood(p, position, transform.rotation, velocity, radius * 0.75f, Mathf.Min(0.9f, _length * 0.4f), _floor);
            }
            ChopFx.Burst(ChopFx.ChipShape(p), centre, radius, p.logChips * 2, p.sapwood, p.ring, Vector3.up * 0.7f, 2.8f, 0.17f);
            if (p.chopPrefab != null) ChopFx.Override(p.chopPrefab, centre, Vector3.up);

            ShrinkAway.Begin(gameObject, 0.28f, centre + Vector3.down * radius, () =>
            {
                ChopFx.Burst(ChopShape.Dust, centre, radius, p.vanishBits, p.sapwood, p.ring, Vector3.zero, 1.3f, 0.4f);
                if (p.vanishPrefab != null) ChopFx.Override(p.vanishPrefab, centre, Vector3.up);
            });

            // anything that rested on this log may fall now
            int count = Physics.OverlapSphereNonAlloc(centre, _length, Nearby);
            for (int i = 0; i < count; i++)
            {
                var other = Nearby[i].GetComponentInParent<ChopLog>();
                if (other != null && other != this) other.Wake();
            }
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_hull);
        }
    }
}
