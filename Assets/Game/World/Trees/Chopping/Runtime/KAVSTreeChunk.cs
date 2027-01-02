using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using KAVS.World.Trees;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>
    /// Owns the individually addressable tree instances belonging to one streamed Terrain chunk.
    /// Instantiation is pumped by InfiniteTerrain so publishing a chunk cannot instantiate its whole forest in one frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KAVSTreeChunk : MonoBehaviour
    {
        private sealed class Slot
        {
            public ulong id;
            public int variant;
            public GameObject root;
            public ChoppableTree choppable;
            public Renderer[] renderers;
            public TreeKit kit;
            public float baseLodGroupSize;
            public bool used;
            public bool published;
            public bool pooledForReuse;
        }

        private readonly List<Slot> _slots = new List<Slot>(96);
        private readonly Stack<Slot>[] _reusableSlotsByVariant =
            new Stack<Slot>[ForestLayout.VariantCount];
        private readonly Dictionary<ulong, Slot> _slotsById = new Dictionary<ulong, Slot>(128);
        private readonly HashSet<ulong> _fellingTreeIds = new HashSet<ulong>();
        private readonly List<TreeSpawnData> _pending = new List<TreeSpawnData>(96);
        private Transform _stagingRoot;
        private int _pendingCursor;
        private bool _pendingReady;
        private bool _warnedInvalidVariant;
        private bool _collisionsEnabled;
        private bool _applyInProgress;
        private bool _hasDeferredCollisionState;
        private bool _deferredCollisionsEnabled;
        private bool _renderingEnabled = true;
        private TreeKit _kit;
        private Func<ulong, bool> _isFelled;
        private Action<ulong> _markFelled;
        private bool _interactiveMode = true;

        // Match generated tree bases to Unity Terrain's sampled/interpolated surface.
        // BuildPropsJob evaluates the continuous WorldField, while Terrain renders its 65x65 heightmap.
        private TerrainData _terrainSurface;
        private float _terrainBaseHeight;
        private float _terrainChunkSize;

        // Far trees share the same two-triangle, eight-view impostor as the Tree Kit LOD4.
        // Their pivots are stored in TEXCOORD2 so a combined chunk mesh still faces the camera
        // independently per tree instead of treating the whole chunk as one billboard.
        // Kit.asset is intentionally stable: TreeKitBuilder updates this ScriptableObject in place.
        // Cache identity must therefore include the generated build, not only the Unity object reference.
        private TreeKit _farAssetsKit;
        private string _farAssetsBuildId;
        private Mesh[] _farMeshes;
        private Matrix4x4[] _farMeshToRoot;
        private Material _farMaterial;
        private readonly List<CombineInstance> _farCombine = new List<CombineInstance>(128);
        private readonly List<ulong> _farTreeIds = new List<ulong>(128);
        private readonly List<Vector4> _farTreeData = new List<Vector4>(512);
        private CombineInstance[] _farCombineScratch;
        private GameObject _farBatchObject;
        private MeshFilter _farMeshFilter;
        private MeshRenderer _farMeshRenderer;
        // Number of trees in the currently published far mesh. Keep this separate from
        // _farCombine, which is staging data and is cleared before a replacement is ready.
        private int _publishedFarTreeCount;
        private int _preparedFarTreeCount;
        private bool _preparedFarBatchReady;
        private Mesh _farMesh;
        private Mesh _farStagingMesh;
        private bool _warnedMissingFarImpostor;
        private Camera _lodCamera;
        private static bool _warnedMissingLodCamera;
        private static bool _warnedInvalidLodGroup;
        private bool _applyFailed;
        private string _applyFailureReason;
        private string _lastApplyFailure;
        private Bounds _farBounds;
        private bool _hasFarBounds;

        private void Awake()
        {
            EnsureStagingRoot();
        }

        private Transform EnsureStagingRoot()
        {
            if (_stagingRoot != null)
                return _stagingRoot;

            var staging = new GameObject("Staged Trees");
            staging.transform.SetParent(transform, false);
            staging.SetActive(false);
            _stagingRoot = staging.transform;
            return _stagingRoot;
        }

        private void OnEnable()
        {
            // A Terrain chunk can be deactivated for streaming and later reactivated.
            // Reapply state only to the last committed trees, never to staging instances.
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (!slot.published || slot.root == null || !slot.root.activeSelf)
                    continue;

                ApplyRenderingState(slot);
                ApplyCollisionState(slot);
            }

            if (_farMeshRenderer != null && _farBatchObject != null && _farBatchObject.activeSelf)
                _farMeshRenderer.forceRenderingOff = !_renderingEnabled;
        }

        public bool HasPending => _pendingReady && _pendingCursor < _pending.Count;
        public bool ApplyFailed => _applyFailed;
        public int PendingTreeCount => HasPending ? _pending.Count - _pendingCursor : 0;

        /// <summary>Current trees represented by this chunk: live prefab instances or far impostors.</summary>
        public int RuntimeTreeCount
        {
            get
            {
                // Staged roots stay hidden until commit. Count only the last committed
                // prefab representation and the currently published far mesh.
                int count = 0;
                for (int i = 0; i < _slots.Count; i++)
                {
                    Slot slot = _slots[i];
                    if (slot.published && slot.root != null && slot.root.activeInHierarchy)
                        count++;
                }

                if (_farMeshRenderer != null && _farMeshRenderer.enabled &&
                    _farMesh != null && _farMesh.vertexCount > 0)
                    count += _publishedFarTreeCount;

                return count;
            }
        }

        public bool HasFellingTrees
        {
            get
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    Slot slot = _slots[i];
                    if (slot.root != null && slot.root.activeSelf &&
                        slot.choppable != null && slot.choppable.IsFelling)
                        return true;
                }
                return false;
            }
        }

        public void SetTerrainSurface(TerrainData terrainData, float baseHeight, float chunkSize)
        {
            _terrainSurface = terrainData;
            _terrainBaseHeight = baseHeight;
            _terrainChunkSize = chunkSize > 0f ? chunkSize : 0f;
        }

        public void BeginApply(TreeKit kit, Func<ulong, bool> isFelled, Action<ulong> markFelled,
                               bool interactive = true)
        {
            bool kitReferenceChanged = _kit != kit;
            bool kitBuildChanged = !kitReferenceChanged && _farAssetsKit == kit &&
                !string.Equals(_farAssetsBuildId, kit != null ? kit.BuildId : null, StringComparison.Ordinal);
            if (kitReferenceChanged || kitBuildChanged)
            {
                ClearFarAssetCache();
                ClearReusableSlotStacks();
            }

            _kit = kit;
            _isFelled = isFelled;
            _markFelled = markFelled;
            _interactiveMode = interactive;
            _applyFailed = false;
            _applyFailureReason = null;
            _applyInProgress = true;
            _hasDeferredCollisionState = false;
            _pending.Clear();
            _pendingCursor = 0;
            _pendingReady = false;
            _farCombine.Clear();
            _farTreeIds.Clear();
            _farTreeData.Clear();
            _fellingTreeIds.Clear();
            _hasFarBounds = false;
            _preparedFarTreeCount = 0;
            _preparedFarBatchReady = false;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                bool isFelling = slot.choppable != null && slot.choppable.IsFelling;
                if (isFelling)
                    _fellingTreeIds.Add(slot.id);

                // A new layout supersedes any unfinished staging roots from an older apply.
                // Keep committed roots and active felling objects alive until the new layout commits.
                if (!slot.published && !isFelling && slot.root != null && slot.root.activeSelf)
                    slot.root.SetActive(false);

                slot.used = isFelling;
                if (!slot.published && !isFelling)
                    PushReusable(slot);
            }
        }

        public void Enqueue(TreeSpawnData spawn)
        {
            if (!_pendingReady)
                _pending.Add(spawn);
        }

        public void EndApply()
        {
            _pendingReady = true;
            if (HasPending)
                return;

            try
            {
                CompleteApply();
            }
            catch (Exception exception)
            {
                AbortApply("Tree chunk apply failed while publishing its completed layout.", exception);
            }
        }

        public bool PumpOne()
        {
            if (!HasPending)
            {
                CompleteApply();
                return false;
            }

            try
            {
                TreeSpawnData spawn = _pending[_pendingCursor++];
                if (_terrainSurface != null && _terrainChunkSize > 0f)
                {
                    float inverseSize = 1f / _terrainChunkSize;
                    float normalizedX = Mathf.Clamp01(spawn.x * inverseSize);
                    float normalizedZ = Mathf.Clamp01(spawn.z * inverseSize);
                    spawn.y = _terrainBaseHeight +
                               _terrainSurface.GetInterpolatedHeight(normalizedX, normalizedZ);
                }

                if (_interactiveMode)
                    ApplySpawn(spawn);
                else
                    ApplyFarImpostor(spawn);

                if (_applyFailed)
                {
                    AbortApply(_applyFailureReason);
                    return false;
                }

                if (!HasPending)
                    CompleteApply();

                return true;
            }
            catch (Exception exception)
            {
                AbortApply("Tree chunk apply threw while processing a spawn.", exception);
                return false;
            }
        }

        private void ApplySpawn(TreeSpawnData spawn)
        {
            if (_kit == null || !_kit.TryResolveEntryIndex(spawn.variant, out _))
            {
                MarkApplyFailure("Tree Kit is missing or does not contain requested variant " + spawn.variant + ".");
                return;
            }

            if (!_kit.IsVariantActive(spawn.variant))
                return;

            if (_isFelled != null && _isFelled(spawn.id))
                return;

            Slot slot = FindById(spawn.id, spawn.variant);
            if (slot != null && slot.published && !MatchesTransform(slot, spawn))
                slot = null;

            if (slot == null)
            {
                slot = FindReusable(spawn.variant);
                if (slot == null)
                    slot = CreateSlot(spawn.variant);
                if (slot == null)
                {
                    MarkApplyFailure("Could not create the prefab for tree variant " + spawn.variant + ".");
                    return;
                }

                AssignSlotIdentity(slot, spawn);
            }

            bool alreadyPublished = slot.published;
            slot.used = true;
            if (slot.root == null || slot.choppable == null)
            {
                MarkApplyFailure("A pooled tree slot is missing its root or ChoppableTree component.");
                return;
            }

            if (!alreadyPublished)
            {
                Transform treeTransform = slot.root.transform;
                treeTransform.localPosition = new Vector3(spawn.x, spawn.y, spawn.z);
                treeTransform.localRotation = Quaternion.Euler(0f, spawn.yawDegrees, 0f);
                treeTransform.localScale = Vector3.one * Mathf.Max(0.01f, spawn.scale);

                // Keep the new root inactive under the staging parent. The component and LOD
                // metadata can be prepared here, but renderer / PhysX activation is post-commit.
                Transform stagingRoot = EnsureStagingRoot();
                if (slot.root.transform.parent != stagingRoot)
                {
                    slot.root.transform.SetParent(stagingRoot, false);
                    slot.root.SetActive(false);
                }

                // Only an inactive/recycled slot is reset. A published tree with unchanged
                // identity and transform keeps its current health until the new layout commits.
                slot.choppable.ConfigureWorldIdentity(spawn.id, _markFelled, ReturnAfterFelling);
                // Prepare profiles and shared chopping surfaces in the staged, budgeted path.
                // This does not enable Renderers, colliders or GRD registration.
                slot.choppable.PrepareForWorld();
                ApplyDistanceLodPolicy(slot);
            }
        }

        private void ApplyDistanceLodPolicy(Slot slot)
        {
            if (slot == null || slot.root == null)
                return;

            LODGroup group = slot.root.GetComponent<LODGroup>();
            if (group == null || group.lodCount != 4)
            {
                if (!_warnedInvalidLodGroup)
                {
                    _warnedInvalidLodGroup = true;
                    Debug.LogWarning("[KAVS Trees] A Tree Kit prefab has no valid four-level LODGroup; its baked renderer settings remain active.", this);
                }
                return;
            }

            // LOD thresholds are baked once for a 60-degree reference camera and the
            // project's calibrated lodBias. Keep those thresholds immutable at runtime.
            // Compensate only the local LODGroup size for instance scale and camera settings.
            // This preserves the same world-distance bands without per-tree LOD array copies.
            if (slot.baseLodGroupSize <= 0f)
                slot.baseLodGroupSize = group.size;
            if (slot.baseLodGroupSize <= 0f)
                return;

            if (_lodCamera == null)
                _lodCamera = Camera.main;

            Vector3 scale = slot.root.transform.lossyScale;
            float maxScale = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(scale.x),
                Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z))));
            float targetSize = slot.baseLodGroupSize / maxScale;

            if (_lodCamera != null && !_lodCamera.orthographic)
            {
                float referenceHalfFov = TreeLODPolicy.FallbackFieldOfView * Mathf.Deg2Rad * 0.5f;
                float runtimeHalfFov = Mathf.Clamp(_lodCamera.fieldOfView, 1f, 179f) *
                                       Mathf.Deg2Rad * 0.5f;
                float projectionScale = Mathf.Tan(runtimeHalfFov) /
                                        Mathf.Max(0.001f, Mathf.Tan(referenceHalfFov));
                float biasScale = TreeLODPolicy.BakedLodBias /
                                  Mathf.Max(0.1f, QualitySettings.lodBias);
                targetSize *= projectionScale * biasScale;
            }
            else if (_lodCamera == null && !_warnedMissingLodCamera)
            {
                _warnedMissingLodCamera = true;
                Debug.LogWarning("[KAVS Trees] Main Camera is unavailable; using the baked 60-degree LOD calibration.", this);
            }

            if (Mathf.Abs(group.size - targetSize) > Mathf.Max(0.001f, targetSize * 0.0001f))
                group.size = targetSize;
        }

        private static bool MatchesTransform(Slot slot, TreeSpawnData spawn)
        {
            if (slot == null || slot.root == null)
                return false;

            Transform t = slot.root.transform;
            Vector3 position = new Vector3(spawn.x, spawn.y, spawn.z);
            Quaternion rotation = Quaternion.Euler(0f, spawn.yawDegrees, 0f);
            Vector3 scale = Vector3.one * Mathf.Max(0.01f, spawn.scale);
            return (t.localPosition - position).sqrMagnitude <= 1e-6f &&
                   Quaternion.Angle(t.localRotation, rotation) <= 0.05f &&
                   (t.localScale - scale).sqrMagnitude <= 1e-6f;
        }

        private void ApplyFarImpostor(TreeSpawnData spawn)
        {
            if (_kit == null || !_kit.TryResolveEntryIndex(spawn.variant, out _))
            {
                MarkApplyFailure("Tree Kit is missing or does not contain far variant " + spawn.variant + ".");
                return;
            }

            if (!_kit.IsVariantActive(spawn.variant))
                return;

            if ((_isFelled != null && _isFelled(spawn.id)) || _fellingTreeIds.Contains(spawn.id))
                return;

            if (!TryGetFarImpostor(spawn.variant, out Mesh mesh, out Matrix4x4 meshToRoot))
            {
                // An older Kit may not contain the impostor LOD yet. Keep the tree visible
                // through its prefab LODGroup until the Kit has been rebuilt.
                if (!_warnedMissingFarImpostor)
                {
                    _warnedMissingFarImpostor = true;
                    Debug.LogWarning(
                        "[KAVS Trees] Far impostor is missing for one or more variants; using prefab LODs. " +
                        "Open Tree Studio and build the Active Set to update the baked LOD4 assets.", this);
                }
                ApplySpawn(spawn);
                return;
            }

            float scale = Mathf.Max(0.01f, spawn.scale);
            // Keep each quad's local XY geometry intact. The shader supplies the billboard
            // facing around its per-tree pivot; yaw affects atlas selection, not quad placement.
            _farCombine.Add(new CombineInstance
            {
                mesh = mesh,
                transform = Matrix4x4.Scale(Vector3.one * scale) * meshToRoot
            });
            _farTreeIds.Add(spawn.id);

            Vector3 origin = new Vector3(spawn.x, spawn.y, spawn.z);
            // SPWindOffset can move the impostor by up to ~1.06 world metres when both
            // the global wind and material amount are at their supported maximum (2).
            // Include that deformation in the CPU bounds or frustum/occlusion culling can pop.
            const float horizontalWindPadding = 1.1f;
            const float verticalWindPadding = 0.05f;
            float radius = Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.z) * scale +
                           horizontalWindPadding;
            float minY = mesh.bounds.min.y * scale - verticalWindPadding;
            float maxY = mesh.bounds.max.y * scale + verticalWindPadding;
            var treeBounds = new Bounds(
                origin + Vector3.up * ((minY + maxY) * 0.5f),
                new Vector3(radius * 2f, maxY - minY, radius * 2f));
            if (_hasFarBounds)
                _farBounds.Encapsulate(treeBounds);
            else
            {
                _farBounds = treeBounds;
                _hasFarBounds = true;
            }

            // XYZ is the tree pivot in chunk-local space; W is yaw in radians for atlas selection.
            Vector4 treeData = new Vector4(spawn.x, spawn.y, spawn.z, spawn.yawDegrees * Mathf.Deg2Rad);
            for (int i = 0; i < mesh.vertexCount; i++)
                _farTreeData.Add(treeData);
        }

        private bool TryGetFarImpostor(int variant, out Mesh mesh, out Matrix4x4 meshToRoot)
        {
            mesh = null;
            meshToRoot = Matrix4x4.identity;
            if (_kit == null || !_kit.TryResolveEntryIndex(variant, out int entryIndex))
                return false;

            // A successful Active Set bake changes BuildId while preserving the Kit object reference.
            // Rebuild this cache before combining any tree from the new generation.
            if (_farAssetsKit != _kit ||
                !string.Equals(_farAssetsBuildId, _kit.BuildId, StringComparison.Ordinal) ||
                _farMeshes == null || _farMeshes.Length != _kit.entries.Length)
                BuildFarAssetCache();

            if (_farMeshes == null || entryIndex < 0 || entryIndex >= _farMeshes.Length ||
                _farMeshes[entryIndex] == null || _farMaterial == null)
                return false;

            mesh = _farMeshes[entryIndex];
            meshToRoot = _farMeshToRoot[entryIndex];
            return true;
        }

        private void BuildFarAssetCache()
        {
            _farAssetsKit = _kit;
            _farAssetsBuildId = _kit != null ? _kit.BuildId : null;
            int count = _kit != null && _kit.entries != null ? _kit.entries.Length : 0;
            _farMeshes = new Mesh[count];
            _farMeshToRoot = new Matrix4x4[count];
            _farMaterial = null;

            for (int i = 0; i < count; i++)
            {
                GameObject prefab = _kit.entries[i].prefab;
                if (prefab == null) continue;

                var group = prefab.GetComponent<LODGroup>();
                LOD[] lods = group != null ? group.GetLODs() : null;
                if (lods == null || lods.Length == 0) continue;

                Renderer renderer = null;
                for (int lodIndex = lods.Length - 1; lodIndex >= 0 && renderer == null; lodIndex--)
                {
                    Renderer[] candidates = lods[lodIndex].renderers;
                    if (candidates == null) continue;
                    for (int rendererIndex = 0; rendererIndex < candidates.Length; rendererIndex++)
                    {
                        Renderer candidate = candidates[rendererIndex];
                        if (candidate != null && candidate.sharedMaterial != null &&
                            candidate.sharedMaterial.shader != null &&
                            candidate.sharedMaterial.shader.name == "KAVS/World/Trees/Impostor")
                        {
                            renderer = candidate;
                            break;
                        }
                    }
                }
                if (renderer == null) continue;

                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;

                if (_farMaterial == null)
                    _farMaterial = renderer.sharedMaterial;
                else if (_farMaterial != renderer.sharedMaterial)
                    continue; // TreeKitBuilder deliberately shares one impostor material across variants.

                _farMeshes[i] = filter.sharedMesh;
                _farMeshToRoot[i] = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            }
        }

        private void ClearFarAssetCache()
        {
            _farAssetsKit = null;
            _farAssetsBuildId = null;
            _farMeshes = null;
            _farMeshToRoot = null;
            _farMaterial = null;
        }

        private void RefreshFellingTreeIds()
        {
            _fellingTreeIds.Clear();
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.choppable != null && slot.choppable.IsFelling)
                    _fellingTreeIds.Add(slot.id);
            }
        }

        // _farCombine, _farTreeIds and _farTreeData are parallel staging buffers.
        // Remove a tree as one unit so a live falling prefab can never overlap its far proxy.
        private void FilterUnavailableFarTrees()
        {
            if (_farCombine.Count != _farTreeIds.Count)
            {
                MarkApplyFailure("Far impostor combine records do not match their stable tree IDs.");
                return;
            }

            int expectedVertexCount = 0;
            for (int i = 0; i < _farCombine.Count; i++)
            {
                Mesh mesh = _farCombine[i].mesh;
                if (mesh == null)
                {
                    MarkApplyFailure("A far impostor combine record has no source mesh.");
                    return;
                }
                expectedVertexCount += mesh.vertexCount;
            }
            if (expectedVertexCount != _farTreeData.Count)
            {
                MarkApplyFailure("Far impostor pivot data does not match the source mesh vertex count.");
                return;
            }

            int readData = 0;
            int writeData = 0;
            int writeCombine = 0;

            for (int readCombine = 0; readCombine < _farCombine.Count; readCombine++)
            {
                CombineInstance combine = _farCombine[readCombine];
                int vertexCount = combine.mesh != null ? combine.mesh.vertexCount : 0;
                ulong treeId = _farTreeIds[readCombine];
                bool unavailable = _fellingTreeIds.Contains(treeId) ||
                                   (_isFelled != null && _isFelled(treeId));

                if (!unavailable)
                {
                    _farCombine[writeCombine] = combine;
                    _farTreeIds[writeCombine] = treeId;
                    writeCombine++;

                    for (int vertex = 0; vertex < vertexCount; vertex++)
                        _farTreeData[writeData + vertex] = _farTreeData[readData + vertex];
                    writeData += vertexCount;
                }

                readData += vertexCount;
            }

            if (readData != _farTreeData.Count || writeData > _farTreeData.Count)
            {
                MarkApplyFailure("Far impostor tree IDs and per-vertex pivot data lost alignment.");
                return;
            }

            if (writeCombine < _farCombine.Count)
                _farCombine.RemoveRange(writeCombine, _farCombine.Count - writeCombine);
            if (writeCombine < _farTreeIds.Count)
                _farTreeIds.RemoveRange(writeCombine, _farTreeIds.Count - writeCombine);
            if (writeData < _farTreeData.Count)
                _farTreeData.RemoveRange(writeData, _farTreeData.Count - writeData);
        }

        private bool BuildFarBatch()
        {
            // Build only the inactive staging Mesh here. The published MeshRenderer must
            // keep rendering the previous committed far layout until CompleteApply commits.
            _preparedFarBatchReady = false;
            _preparedFarTreeCount = 0;

            if (_farCombine.Count != _farTreeIds.Count)
            {
                _applyFailureReason = "Far impostor combine records do not match their stable tree IDs.";
                return false;
            }

            if (_farCombine.Count == 0)
            {
                _preparedFarBatchReady = true;
                return true;
            }

            if (_farMaterial == null)
            {
                _applyFailureReason = "Far tree records were produced without a compatible shared impostor material.";
                return false;
            }

            EnsureFarBatchObjects();
            Mesh staging = _farStagingMesh;
            try
            {
                staging.Clear(false);
                if (_farCombineScratch == null || _farCombineScratch.Length != _farCombine.Count)
                    _farCombineScratch = new CombineInstance[_farCombine.Count];
                _farCombine.CopyTo(_farCombineScratch, 0);
                staging.CombineMeshes(_farCombineScratch, true, true, false);
                if (staging.vertexCount != _farTreeData.Count)
                {
                    _applyFailureReason = "Far impostor pivot data does not match the combined mesh vertex count.";
                    staging.Clear(false);
                    return false;
                }

                staging.SetUVs(2, _farTreeData); // TEXCOORD2 / UV3: per-tree pivot and yaw.
                // Vertex shader rebuilds every quad around its individual pivot, so CPU mesh bounds
                // must enclose all tree positions rather than the overlapping source quads at origin.
                // _farBounds includes the maximum supported wind offset.
                if (_hasFarBounds)
                    staging.bounds = _farBounds;

                _preparedFarTreeCount = _farCombine.Count;
                _preparedFarBatchReady = true;
                return true;
            }
            catch (Exception exception)
            {
                _applyFailureReason = "Far tree batch staging failed: " + exception.Message;
                try { staging.Clear(false); }
                catch (Exception clearException) { Debug.LogException(clearException, this); }
                return false;
            }
        }

        private void PublishFarBatch()
        {
            if (!_preparedFarBatchReady)
                return;

            if (_preparedFarTreeCount <= 0)
            {
                // Empty far layouts are published only after the new chunk ownership is committed.
                if (_farMeshRenderer != null)
                    _farMeshRenderer.enabled = false;
                _publishedFarTreeCount = 0;
                _preparedFarBatchReady = false;
                return;
            }

            if (_farBatchObject == null || _farMeshFilter == null || _farMeshRenderer == null ||
                _farStagingMesh == null || _farStagingMesh.vertexCount <= 0)
            {
                _applyFailureReason = "A prepared far tree batch is missing its MeshRenderer or staging Mesh.";
                Debug.LogError("[KAVS Trees] " + _applyFailureReason, this);
                return;
            }

            // The new Mesh and Renderer state are published only after the slot layout commit.
            _farMeshRenderer.sharedMaterial = _farMaterial;
            _farMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _farMeshRenderer.forceRenderingOff = !_renderingEnabled;
            _farMeshFilter.sharedMesh = _farStagingMesh;
            _farMeshRenderer.enabled = true;

            Mesh previousPublished = _farMesh;
            _farMesh = _farStagingMesh;
            _farStagingMesh = previousPublished;
            _publishedFarTreeCount = _preparedFarTreeCount;
            _preparedFarBatchReady = false;

            // A newly created far batch is born inactive and registers with the renderer only now.
            if (!_farBatchObject.activeSelf)
                _farBatchObject.SetActive(true);
        }

        private void EnsureFarBatchObjects()
        {
            if (_farBatchObject == null)
            {
                _farBatchObject = new GameObject("Far Tree Impostors");
                _farBatchObject.transform.SetParent(transform, false);
                _farBatchObject.SetActive(false);
                _farMeshFilter = _farBatchObject.AddComponent<MeshFilter>();
                _farMeshRenderer = _farBatchObject.AddComponent<MeshRenderer>();
            }
            if (_farMesh == null)
            {
                _farMesh = new Mesh { name = "KAVS Far Tree Impostors A" };
                _farMesh.MarkDynamic();
            }
            if (_farStagingMesh == null)
            {
                _farStagingMesh = new Mesh { name = "KAVS Far Tree Impostors B" };
                _farStagingMesh.MarkDynamic();
            }
        }

        private Slot FindById(ulong id, int variant)
        {
            if (!_slotsById.TryGetValue(id, out Slot slot) ||
                slot == null || slot.variant != variant || slot.kit != _kit ||
                slot.root == null || (!slot.published && !slot.used))
                return null;

            return slot;
        }

        private void AssignSlotIdentity(Slot slot, TreeSpawnData spawn)
        {
            if (_slotsById.TryGetValue(slot.id, out Slot previous) &&
                ReferenceEquals(previous, slot))
                _slotsById.Remove(slot.id);

            slot.id = spawn.id;
            slot.variant = spawn.variant;
            slot.kit = _kit;
            _slotsById[spawn.id] = slot;
        }

        private Slot FindReusable(int variant)
        {
            if (variant < 0 || variant >= _reusableSlotsByVariant.Length)
                return null;

            Stack<Slot> available = _reusableSlotsByVariant[variant];
            while (available != null && available.Count > 0)
            {
                Slot slot = available.Pop();
                if (slot == null)
                    continue;

                slot.pooledForReuse = false;
                if (slot.published || slot.used || slot.kit != _kit ||
                    slot.variant != variant || slot.root == null || slot.root.activeSelf)
                    continue;

                return slot;
            }
            return null;
        }

        private void ClearReusableSlotStacks()
        {
            for (int i = 0; i < _reusableSlotsByVariant.Length; i++)
            {
                Stack<Slot> available = _reusableSlotsByVariant[i];
                if (available == null)
                    continue;

                while (available.Count > 0)
                {
                    Slot slot = available.Pop();
                    if (slot != null)
                        slot.pooledForReuse = false;
                }
            }
        }

        private void PushReusable(Slot slot)
        {
            if (slot == null || slot.pooledForReuse || slot.published || slot.used ||
                slot.root == null || slot.root.activeSelf || slot.kit != _kit ||
                slot.choppable == null || slot.choppable.IsFelling ||
                slot.variant < 0 || slot.variant >= _reusableSlotsByVariant.Length)
                return;

            Stack<Slot> available = _reusableSlotsByVariant[slot.variant];
            if (available == null)
            {
                available = new Stack<Slot>(8);
                _reusableSlotsByVariant[slot.variant] = available;
            }

            slot.pooledForReuse = true;
            available.Push(slot);
        }

        private Slot CreateSlot(int variant)
        {
            if (_kit == null || !_kit.TryGetEntry(variant, out TreeKit.Entry entry) || entry.prefab == null)
            {
                if (!_warnedInvalidVariant)
                {
                    _warnedInvalidVariant = true;
                    Debug.LogError("[KAVS Trees] Tree Kit entry is missing for variant " + variant + ".", this);
                }
                return null;
            }

            GameObject prefab = entry.prefab;
            GameObject root = null;
            try
            {
                root = Instantiate(prefab, EnsureStagingRoot(), false);
                if (root == null)
                    throw new InvalidOperationException("Tree prefab instantiation returned no object for variant " + variant + ".");

                root.name = prefab.name;
                // The inactive parent prevents OnEnable/Start, GRD registration and PhysX
                // activation while the layout is being prepared. Keep the instance inactive
                // itself so it can be reparented after publication without becoming visible.
                root.SetActive(false);

                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);

                var choppable = root.GetComponent<ChoppableTree>();
                if (choppable == null)
                    choppable = root.AddComponent<ChoppableTree>();
                LODGroup lodGroup = root.GetComponent<LODGroup>();
                float baseLodGroupSize = lodGroup != null ? lodGroup.size : 0f;
                if (choppable == null)
                    throw new InvalidOperationException("Tree prefab could not provide a ChoppableTree component for variant " + variant + ".");

                var slot = new Slot
                {
                    id = 0,
                    variant = variant,
                    root = root,
                    kit = _kit,
                    choppable = choppable,
                    renderers = renderers,
                    baseLodGroupSize = baseLodGroupSize,
                    used = false,
                };
                _slots.Add(slot);
                return slot;
            }
            catch
            {
                if (root != null)
                {
                    root.SetActive(false);
                    if (Application.isPlaying)
                        Destroy(root);
                    else
                        DestroyImmediate(root);
                }
                throw;
            }
        }

        public void SetRenderingEnabled(bool enabled)
        {
            if (_renderingEnabled == enabled)
                return;

            _renderingEnabled = enabled;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                // Renderer state is never changed for an unpublished/staged tree.
                if (slot.published && slot.root != null && slot.root.activeInHierarchy)
                    ApplyRenderingState(slot);
            }
            if (_farMeshRenderer != null && _farBatchObject != null &&
                _farBatchObject.activeInHierarchy)
                _farMeshRenderer.forceRenderingOff = !enabled;
        }

        private void ApplyRenderingState(Slot slot)
        {
            if (slot == null || slot.renderers == null)
                return;

            bool forceOff = !_renderingEnabled;
            for (int i = 0; i < slot.renderers.Length; i++)
            {
                Renderer renderer = slot.renderers[i];
                if (renderer != null && renderer.forceRenderingOff != forceOff)
                    renderer.forceRenderingOff = forceOff;
            }
        }

        public void SetCollisionEnabled(bool enabled)
        {
            // Keep the last committed PhysX representation intact while its replacement is
            // being staged. Apply the latest requested policy only after commit or abort.
            if (_applyInProgress)
            {
                _deferredCollisionsEnabled = enabled;
                _hasDeferredCollisionState = true;
                return;
            }

            ApplyCollisionPolicy(enabled);
        }

        private void ApplyCollisionPolicy(bool enabled)
        {
            if (_collisionsEnabled == enabled)
                return;

            _collisionsEnabled = enabled;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (!slot.published || slot.root == null || !slot.root.activeInHierarchy)
                    continue;

                ApplyCollisionState(slot);
            }
        }

        private void FinishCollisionTransaction()
        {
            _applyInProgress = false;
            if (!_hasDeferredCollisionState)
                return;

            bool enabled = _deferredCollisionsEnabled;
            _hasDeferredCollisionState = false;
            ApplyCollisionPolicy(enabled);
        }

        private void ApplyCollisionState(Slot slot)
        {
            if (slot == null || !slot.published || slot.root == null || !slot.root.activeInHierarchy)
                return;

            bool enable = slot.published && slot.choppable != null &&
                          (slot.choppable.IsPhysicsFalling || (_collisionsEnabled && slot.choppable.IsAlive));
            var treeInfo = slot.root.GetComponent<KAVSTreeInfo>();
            if (treeInfo != null)
            {
                treeInfo.SetCollidersEnabled(enable);
                return;
            }

            foreach (var collider in slot.root.GetComponentsInChildren<Collider>(true))
                collider.enabled = enable;
        }

        private void CompleteApply()
        {
            if (_applyFailed)
            {
                AbortApply(_applyFailureReason);
                return;
            }

            if (!_interactiveMode)
            {
                // A tree can begin falling after its spawn was appended to the far batch.
                // Recheck immediately before the atomic publish, not only while pumping records.
                RefreshFellingTreeIds();
                FilterUnavailableFarTrees();
                if (_applyFailed || !BuildFarBatch())
                {
                    AbortApply(_applyFailureReason ?? "Far impostor batch could not be published.");
                    return;
                }
            }

            _pendingReady = false;
            _pending.Clear();
            _pendingCursor = 0;

            // Phase 1: publish ownership and move inactive staging roots into the chunk.
            // No renderer is enabled and no staged collider is touched in this phase.
            Transform stagingRoot = EnsureStagingRoot();
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                Slot slot = _slots[i];
                bool isFelling = slot.choppable != null && slot.choppable.IsFelling;
                if ((slot.used || isFelling) && slot.root != null)
                {
                    // A player can start felling an old published tree after BeginApply
                    // but before this commit. Preserve that live fall outside the staging set.
                    slot.used = true;
                    slot.published = true;
                    if (slot.root.transform.parent == stagingRoot)
                        slot.root.transform.SetParent(transform, false);
                    continue;
                }

                slot.published = false;
                if (slot.root != null)
                {
                    // Clear a previous collision request before deactivation, otherwise
                    // KAVSTreeInfo.OnEnable could recreate colliders when the slot is reused.
                    var treeInfo = slot.root.GetComponent<KAVSTreeInfo>();
                    if (treeInfo != null)
                        treeInfo.SetCollidersEnabled(false);

                    if (slot.root.activeSelf)
                        slot.root.SetActive(false);
                    if (slot.root.transform.parent != stagingRoot)
                        slot.root.transform.SetParent(stagingRoot, false);
                }

                // A successfully replaced Kit must not leave an unreachable pool of old prefabs.
                if (slot.kit != _kit)
                {
                    if (_slotsById.TryGetValue(slot.id, out Slot indexedSlot) &&
                        ReferenceEquals(indexedSlot, slot))
                        _slotsById.Remove(slot.id);

                    if (slot.root != null)
                    {
                        if (Application.isPlaying) Destroy(slot.root);
                        else DestroyImmediate(slot.root);
                    }
                    _slots.RemoveAt(i);
                }
                else
                {
                    PushReusable(slot);
                }
            }

            // The new collision request is also committed only after the staging transaction.
            // ApplyCollisionPolicy ignores inactive staging roots; phase 2 applies the final state
            // once each published root is active.
            FinishCollisionTransaction();

            // Phase 2: the complete chunk layout is now published. Only now switch the
            // far MeshRenderer or activate staged tree roots and register their Renderers with GRD.
            if (_interactiveMode)
            {
                if (_farMeshRenderer != null)
                    _farMeshRenderer.enabled = false;
                _publishedFarTreeCount = 0;
                _preparedFarBatchReady = false;
            }
            else
            {
                PublishFarBatch();
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (!slot.published || slot.root == null)
                    continue;

                // Set forceRenderingOff while a newly published root is still inactive.
                // This keeps collision-only chunks out of the camera without an enable/disable
                // round trip through GPU Resident Drawer.
                ApplyRenderingState(slot);
                if (!slot.root.activeSelf)
                    slot.root.SetActive(true);

                ApplyCollisionState(slot);
            }

            _lastApplyFailure = null;
        }

        private void MarkApplyFailure(string reason)
        {
            _applyFailed = true;
            _applyFailureReason = reason;
        }

        private void AbortApply(string reason, Exception exception = null)
        {
            _applyFailed = true;
            _applyFailureReason = reason;
            _pendingReady = false;
            _pending.Clear();
            _pendingCursor = 0;
            _farCombine.Clear();
            _farTreeIds.Clear();
            _farTreeData.Clear();
            _fellingTreeIds.Clear();
            _hasFarBounds = false;
            _preparedFarTreeCount = 0;
            _preparedFarBatchReady = false;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                bool isFelling = slot.choppable != null && slot.choppable.IsFelling;
                if (slot.published || isFelling)
                {
                    // Preserve the last committed representation and any independent fall coroutine.
                    slot.used = true;
                    if (isFelling)
                        slot.published = true;
                    continue;
                }

                slot.used = false;
                if (slot.root != null)
                {
                    if (slot.root.activeSelf)
                        slot.root.SetActive(false);
                    Transform stagingRoot = EnsureStagingRoot();
                    if (slot.root.transform.parent != stagingRoot)
                        slot.root.transform.SetParent(stagingRoot, false);
                }
                PushReusable(slot);
            }

            // The failed staging layout is discarded; apply the latest collision request to
            // the previous committed representation, which remains published and visible.
            FinishCollisionTransaction();

            string message = string.IsNullOrEmpty(reason) ? "Tree chunk apply failed." : reason;
            if (!string.Equals(_lastApplyFailure, message, StringComparison.Ordinal))
            {
                _lastApplyFailure = message;
                Debug.LogError("[KAVS Trees] " + message + " The previous published tree layout was retained; the chunk will retry.", this);
                if (exception != null)
                    Debug.LogException(exception, this);
            }
        }

        private void ReturnAfterFelling(ChoppableTree tree)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.choppable != tree)
                    continue;

                if (slot.root != null)
                {
                    var treeInfo = slot.root.GetComponent<KAVSTreeInfo>();
                    if (treeInfo != null)
                        treeInfo.SetCollidersEnabled(false);

                    slot.root.SetActive(false);
                    tree.ResetRendererOverridesAfterPool();
                    Transform stagingRoot = EnsureStagingRoot();
                    if (slot.root.transform.parent != stagingRoot)
                        slot.root.transform.SetParent(stagingRoot, false);
                }
                slot.used = false;
                slot.published = false;
                PushReusable(slot);
                return;
            }
        }

        private void OnDestroy()
        {
            if (_farMeshFilter != null)
                _farMeshFilter.sharedMesh = null;

            if (_farMesh != null)
            {
                if (Application.isPlaying) Destroy(_farMesh);
                else DestroyImmediate(_farMesh);
                _farMesh = null;
            }
            if (_farStagingMesh != null)
            {
                if (Application.isPlaying) Destroy(_farStagingMesh);
                else DestroyImmediate(_farStagingMesh);
                _farStagingMesh = null;
            }
        }

        public void Clear()
        {
            _pending.Clear();
            _pendingCursor = 0;
            _pendingReady = false;
            _applyFailed = false;
            _applyFailureReason = null;
            _collisionsEnabled = false;
            _applyInProgress = false;
            _hasDeferredCollisionState = false;
            _farCombine.Clear();
            _farTreeIds.Clear();
            _farTreeData.Clear();
            _fellingTreeIds.Clear();
            _hasFarBounds = false;
            _preparedFarTreeCount = 0;
            _preparedFarBatchReady = false;
            _publishedFarTreeCount = 0;
            if (_farMesh != null) _farMesh.Clear(false);
            if (_farStagingMesh != null) _farStagingMesh.Clear(false);
            if (_farMeshRenderer != null) _farMeshRenderer.enabled = false;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.choppable != null && slot.choppable.IsFelling)
                {
                    // ClearProps may run while the tree is falling. Keep the root alive so
                    // its coroutine can create the independent log and stump objects.
                    slot.used = true;
                    slot.published = true;
                    continue;
                }

                slot.used = false;
                slot.published = false;
                if (slot.root == null)
                    continue;

                // Clear the TreeInfo request before deactivation, otherwise OnEnable would
                // recreate colliders when a far/recycled chunk is shown again.
                var treeInfo = slot.root.GetComponent<KAVSTreeInfo>();
                if (treeInfo != null)
                    treeInfo.SetCollidersEnabled(false);
                else
                    foreach (var collider in slot.root.GetComponentsInChildren<Collider>(true))
                        collider.enabled = false;

                if (slot.root.activeSelf)
                    slot.root.SetActive(false);
                Transform stagingRoot = EnsureStagingRoot();
                if (slot.root.transform.parent != stagingRoot)
                    slot.root.transform.SetParent(stagingRoot, false);
                PushReusable(slot);
            }
        }
    }
}
