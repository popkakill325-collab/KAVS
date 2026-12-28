using System;
using System.Collections.Generic;
using UnityEngine;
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
            public bool used;
        }

        private readonly List<Slot> _slots = new List<Slot>(96);
        private readonly List<TreeSpawnData> _pending = new List<TreeSpawnData>(96);
        private int _pendingCursor;
        private bool _pendingReady;
        private bool _warnedInvalidVariant;
        private bool _collisionsEnabled;
        private bool _renderingEnabled = true;
        private TreeKit _kit;
        private Func<ulong, bool> _isFelled;
        private Action<ulong> _markFelled;

        public bool HasPending => _pendingReady && _pendingCursor < _pending.Count;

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

        public void BeginApply(TreeKit kit, Func<ulong, bool> isFelled, Action<ulong> markFelled)
        {
            _kit = kit;
            _isFelled = isFelled;
            _markFelled = markFelled;
            _pending.Clear();
            _pendingCursor = 0;
            _pendingReady = false;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                // A felled ID is omitted from the new spawn list, but its fall coroutine
                // still owns the live object until the split and shrink have completed.
                slot.used = slot.choppable != null && slot.choppable.IsFelling;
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
            if (!HasPending)
                CompleteApply();
        }

        public bool PumpOne()
        {
            if (!HasPending)
            {
                CompleteApply();
                return false;
            }

            TreeSpawnData spawn = _pending[_pendingCursor++];
            ApplySpawn(spawn);

            if (!HasPending)
                CompleteApply();

            return true;
        }

        private void ApplySpawn(TreeSpawnData spawn)
        {
            if (_kit == null || _kit.entries == null ||
                spawn.variant < 0 || spawn.variant >= _kit.entries.Length)
            {
                if (!_warnedInvalidVariant)
                {
                    _warnedInvalidVariant = true;
                    Debug.LogError("[KAVS Trees] Tree Kit is missing or does not contain the requested species variant.", this);
                }
                return;
            }

            if (_isFelled != null && _isFelled(spawn.id))
                return;

            Slot slot = FindById(spawn.id);
            // The same deterministic cell can select a different species after a ruleset update.
            // Never keep rendering an obsolete prefab for a stable world ID.
            if (slot != null && slot.variant != spawn.variant)
            {
                if (slot.root != null)
                    slot.root.SetActive(false);
                slot = null;
            }

            if (slot == null)
            {
                slot = FindReusable(spawn.variant);
                if (slot == null)
                    slot = CreateSlot(spawn.variant);
                if (slot == null)
                    return;

                slot.id = spawn.id;
                slot.variant = spawn.variant;
            }

            slot.used = true;
            if (slot.root == null || slot.choppable == null)
                return;

            Transform treeTransform = slot.root.transform;
            treeTransform.localPosition = new Vector3(spawn.x, spawn.y, spawn.z);
            treeTransform.localRotation = Quaternion.Euler(0f, spawn.yawDegrees, 0f);
            treeTransform.localScale = Vector3.one * Mathf.Max(0.01f, spawn.scale);

            // Activate before touching LODGroup: a pooled root or its Terrain-chunk
            // parent may have been inactive when it was selected for reuse.
            if (!slot.root.activeSelf)
                slot.root.SetActive(true);

            // Applying a fresh chunk layout is also a pooled-object reset boundary.
            // Partial damage is not persisted, so the same world ID must return pristine after unload.
            slot.choppable.ConfigureWorldIdentity(spawn.id, _markFelled, ReturnAfterFelling);

            // Apply after SetActive/configuration: KAVSTreeInfo.OnEnable may restore its requested colliders.
            ApplyCollisionState(slot);
            ApplyRenderingState(slot);
        }

        private Slot FindById(ulong id)
        {
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].id == id && _slots[i].root != null)
                    return _slots[i];
            return null;
        }

        private Slot FindReusable(int variant)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (!slot.used && slot.variant == variant &&
                    slot.root != null && !slot.root.activeSelf)
                    return slot;
            }
            return null;
        }

        private Slot CreateSlot(int variant)
        {
            GameObject prefab = _kit.entries[variant].prefab;
            if (prefab == null)
            {
                if (!_warnedInvalidVariant)
                {
                    _warnedInvalidVariant = true;
                    Debug.LogError("[KAVS Trees] Tree Kit contains a null prefab for variant " + variant + ".", this);
                }
                return null;
            }

            GameObject root = Instantiate(prefab, transform, false);
            root.name = prefab.name;
            var choppable = root.GetComponent<ChoppableTree>();
            if (choppable == null)
                choppable = root.AddComponent<ChoppableTree>();

            var slot = new Slot
            {
                id = 0,
                variant = variant,
                root = root,
                choppable = choppable,
                renderers = root.GetComponentsInChildren<Renderer>(true),
                used = false,
            };
            _slots.Add(slot);
            return slot;
        }

        public void SetRenderingEnabled(bool enabled)
        {
            if (_renderingEnabled == enabled)
                return;

            _renderingEnabled = enabled;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.used && slot.root != null && slot.root.activeSelf)
                    ApplyRenderingState(slot);
            }
        }

        private void ApplyRenderingState(Slot slot)
        {
            if (slot == null || slot.renderers == null)
                return;

            bool forceOff = !_renderingEnabled;
            for (int i = 0; i < slot.renderers.Length; i++)
            {
                Renderer renderer = slot.renderers[i];
                if (renderer != null)
                    renderer.forceRenderingOff = forceOff;
            }
        }

        public void SetCollisionEnabled(bool enabled)
        {
            if (_collisionsEnabled == enabled)
                return;

            _collisionsEnabled = enabled;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (!slot.used || slot.root == null || !slot.root.activeSelf)
                    continue;

                ApplyCollisionState(slot);
            }
        }

        private void ApplyCollisionState(Slot slot)
        {
            if (slot.root == null)
                return;

            bool enable = _collisionsEnabled && slot.choppable != null && slot.choppable.IsAlive;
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
            _pendingReady = false;
            _pending.Clear();
            _pendingCursor = 0;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (!slot.used && slot.root != null && slot.root.activeSelf)
                    slot.root.SetActive(false);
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
                    slot.root.SetActive(false);
                slot.used = false;
                return;
            }
        }

        public void Clear()
        {
            _pending.Clear();
            _pendingCursor = 0;
            _pendingReady = false;
            _collisionsEnabled = false;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.choppable != null && slot.choppable.IsFelling)
                {
                    // ClearProps may run while the tree is falling. Keep the root alive so
                    // its coroutine can create the independent log and stump objects.
                    slot.used = true;
                    continue;
                }

                slot.used = false;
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

                slot.root.SetActive(false);
            }
        }
    }
}
