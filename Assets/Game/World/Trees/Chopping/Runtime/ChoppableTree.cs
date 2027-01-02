using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>A standing tree. Put it on the root of a generated prefab (pivot at the ground).</summary>
    public sealed class ChoppableTree : ChopTarget
    {
        [Tooltip("World metres. 0 = profile value times the object scale.")]
        public float heightOverride, trunkRadiusOverride;

        /// <summary>Raised once, at the moment the tree breaks into logs.</summary>
        public event Action<ChoppableTree> Felled;

        /// <summary>What the generator says about this tree; null for other trees.</summary>
        private TreeLink _link;
        private ulong _worldTreeId;
        private bool _hasWorldIdentity, _worldFelled, _initialized;
        private Action<ulong> _onWorldTreeFelled;
        private Action<ChoppableTree> _onWorldTreeReturned;
        private bool _hasPendingLodOverride;
        private int _pendingLodOverride;
        private bool _hasRendererOverrides;
        private bool _isFelling;
        private bool _isPhysicsFalling;
        private float _lastFallContactFixedTime = -100f;

        public bool WasFelled => _worldFelled;
        public bool IsFelling => _isFelling;
        public bool IsPhysicsFalling => _isPhysicsFalling;
        public ulong WorldTreeId => _worldTreeId;

        /// <summary>Assigns stable world identity and pool callbacks before this instance can be chopped.</summary>
        public void ConfigureWorldIdentity(
            ulong worldTreeId,
            Action<ulong> onFelled,
            Action<ChoppableTree> onReturned)
        {
            _worldTreeId = worldTreeId;
            _hasWorldIdentity = true;
            _worldFelled = false;
            _isFelling = false;
            _isPhysicsFalling = false;
            _onWorldTreeFelled = onFelled;
            _onWorldTreeReturned = onReturned;
            ResetTargetState();

            // Renderer overrides are cleared only after a felled tree has returned to the
            // inactive pool. Staging must not mutate renderer state or activate PhysX objects.
            SetLodOverride(-1);

            if (_initialized) ResetHealth();
        }

        private void SetLodOverride(int lod)
        {
            var lodGroup = GetComponent<LODGroup>();
            if (lodGroup == null)
            {
                _hasPendingLodOverride = false;
                return;
            }

            if (!lodGroup.enabled || !lodGroup.gameObject.activeInHierarchy)
            {
                _pendingLodOverride = lod;
                _hasPendingLodOverride = true;
                return;
            }

            lodGroup.ForceLOD(lod);
            _hasPendingLodOverride = false;
        }

        private void OnEnable()
        {
            // ConfigureWorldIdentity can run while an ancestor chunk is inactive.
            // Apply the queued override only after Unity has enabled this LODGroup.
            if (_hasPendingLodOverride)
                SetLodOverride(_pendingLodOverride);
        }

        protected override int MaxHealth => profile != null ? profile.treeHealth : 1;
        protected override Transform ShakeRoot => transform;

        private float Scale => transform.lossyScale.y;
        private float Height => heightOverride > 0f ? heightOverride : (_link?.height ?? profile.height) * Scale;
        private float Radius => trunkRadiusOverride > 0f ? trunkRadiusOverride : (_link?.trunkRadius ?? profile.trunkRadius) * Scale;
        private float CrownRadius => (_link?.crownRadius ?? profile.crownRadius) * Scale;
        /// <summary>Height of the middle of the crown above the foot.</summary>
        private float CrownHeight(float share) => _link != null ? _link.crownCenter.y * Scale : Height * share;

        private void Start()
        {
            PrepareForWorld();
        }

        /// <summary>
        /// Prepares gameplay metadata and shared chopping materials without touching Renderer state
        /// or enabling streamed physics objects. KAVSTreeChunk runs this inside its time-budgeted
        /// staging queue so the first Start after publication is effectively empty.
        /// </summary>
        internal void PrepareForWorld()
        {
            if (_initialized)
                return;

            // Profile and foliage colours are available directly from the baked immutable metadata.
            // Keep the full trunk-spine adapter lazy: almost every forest tree is never chopped.
            var treeInfo = GetComponent<KAVS.World.Trees.KAVSTreeInfo>();
            var treeData = treeInfo != null && treeInfo.contract == KAVS.World.Trees.KAVSTreeInfo.ContractVersion
                ? treeInfo.data
                : null;
            if (profile == null)
                profile = ChopProfiles.ForName(treeData != null ? treeData.species : gameObject.name);
            if (treeData != null)
                profile = ChopProfiles.Variant(profile, treeData.bark, treeData.foliageA, treeData.foliageB);

            // Streamed trees create detailed trunk colliders only after publication and only
            // inside colliderRadius. Standalone/editor trees retain their previous collider setup.
            var treeChunk = GetComponentInParent<KAVS.World.Trees.Chopping.KAVSTreeChunk>();
            if (treeInfo != null && treeChunk == null)
                treeInfo.SetCollidersEnabled(true);
            else if (treeInfo == null && GetComponentInChildren<Collider>() == null)
            {
                var capsule = gameObject.AddComponent<CapsuleCollider>();
                float s = Mathf.Max(0.01f, Scale);
                capsule.radius = Radius * 1.2f / s;
                capsule.height = Height * 0.6f / s;
                capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
            }

            ChopAssets.TryTag(gameObject, "ChopTree");
            ChopAssets.Surfaces(profile);
            _initialized = true;
            ResetHealth();
        }

        private void EnsureTreeLink()
        {
            if (_link == null)
                _link = TreeLink.Read(gameObject);
        }

        protected override void OnHit(HitInfo hit)
        {
            // The trunk profile is copied once, only when this tree first receives an axe hit.
            EnsureTreeLink();
            Vector3 point = hit.point;
            Color wood = profile.sapwood;
            ChopFx.Burst(ChopFx.ChipShape(profile), point, 0.08f, profile.hitChips, wood, profile.ring, -hit.direction, 2.6f, 0.16f);
            ChopFx.Burst(ChopShape.Dust, point, 0.1f, 2, profile.sapwood, profile.bark, -hit.direction, 1f, 0.28f);
            // a little of the crown comes loose from its lower side
            Vector3 crown = transform.position + Vector3.up * CrownHeight(0.62f);
            ChopFx.Burst(ChopFx.FoliageShape(profile.foliage), crown, CrownRadius * 0.65f, profile.hitFoliage,
                profile.foliageA, profile.foliageB, Vector3.down * 0.3f, 0.8f, 0.26f);
            if (profile.hitPrefab != null) ChopFx.Override(profile.hitPrefab, point, -hit.direction);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_isFelling)
                _lastFallContactFixedTime = Time.fixedTime;
        }

        private void OnCollisionStay(Collision collision)
        {
            if (_isFelling)
                _lastFallContactFixedTime = Time.fixedTime;
        }

        protected override void OnDepleted(HitInfo hit)
        {
            // Keep this safe if OnDepleted is invoked by a future gameplay path that bypasses OnHit.
            EnsureTreeLink();
            if (_hasWorldIdentity && !_worldFelled)
            {
                _worldFelled = true;
                _onWorldTreeFelled?.Invoke(_worldTreeId);
            }

            _isFelling = true;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            StartCoroutine(Fall(hit.direction));
        }

        private IEnumerator Fall(Vector3 direction)
        {
            float scale = Scale;
            float height = Height;
            float radius = Radius;
            float stumpHeight = profile.stumpHeight * scale;
            Vector3 foot = transform.position;
            Quaternion standing = transform.rotation;
            Quaternion yaw = Quaternion.Euler(0f, standing.eulerAngles.y, 0f);

            direction.y = 0f;
            direction = direction.sqrMagnitude > 1e-5f ? direction.normalized : standing * Vector3.forward;
            Vector3 fallAxis = Vector3.Cross(Vector3.up, direction).normalized;
            if (fallAxis.sqrMagnitude < 1e-5f)
                fallAxis = Vector3.right;

            Vector3 pivot = foot + Vector3.up * stumpHeight;
            var renderers = GetComponentsInChildren<Renderer>();
            MatchTwigs(renderers);
            var block = new MaterialPropertyBlock();

            // The cut is made through the real generated trunk when its typed spine is available.
            bool real = _link != null && _link.spine != null && _link.spine.Length > 1;
            float cut = 0f;
            Vector3 cutLocal = Vector3.zero;
            ChopStump stump;
            GameObject face = null;
            if (real)
            {
                cut = _link.DistanceAtHeight(profile.stumpHeight);
                cutLocal = _link.At(cut).center;
                pivot = transform.TransformPoint(cutLocal);
                var rings = ToSpace(_link.Span(0f, cut), foot, yaw);
                stump = ChopStump.Create(profile, foot, yaw, radius, stumpHeight,
                    ChopMeshes.TrunkStump(profile, rings, Random.Range(0, 1000)), ChopMeshes.TrunkHull(rings));
                Block(renderers, block, "_CutHeight", material => cutLocal.y);
                face = CutFace(cut);
            }
            else
            {
                stump = ChopStump.Create(profile, foot, yaw, radius, stumpHeight);
            }

            ChopFx.Burst(ChopFx.ChipShape(profile), pivot, radius, profile.logChips,
                profile.sapwood, profile.ring, direction * 0.4f, 3f, 0.18f);

            // Lock the high-detail trunk/crown while it moves and stop the standing-tree wind.
            var lods = GetComponent<LODGroup>();
            if (lods != null)
                SetLodOverride(0);
            Block(renderers, block, "_WindAmount", material => 0f);

            // KAVSTreeInfo owns the four trunk-only capsules. Rebuild/synchronize them after
            // OnDepleted disabled all colliders; foliage remains render-only and has no PhysX body.
            var treeInfo = GetComponent<KAVS.World.Trees.KAVSTreeInfo>();
            if (treeInfo != null)
            {
                treeInfo.SyncColliders();
            }
            else
            {
                var capsule = GetComponent<CapsuleCollider>();
                if (capsule == null)
                    capsule = gameObject.AddComponent<CapsuleCollider>();
                float localScale = Mathf.Max(0.01f, Scale);
                capsule.radius = radius * 1.2f / localScale;
                capsule.height = Mathf.Max(height * 0.65f / localScale, capsule.radius * 2f);
                capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
                capsule.enabled = true;
            }

            // The Rigidbody exists only during the fall. Choppable trees are static render
            // objects while standing; adding this transient body keeps the usual forest cheap.
            Rigidbody body = GetComponent<Rigidbody>();
            bool createdBody = body == null;
            if (createdBody)
                body = gameObject.AddComponent<Rigidbody>();

            bool previousKinematic = body.isKinematic;
            bool previousGravity = body.useGravity;
            float previousMass = body.mass;
            Vector3 previousCenterOfMass = body.centerOfMass;
            float previousLinearDamping = body.linearDamping;
            float previousAngularDamping = body.angularDamping;
            float previousMaxLinearVelocity = body.maxLinearVelocity;
            float previousMaxAngularVelocity = body.maxAngularVelocity;
            float previousMaxDepenetrationVelocity = body.maxDepenetrationVelocity;
            int previousSolverIterations = body.solverIterations;
            int previousSolverVelocityIterations = body.solverVelocityIterations;
            CollisionDetectionMode previousCollisionMode = body.collisionDetectionMode;
            RigidbodyInterpolation previousInterpolation = body.interpolation;
            Vector3 previousLinearVelocity = body.linearVelocity;
            Vector3 previousAngularVelocity = body.angularVelocity;

            float localHeight = height / Mathf.Max(0.01f, scale);
            body.mass = Mathf.Clamp(Mathf.PI * radius * radius * height * 80f, 60f, 1200f);
            body.centerOfMass = Vector3.up * (localHeight * 0.45f);
            body.useGravity = true;
            body.isKinematic = false;
            _isPhysicsFalling = true;
            body.linearDamping = 0.2f;
            body.angularDamping = 1.1f;
            body.maxLinearVelocity = 8f;
            body.maxAngularVelocity = 4f;
            body.maxDepenetrationVelocity = 2.5f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 8;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.WakeUp();

            // A controlled rotational impulse starts the fall away from the hit direction.
            // Ground contact and settling, not a Transform animation, decide when the tree breaks.
            _lastFallContactFixedTime = -100f;
            body.AddTorque(fallAxis * body.mass * height * 1.2f, ForceMode.Impulse);
            body.AddForce(direction * body.mass * 0.12f, ForceMode.Impulse);

            float minimumFallTime = Mathf.Max(Time.fixedDeltaTime, profile.fallDuration);
            float maximumFallTime = Mathf.Max(4f, minimumFallTime * 4f);
            float elapsed = 0f;
            float settledTime = 0f;
            float peakAngularSpeed = 0f;
            while (elapsed < maximumFallTime)
            {
                yield return new WaitForFixedUpdate();
                if (body == null)
                    yield break;

                elapsed += Time.fixedDeltaTime;
                peakAngularSpeed = Mathf.Max(peakAngularSpeed,
                    Mathf.Abs(Vector3.Dot(body.angularVelocity, fallAxis)));

                bool touching = Time.fixedTime - _lastFallContactFixedTime <= 0.18f;
                bool settled = body.linearVelocity.sqrMagnitude < 0.09f &&
                               body.angularVelocity.sqrMagnitude < 0.09f;
                if (elapsed >= minimumFallTime && touching && settled)
                    settledTime += Time.fixedDeltaTime;
                else
                    settledTime = 0f;

                if (settledTime >= 0.35f)
                    break;
            }

            // Use the physical pose at rest to place the logs and crown. The pivot may move
            // slightly while the trunk settles, so it must be sampled from the final Transform.
            Quaternion finalRotation = transform.rotation;
            Quaternion tilt = finalRotation * Quaternion.Inverse(standing);
            Vector3 finalPivot = real
                ? transform.TransformPoint(cutLocal)
                : transform.TransformPoint(Vector3.up * (stumpHeight / Mathf.Max(0.01f, scale)));

            if (face != null)
            {
                face.SetActive(false);
                Destroy(face);
            }

            if (real)
                Block(renderers, block, "_CutHeight", material => 1e6f);

            // Stop the temporary body before creating independent log Rigidbodies and shrinking the crown.
            body.isKinematic = true;
            body.useGravity = false;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            _isPhysicsFalling = false;

            foreach (var collider in GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            if (treeInfo != null)
                treeInfo.SetCollidersEnabled(false);

            if (createdBody)
            {
                Destroy(body);
            }
            else
            {
                body.mass = previousMass;
                body.centerOfMass = previousCenterOfMass;
                body.linearDamping = previousLinearDamping;
                body.angularDamping = previousAngularDamping;
                body.maxLinearVelocity = previousMaxLinearVelocity;
                body.maxAngularVelocity = previousMaxAngularVelocity;
                body.maxDepenetrationVelocity = previousMaxDepenetrationVelocity;
                body.solverIterations = previousSolverIterations;
                body.solverVelocityIterations = previousSolverVelocityIterations;
                body.collisionDetectionMode = previousCollisionMode;
                body.interpolation = previousInterpolation;
                body.useGravity = previousGravity;
                body.linearVelocity = previousLinearVelocity;
                body.angularVelocity = previousAngularVelocity;
                body.isKinematic = previousKinematic;
            }

            float omega = peakAngularSpeed;
            if (real)
                BreakAlongTrunk(finalPivot, tilt, fallAxis, direction, omega, stump, cut);
            else
                Break(finalPivot, tilt, fallAxis, direction, omega, stump);
        }

        /// <summary>Closes the sawn butt of the falling tree, which would otherwise look into a hollow tube.</summary>
        private GameObject CutFace(float cut)
        {
            var face = new GameObject("CutFace");
            face.transform.SetParent(transform, false);
            var down = (_link.At(cut).center - _link.At(cut + 0.1f).center).normalized;
            var mesh = ChopMeshes.TrunkFace(profile, _link.At(cut), down).ToMesh("CutFace");
            ChopAssets.AddMesh(face, mesh, ChopAssets.Surfaces(profile).Wood(mesh.subMeshCount));
            return face;
        }

        /// <summary>Rings of the tree as it stands now, in the space of a new object at origin.</summary>
        private List<TrunkRing> ToSpace(List<TrunkRing> rings, Vector3 origin, Quaternion rotation)
        {
            Quaternion back = Quaternion.Inverse(rotation);
            for (int i = 0; i < rings.Count; i++)
            {
                var r = rings[i];
                r.center = back * (transform.TransformPoint(r.center) - origin);
                r.side = back * (transform.rotation * r.side);
                r.up = back * (transform.rotation * r.up);
                r.radius *= Scale;
                rings[i] = r;
            }
            return rings;
        }

        private void Block(Renderer[] renderers, MaterialPropertyBlock block, string property, Func<Material, float> value)
        {
            foreach (var r in renderers)
            {
                var material = r.sharedMaterial;
                if (material == null || !material.HasProperty(property)) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(property, value(material));
                r.SetPropertyBlock(block);
                _hasRendererOverrides = true;
            }
        }

        /// <summary>
        /// Clears chopping-only renderer overrides after the root is inactive and has left the
        /// published layout. Ordinary staged trees never touch Renderer state.
        /// </summary>
        internal void ResetRendererOverridesAfterPool()
        {
            if (!_hasRendererOverrides)
                return;

            var renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    renderers[i].SetPropertyBlock(null);
            }

            _hasRendererOverrides = false;
        }

        /// <summary>Loose twigs are lit the way this tree's crown is lit.</summary>
        private void MatchTwigs(Renderer[] renderers)
        {
            foreach (var r in renderers)
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_ShadowStrength"))
                {
                    ChopAssets.MatchFoliage(profile, r.sharedMaterial);
                    return;
                }
        }

        private void BreakAlongTrunk(Vector3 pivot, Quaternion tilt, Vector3 axis, Vector3 direction, float omega,
                                     ChopStump stump, float cut)
        {
            float scale = Scale;
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            float floor = pivot.y - profile.stumpHeight * scale;
            float end = _link.LogEnd(cut, _link.height * profile.logShare);
            int count = Mathf.Clamp(Mathf.FloorToInt((end - cut) * scale / 0.7f), 1, Mathf.Max(1, profile.logCount));
            float share = (end - cut) / count, gap = 0.02f / scale;

            var logs = new List<ChopLog>(count);
            for (int i = 0; i < count; i++)
            {
                var local = _link.Span(cut + i * share + gap, cut + (i + 1) * share - gap);
                Vector3 first = local[0].center, last = local[local.Count - 1].center;
                Quaternion rotation = transform.rotation * Quaternion.FromToRotation(Vector3.up, (last - first).normalized);
                Vector3 centre = transform.TransformPoint((first + last) * 0.5f);
                var rings = ToSpace(local, centre, rotation);

                float length = 0f, thickness = 0f;
                for (int k = 0; k < rings.Count; k++)
                {
                    thickness += rings[k].radius / rings.Count;
                    if (k > 0) length += Vector3.Distance(rings[k - 1].center, rings[k].center);
                }

                // only a log whose centre line starts under the ground is moved; grazing rims are left to physics
                float sunk = 0f;
                foreach (var ring in rings)
                {
                    Vector3 p = centre + rotation * ring.center;
                    float ground = GroundProbe.Find(p, out float g, out _) ? g : floor;
                    sunk = Mathf.Max(sunk, ground - p.y);
                }

                int seed = Random.Range(0, 10000);
                var log = ChopLog.Create(profile, centre + Vector3.up * sunk, rotation, thickness, length, floor, seed,
                    ChopMeshes.TrunkLog(profile, rings, seed), ChopMeshes.TrunkHull(rings));
                if (stump != null) log.Part(stump.GetComponent<Collider>(), 1f);
                foreach (var other in logs) log.Part(other.Box, 0.35f);
                logs.Add(log);

                if (profile.logBranch && i == count - 1)
                {
                    var middle = rings[rings.Count / 2];
                    Vector3 sky = Quaternion.Inverse(rotation) * Vector3.up;
                    sky.y = 0f;
                    Vector3 out_ = sky.sqrMagnitude > 1e-4f ? sky.normalized : Vector3.right;
                    log.AddBranch(scale, middle.center + out_ * (middle.radius * 0.75f),
                        Quaternion.FromToRotation(Vector3.right, out_) * Quaternion.Euler(0f, 0f, -Random.Range(40f, 60f)));
                }

                Vector3 velocity = Vector3.ClampMagnitude(Vector3.Cross(axis * omega, centre - pivot), 2.5f)
                                   + side * ((i % 2 == 0 ? 1f : -1f) * Random.Range(0.5f, 1.1f))
                                   + direction * 0.6f + Vector3.up * 1.1f;
                log.Launch(velocity, Random.insideUnitSphere * 1.2f);
            }
            Crown(pivot, tilt * Vector3.up, direction, floor);
        }

        private void Break(Vector3 pivot, Quaternion tilt, Vector3 axis, Vector3 direction, float omega, ChopStump stump)
        {
            float scale = Scale, height = Height, radius = Radius;
            Vector3 along = tilt * Vector3.up;
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            float floor = pivot.y - profile.stumpHeight * scale;

            int count = Mathf.Max(1, profile.logCount);
            const float gap = 0.08f;
            float usable = height * profile.logShare;
            float length = usable / count;
            float start = radius * 1.3f;
            for (int i = 0; i < count; i++)
            {
                float distance = start + i * (length + gap) + length * 0.5f;
                float r = radius * Mathf.Lerp(1f, 0.7f, count > 1 ? i / (count - 1f) : 0f);
                Vector3 centre = pivot + along * distance;
                if (GroundProbe.Find(centre, out float ground, out _)) centre.y = Mathf.Max(centre.y, ground + r + 0.03f);
                else centre.y = Mathf.Max(centre.y, floor + r + 0.03f);
                float yaw = UnityEngine.Random.Range(0f, 360f);
                bool branched = profile.logBranch && i == count - 1;
                if (branched)
                {
                    // roll the top log so that its branch side (local +X) faces the sky
                    Vector3 sky = Quaternion.Inverse(tilt) * Vector3.up;
                    yaw = Mathf.Atan2(-sky.z, sky.x) * Mathf.Rad2Deg + UnityEngine.Random.Range(-30f, 30f);
                }
                Quaternion rotation = tilt * Quaternion.Euler(0f, yaw, 0f);
                var log = ChopLog.Create(profile, centre, rotation, r, length, floor, UnityEngine.Random.Range(0, 10000));
                if (stump != null) log.Ignore(stump.GetComponent<Collider>());
                if (branched) log.AddBranch(scale);

                // what is left of the swing, plus a short kick aside
                Vector3 velocity = Vector3.ClampMagnitude(Vector3.Cross(axis * omega, along * distance), 2.5f)
                                   + side * ((i % 2 == 0 ? 1f : -1f) * UnityEngine.Random.Range(0.5f, 1.1f))
                                   + direction * 0.6f + Vector3.up * 1.1f;
                log.Launch(velocity, UnityEngine.Random.insideUnitSphere * 1.2f);
            }

            Crown(pivot, along, direction, floor);
        }

        private void Crown(Vector3 pivot, Vector3 along, Vector3 direction, float floor)
        {
            float scale = Scale, height = Height;
            Vector3 crown = pivot + along * Mathf.Max(1f, CrownHeight(0.68f) - profile.stumpHeight * scale);
            float spread = CrownRadius;
            if (GroundProbe.Find(crown, out float low, out _)) crown.y = Mathf.Max(crown.y, low + 0.5f);
            else crown.y = Mathf.Max(crown.y, floor + 0.5f);

            var sprig = profile.branchMesh != null ? profile.branchMesh : ChopAssets.Sprig(profile.foliage);
            for (int i = 0; i < profile.branchCount; i++)
            {
                Vector3 offset = UnityEngine.Random.insideUnitSphere * spread * 0.6f;
                offset.y = Mathf.Abs(offset.y) * 0.6f;
                Vector3 velocity = offset.normalized * UnityEngine.Random.Range(1f, 3f) + direction * 0.8f + Vector3.up * UnityEngine.Random.Range(1.5f, 3.5f);
                ChopDebris.Branch(profile, sprig, crown + offset, UnityEngine.Random.rotation, velocity,
                    scale * UnityEngine.Random.Range(0.8f, 1.25f), floor);
            }

            ChopFx.Burst(ChopFx.FoliageShape(profile.foliage), crown, spread * 0.75f, profile.crownBurst,
                profile.foliageA, profile.foliageB, direction * 0.4f, 2.4f, 0.4f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 p = pivot + along * (height * i / 6f);
                p.y = GroundProbe.Find(p, out float g, out _) ? g + 0.2f : floor + 0.2f;
                ChopFx.Burst(ChopShape.Dust, p, 0.5f, 3, new Color(0.86f, 0.8f, 0.66f), new Color(0.72f, 0.66f, 0.52f), Vector3.zero, 1.6f, 0.65f);
            }
            if (profile.chopPrefab != null) ChopFx.Override(profile.chopPrefab, crown, direction);

            Felled?.Invoke(this);
            if (_onWorldTreeReturned != null)
            {
                ShrinkAway.Begin(gameObject, 0.25f, crown, () =>
                {
                    _isFelling = false;
                    _onWorldTreeReturned(this);
                }, false);
            }
            else
            {
                ShrinkAway.Begin(gameObject, 0.25f, crown, () => _isFelling = false);
            }
        }
    }
}
