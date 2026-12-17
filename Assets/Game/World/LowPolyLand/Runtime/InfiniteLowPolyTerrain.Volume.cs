using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace LowPolyLand
{
    /// <summary>
    /// Объёмная система раскопок. Под поверхностью находится сплошная порода без пещер и рудных включений.
    /// На старте создаются только блоки, пересекающие диапазон высот рельефа; более глубокие блоки
    /// гарантированно сплошные и создаются через EnsureBlock только при раскопке.
    /// </summary>
    public sealed partial class InfiniteLowPolyTerrain
    {
        [Header("Подземелье: сплошная порода и копание")]
        [Tooltip("Объёмная порода в радиусе LOD 0. Выключено — обычная поверхность без копания")]
        public bool underground = true;
        [Tooltip("Расстояние от цели (м), в пределах которого подземные куски получают коллайдер")]
        [Range(16f, 160f)] public float volumeColliderDistance = 72f;

        /// <summary>Нижняя граница объёмного мира (м). Ниже — сплошное дно.</summary>
        public const float VolYMin = -96f;
        const int VX = BuildVolumeJob.SizeX;
        const int VY = BuildVolumeJob.SizeY;
        const int VZ = BuildVolumeJob.SizeZ;
        const int VPX = BuildVolumeJob.PX;
        const int VPY = BuildVolumeJob.PY;
        const int VPZ = BuildVolumeJob.PZ;
        const int VolumeEditSamples = BuildVolumeJob.EditSampleCount;
        const int VolumeColumnSamples = BuildVolumeJob.ColumnSampleCount;

        /// <summary>Игрок выкопал материал: верхний грунт/песок или камень, количество в м³.</summary>
        public event Action<int, int> OnMined;

        sealed class VolColumnData
        {
            public readonly int2 coord;
            public NativeArray<float> heights, moisture;
            public JobHandle buildHandle;
            public bool buildScheduled;
            public int activeBlocks, pendingJobs;

            public VolColumnData(int2 coord)
            {
                this.coord = coord;
                const Allocator A = Allocator.Persistent;
                const NativeArrayOptions U = NativeArrayOptions.UninitializedMemory;
                heights = new NativeArray<float>(VolumeColumnSamples, A, U);
                moisture = new NativeArray<float>(VolumeColumnSamples, A, U);
            }

            public void Dispose()
            {
                if (heights.IsCreated) heights.Dispose();
                if (moisture.IsCreated) moisture.Dispose();
            }
        }

        sealed class VolChunk
        {
            public int3 coord;
            public int version;
            public Chunk hf;
            public VolColumnData columnData;
            public bool ready;
            public GameObject go;
            public Mesh mesh;
            public MeshCollider col;
            public int verts;
            public int meshSnapMask = -1;
            public int pendingSnapMask = -1;
        }
        sealed class VolPending
        {
            public int3 coord; public VolChunk chunk; public int version; public int snapMask;
            public JobHandle handle; public VolBuffers buffers; public NativeArray<float> edit;
            public VolColumnData columnData;
        }

        readonly Dictionary<int3, VolChunk> volActive = new Dictionary<int3, VolChunk>();
        readonly Dictionary<int2, VolColumnData> volColumnData = new Dictionary<int2, VolColumnData>();
        readonly List<VolPending> volPending = new List<VolPending>();
        readonly HashSet<int3> volPendingSet = new HashSet<int3>();
        readonly HashSet<int3> volDirtySet = new HashSet<int3>();
        readonly Stack<VolChunk> volPool = new Stack<VolChunk>();
        readonly Stack<VolBuffers> volBufPool = new Stack<VolBuffers>();
        readonly Stack<NativeArray<float>> editBufPool = new Stack<NativeArray<float>>();
        readonly List<int3> volQueue = new List<int3>();
        readonly List<int3> volUrgent = new List<int3>();
        readonly HashSet<int3> volUrgentSet = new HashSet<int3>();
        readonly Dictionary<int3, float[]> edits = new Dictionary<int3, float[]>();
        readonly Dictionary<int2, HashSet<int3>> editedBlocksByChunk = new Dictionary<int2, HashSet<int3>>();
        readonly HashSet<int2> editedChunks = new HashSet<int2>();
        readonly Dictionary<int2, int> chunkEditTop = new Dictionary<int2, int>();
        readonly Dictionary<int2, byte[]> disturbed = new Dictionary<int2, byte[]>();
        readonly HashSet<int2> propsDirty = new HashSet<int2>();
        readonly HashSet<int3> touchedEditBlocks = new HashSet<int3>();
        readonly List<VolChunk> colTmp = new List<VolChunk>();
        float propsDirtyTime;
        int volQueueHead;
        float nextColliderCheck;

        /// <summary>Сколько подземных сегментов шириной 64 м помещается в наземном чанке.</summary>
        int BlocksPerChunk { get { return Mathf.Max(1, Mathf.RoundToInt(chunkSize / VX)); } }

        // ---------- настройка ----------

        static int FloorDiv(int a, int b)
        {
            int q = a / b;
            if ((a % b != 0) && ((a < 0) != (b < 0))) q--;
            return q;
        }

        static int FloorMod(int a, int b) { return a - FloorDiv(a, b) * b; }

        int2 ChunkOfBlock(int3 b)
        {
            int k = BlocksPerChunk;
            return new int2(FloorDiv(b.x, k), FloorDiv(b.z, k));
        }

        /// <summary>
        /// Returns the horizontal segment faces that coincide with the parent surface-chunk boundary.
        /// This is coordinate-derived seam alignment only; it does not create boundary walls.
        /// </summary>
        bool HasVisibleVolume(int3 coord)
        {
            return volActive.TryGetValue(coord, out var vc) &&
                   vc.ready && vc.verts > 0 &&
                   vc.hf != null && vc.hf.volHidden;
        }

        int SnapMaskFor(int3 block)
        {
            // Project only where this face still meets a heightfield surface.
            // Two adjacent underground meshes share the padded density samples and
            // must keep their unmodified Surface Nets vertices on the common seam.
            int mask = 0;
            if (!HasVisibleVolume(new int3(block.x - 1, block.y, block.z))) mask |= 1;
            if (!HasVisibleVolume(new int3(block.x + 1, block.y, block.z))) mask |= 2;
            if (!HasVisibleVolume(new int3(block.x, block.y, block.z - 1))) mask |= 4;
            if (!HasVisibleVolume(new int3(block.x, block.y, block.z + 1))) mask |= 8;
            return mask;
        }

        void RefreshVolumeSnapNeighbors(int3 block)
        {
            RefreshVolumeSnapBlock(new int3(block.x - 1, block.y, block.z));
            RefreshVolumeSnapBlock(new int3(block.x + 1, block.y, block.z));
            RefreshVolumeSnapBlock(new int3(block.x, block.y, block.z - 1));
            RefreshVolumeSnapBlock(new int3(block.x, block.y, block.z + 1));
        }

        void RefreshVolumeSnapBlock(int3 block)
        {
            if (!volActive.TryGetValue(block, out var vc)) return;
            int desiredMask = SnapMaskFor(block);
            if (volPendingSet.Contains(block))
            {
                if (vc.pendingSnapMask != desiredMask)
                    QueueUrgentVolume(block);
                return;
            }
            if (vc.meshSnapMask != desiredMask)
                QueueUrgentVolume(block);
        }

        /// <summary>Подземный мир нужен ровно тем чанкам, у которых LOD 0. Один радиус для всего.</summary>
        void SyncVolume(Chunk ch)
        {
            bool want = underground && ch.lod == 0;
            if (want && !ch.vol) EnableVolume(ch);
            else if (!want && ch.vol) DisableVolume(ch);
        }

        void RefreshVolume(int2 center)
        {
            foreach (var kv in active) SyncVolume(kv.Value);

            if (volQueueHead > 0) { volQueue.RemoveRange(0, Mathf.Min(volQueueHead, volQueue.Count)); }
            volQueue.Sort((a, b) => VolDist(a).CompareTo(VolDist(b)));
            volQueueHead = 0;
        }

        float VolDist(int3 c)
        {
            if (target == null) return 0f;
            Vector3 localMid = new Vector3(c.x * VX + VX * 0.5f, VolYMin + c.y * VY + VY * 0.5f, c.z * VZ + VZ * 0.5f);
            Vector3 worldMid = transform.TransformPoint(localMid);
            return (worldMid - target.position).sqrMagnitude;
        }

        void EnableVolume(Chunk ch)
        {
            int k = BlocksPerChunk;
            const float surfacePadding = 2f; // запас на вертикальную подгонку граничных вершин volume mesh
            int cyMax = Mathf.Max(0, Mathf.FloorToInt((ch.maxY + surfacePadding - VolYMin) / VY));
            if (chunkEditTop.TryGetValue(ch.coord, out int top)) cyMax = Mathf.Max(cyMax, top);   // насыпь выше исходного рельефа
            int cyMin = Mathf.Clamp(Mathf.FloorToInt((ch.minY - surfacePadding - VolYMin) / VY), 0, cyMax);
            if (ch.volCoords == null) ch.volCoords = new List<int3>();
            ch.volCoords.Clear();
            ch.vol = true;
            ch.hfColReleased = false;
            ch.volReady = 0;
            ch.volTotal = 0;

            // Blocks below the lowest natural surface are guaranteed solid. Do not allocate or mesh them
            // until excavation explicitly touches them; EnsureBlock creates those blocks on demand.
            for (int cy = cyMin; cy <= cyMax; cy++)
            {
                for (int i = 0; i < k; i++)
                {
                    for (int j = 0; j < k; j++)
                    {
                        var coord = new int3(ch.coord.x * k + i, cy, ch.coord.y * k + j);
                        if (volActive.ContainsKey(coord)) continue;
                        volActive[coord] = RentVol(coord, ch);
                        ch.volCoords.Add(coord);
                        ch.volTotal++;
                        QueueVolume(coord);
                    }
                }
            }
            // Restore only blocks that contain saved excavation edits. Unmodified deep rock stays unloaded.
            if (editedBlocksByChunk.TryGetValue(ch.coord, out var editedBlocks))
            {
                foreach (var coord in editedBlocks)
                {
                    if (volActive.ContainsKey(coord)) continue;
                    if (EnsureBlock(coord)) QueueVolume(coord);
                }
            }

        }

        void DisableVolume(Chunk ch)
        {
            if (ch.volCoords != null)
            {
                for (int i = 0; i < ch.volCoords.Count; i++) RecycleVol(ch.volCoords[i]);
                ch.volCoords.Clear();
            }
            ch.vol = false;
            ch.volHidden = false;
            ch.hfColReleased = false;
            if (ch.renderer != null) ch.renderer.enabled = true;
            if (ch.go != null && ch.go.activeSelf && colliders) UpdateCollider(ch, lastCenter);
        }

        void QueueVolume(int3 coord)
        {
            if (volPendingSet.Contains(coord))
            {
                volDirtySet.Add(coord);
                return;
            }
            if (volUrgentSet.Contains(coord)) return;
            for (int i = volQueueHead; i < volQueue.Count; i++)
                if (volQueue[i].Equals(coord)) return;
            volQueue.Add(coord);
        }

        void QueueUrgentVolume(int3 coord)
        {
            if (volPendingSet.Contains(coord))
            {
                volDirtySet.Add(coord);
                return;
            }

            // Promote an already queued normal-priority block instead of scheduling it twice.
            for (int i = volQueueHead; i < volQueue.Count; i++)
            {
                if (!volQueue[i].Equals(coord)) continue;
                volQueue.RemoveAt(i);
                break;
            }

            if (volUrgentSet.Add(coord)) volUrgent.Add(coord);
        }

        VolChunk RentVol(int3 coord, Chunk hf)
        {
            VolChunk vc;
            if (volPool.Count > 0)
            {
                vc = volPool.Pop();
                vc.go.SetActive(true);
            }
            else
            {
                var go = new GameObject("Volume");
                go.transform.SetParent(transform, false);
                if (hideChunksInHierarchy) go.hideFlags = HideFlags.HideInHierarchy;
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = activeTerrainMat;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var mesh = new Mesh { name = "LowPolyVolume", indexFormat = IndexFormat.UInt16 };
                mesh.MarkDynamic();
                mf.sharedMesh = mesh;
                vc = new VolChunk { go = go, mesh = mesh };
            }
            vc.coord = coord;
            vc.hf = hf;
            vc.columnData = GetOrCreateVolumeColumnData(new int2(coord.x, coord.z));
            vc.ready = false;
            vc.verts = 0;
            vc.meshSnapMask = -1;
            vc.pendingSnapMask = -1;
            vc.version++;
            vc.go.transform.localPosition = new Vector3(coord.x * VX, VolYMin + coord.y * VY, coord.z * VZ);
            vc.go.SetActive(false);
            return vc;
        }

        void RecycleVol(int3 coord)
        {
            if (!volActive.TryGetValue(coord, out var vc)) return;
            volActive.Remove(coord);
            vc.version++;
            vc.pendingSnapMask = -1;
            if (vc.col != null) { vc.col.sharedMesh = null; vc.col.enabled = false; }
            vc.mesh.Clear();
            vc.go.SetActive(false);
            if (vc.columnData != null)
            {
                var column = vc.columnData;
                vc.columnData = null;
                if (column.activeBlocks > 0) column.activeBlocks--;
                TryReleaseVolumeColumnData(column);
            }
            volPool.Push(vc);
            RefreshVolumeSnapNeighbors(coord);
        }

        /// <summary>Блок, которого ещё нет (насыпь выше исходного рельефа), создаётся на лету.</summary>
        bool EnsureBlock(int3 coord)
        {
            if (volActive.ContainsKey(coord)) return true;
            if (!active.TryGetValue(ChunkOfBlock(coord), out var ch) || !ch.vol) return false;
            volActive[coord] = RentVol(coord, ch);
            ch.volCoords.Add(coord);
            ch.volTotal++;
            return true;
        }

        VolColumnData GetOrCreateVolumeColumnData(int2 coord)
        {
            if (!volColumnData.TryGetValue(coord, out var data))
            {
                data = new VolColumnData(coord);
                volColumnData.Add(coord, data);
            }
            data.activeBlocks++;
            return data;
        }

        void TryReleaseVolumeColumnData(VolColumnData data)
        {
            if (data == null || data.activeBlocks > 0 || data.pendingJobs > 0) return;
            if (data.buildScheduled) data.buildHandle.Complete();
            if (volColumnData.TryGetValue(data.coord, out var current) && object.ReferenceEquals(current, data))
                volColumnData.Remove(data.coord);
            data.Dispose();
        }

        // ---------- задания ----------

        void PumpVolume()
        {
            if (volActive.Count == 0 && volPending.Count == 0) return;

            int scheduleQuota = GetJobQuota(1);
            while (volPending.Count < scheduleQuota && TotalPendingJobs < maxTotalJobsInFlight)
            {
                int3 c;
                if (volUrgent.Count > 0)
                {
                    c = volUrgent[volUrgent.Count - 1];
                    volUrgent.RemoveAt(volUrgent.Count - 1);
                    volUrgentSet.Remove(c);
                }
                else if (volQueueHead < volQueue.Count) c = volQueue[volQueueHead++];
                else break;

                if (!volActive.TryGetValue(c, out var vc)) continue;
                if (!volPendingSet.Add(c))
                {
                    volDirtySet.Add(c);
                    continue;
                }
                volPending.Add(ScheduleVol(vc));
            }
            if (volQueueHead >= volQueue.Count) { volQueue.Clear(); volQueueHead = 0; }

            int applied = 0;
            for (int i = 0; i < volPending.Count &&
                            applied < maxMeshesPerFrame + 2 &&
                            meshApplicationsThisFrame < maxMeshApplicationsPerFrame;)
            {
                var j = volPending[i];
                if (j.handle.IsCompleted)
                {
                    j.handle.Complete();
                    volPending.RemoveAt(i);
                    volPendingSet.Remove(j.coord);
                    FinishVol(j);
                    if (volDirtySet.Remove(j.coord) && volActive.ContainsKey(j.coord))
                        QueueUrgentVolume(j.coord);
                    applied++;
                    meshApplicationsThisFrame++;
                }
                else i++;
            }

            if (Time.unscaledTime >= nextColliderCheck)
            {
                nextColliderCheck = Time.unscaledTime + 0.1f;
                UpdateVolumeColliders();
            }
        }

        VolPending ScheduleVol(VolChunk vc)
        {
            vc.version++;
            var buf = volBufPool.Count > 0 ? volBufPool.Pop() : new VolBuffers();
            NativeArray<float> eb = editBufPool.Count > 0 ? editBufPool.Pop() : new NativeArray<float>(VolumeEditSamples, Allocator.Persistent);
            bool has = edits.TryGetValue(vc.coord, out float[] grid);
            if (has) eb.CopyFrom(grid);

            var columns = vc.columnData;
            if (columns == null)
            {
                columns = GetOrCreateVolumeColumnData(new int2(vc.coord.x, vc.coord.z));
                vc.columnData = columns;
            }
            columns.pendingJobs++;
            if (!columns.buildScheduled)
            {
                var columnJob = new BuildVolumeColumnJob
                {
                    origin = new float2(columns.coord.x * VX, columns.coord.y * VZ),
                    noiseP = noiseParams,
                    heights = columns.heights,
                    moisture = columns.moisture
                };
                columns.buildHandle = columnJob.Schedule(VolumeColumnSamples, 64);
                columns.buildScheduled = true;
            }

            int snapMask = SnapMaskFor(vc.coord);
            vc.pendingSnapMask = snapMask;
            var job = new BuildVolumeJob
            {
                chunk = vc.coord,
                yMin = VolYMin,
                pal = paletteParams,
                hasEdit = has,
                edit = eb,
                snapMask = snapMask,
                vertices = buf.vertices,
                normals = buf.normals,
                colors = buf.colors,
                uvs = buf.uvs,
                indices = buf.indices,
                count = buf.count,
                columnHeights = columns.heights,
                columnMoisture = columns.moisture
            };
            return new VolPending
            {
                coord = vc.coord,
                chunk = vc,
                version = vc.version,
                snapMask = snapMask,
                buffers = buf,
                edit = eb,
                columnData = columns,
                handle = job.Schedule(columns.buildHandle)
            };
        }

        void ReleaseVol(VolPending j)
        {
            if (volBufPool.Count >= 10) j.buffers.Dispose(); else volBufPool.Push(j.buffers);
            if (editBufPool.Count >= 10) j.edit.Dispose(); else editBufPool.Push(j.edit);

            if (j.columnData != null)
            {
                var column = j.columnData;
                j.columnData = null;
                if (column.pendingJobs > 0) column.pendingJobs--;
                TryReleaseVolumeColumnData(column);
            }
        }

        void FinishVol(VolPending j)
        {
            if (!volActive.TryGetValue(j.coord, out var vc) || !object.ReferenceEquals(vc, j.chunk) || vc.version != j.version)
            {
                ReleaseVol(j);
                return;
            }

            vc.pendingSnapMask = -1;

            if (j.buffers.count[1] != 0)
            {
                Debug.LogError($"[LowPoly] Volume mesh buffer overflow in block {j.coord}. The incomplete mesh was rejected; the previous valid mesh is retained.");
                ReleaseVol(j);
                return;
            }

            int n = j.buffers.count[0];
            var m = vc.mesh;
            m.Clear(false);
            vc.verts = n;
            vc.meshSnapMask = j.snapMask;
            if (n > 0)
            {
                m.SetVertices(j.buffers.vertices, 0, n);
                m.SetNormals(j.buffers.normals, 0, n);
                m.SetColors(j.buffers.colors, 0, n);
                m.SetUVs(0, j.buffers.uvs, 0, n);
                m.SetIndices(j.buffers.indices, 0, n, MeshTopology.Triangles, 0, false);
                m.bounds = new Bounds(
                    new Vector3(VX * 0.5f, VY * 0.5f, VZ * 0.5f),
                    new Vector3(VX + 2f, VY + 2f, VZ + 2f));
                // Keep this block hidden until every volume block owned by the surface chunk is ready.
                // If the chunk was already handed off, keep rebuilt blocks visible.
                vc.go.SetActive(vc.hf != null && vc.hf.volHidden);
            }
            else vc.go.SetActive(false);

            if (vc.col != null && vc.col.enabled)
            {
                vc.col.sharedMesh = null;
                if (n > 0) vc.col.sharedMesh = m;
            }
            ReleaseVol(j);

            if (!vc.ready)
            {
                vc.ready = true;
                vc.hf.volReady++;
                if (vc.hf.volReady >= vc.hf.volTotal) HideSurface(vc.hf);
            }
        }

        /// <summary>
        /// Подземный меш готов целиком — наземный меш чанка больше не рисуется. Его коллайдер остаётся,
        /// пока подземные блоки рядом с игроком не получили свои (иначе можно провалиться).
        /// </summary>
        void HideSurface(Chunk ch)
        {
            // This method runs on the main thread: switch the whole chunk in one update,
            // never render a partially completed volume over the still-visible heightfield.
            ch.volHidden = true;
            if (ch.renderer != null) ch.renderer.enabled = false;

            if (ch.volCoords == null) return;
            for (int i = 0; i < ch.volCoords.Count; i++)
            {
                int3 coord = ch.volCoords[i];
                if (!volActive.TryGetValue(coord, out var vc)) continue;
                if (vc.go != null) vc.go.SetActive(vc.ready && vc.verts > 0);
            }

            // Neighbouring chunks may have been projected against this chunk's heightfield.
            // Rebuild only faces whose seam mode changed after this volume became visible.
            for (int i = 0; i < ch.volCoords.Count; i++)
                RefreshVolumeSnapNeighbors(ch.volCoords[i]);
        }

        bool VolCollidersReady(Chunk ch, Vector3 tp, float near)
        {
            if (ch.volCoords == null) return true;
            for (int i = 0; i < ch.volCoords.Count; i++)
            {
                if (!volActive.TryGetValue(ch.volCoords[i], out var vc)) continue;
                if (!vc.ready) return false;
                if (vc.verts == 0) continue;
                if (BlockDistance(vc, tp) > near) continue;
                if (vc.col == null || !vc.col.enabled || vc.col.sharedMesh == null) return false;
            }
            return true;
        }

        float BlockDistance(VolChunk vc, Vector3 tp)
        {
            Vector3 mid = transform.TransformPoint(new Vector3(
                vc.coord.x * VX + VX * 0.5f,
                VolYMin + vc.coord.y * VY + VY * 0.5f,
                vc.coord.z * VZ + VZ * 0.5f));
            float halfDiagonal = 0.5f * Mathf.Sqrt(VX * VX + VY * VY + VZ * VZ);
            return (mid - tp).magnitude - halfDiagonal;   // до ближней грани сегмента
        }

        void UpdateVolumeColliders()
        {
            if (target == null || !colliders) return;
            Vector3 tp = target.position;
            float near = volumeColliderDistance, far = volumeColliderDistance + 12f;

            colTmp.Clear();
            foreach (var kv in volActive)
            {
                var vc = kv.Value;
                if (!vc.ready || vc.verts == 0) continue;
                float d = BlockDistance(vc, tp);
                bool has = vc.col != null && vc.col.enabled && vc.col.sharedMesh != null;
                if (d <= near && !has) colTmp.Add(vc);
                else if (d > far && vc.col != null && vc.col.enabled)
                {
                    vc.col.sharedMesh = null;
                    vc.col.enabled = false;
                }
            }
            if (colTmp.Count > 1) colTmp.Sort((a, b) => BlockDistance(a, tp).CompareTo(BlockDistance(b, tp)));
            int budget = 4;
            for (int i = 0; i < colTmp.Count && budget > 0; i++, budget--)
            {
                var vc = colTmp[i];
                if (vc.col == null) vc.col = vc.go.AddComponent<MeshCollider>();
                vc.col.enabled = true;
                vc.col.sharedMesh = vc.mesh;
            }

            // наземный коллайдер убираем только когда подземные блоки вокруг игрока уже держат пол
            foreach (var kv in active)
            {
                Chunk ch = kv.Value;
                if (!ch.vol || !ch.volHidden || ch.hfColReleased) continue;
                if (VolCollidersReady(ch, tp, near))
                {
                    ch.hfColReleased = true;
                    if (ch.collider != null) { ch.collider.sharedMesh = null; ch.collider.enabled = false; }
                }
            }
        }

        void ClearVolume()
        {
            for (int i = 0; i < volPending.Count; i++)
            {
                volPending[i].handle.Complete();
                volPending[i].buffers.Dispose();
                volPending[i].edit.Dispose();
            }
            volPending.Clear();
            volPendingSet.Clear();
            volDirtySet.Clear();

            foreach (var kv in volActive) DestroyVol(kv.Value);
            volActive.Clear();
            while (volPool.Count > 0) DestroyVol(volPool.Pop());
            while (volBufPool.Count > 0) volBufPool.Pop().Dispose();
            while (editBufPool.Count > 0) editBufPool.Pop().Dispose();
            foreach (var column in volColumnData.Values) column.Dispose();
            volColumnData.Clear();
            volQueue.Clear(); volQueueHead = 0;
            volUrgent.Clear(); volUrgentSet.Clear();
            propsDirty.Clear();
        }

        void DestroyVol(VolChunk vc)
        {
            if (vc.mesh) Destroy(vc.mesh);
            if (vc.go) Destroy(vc.go);
        }

        // ---------- копание ----------

        static int EditIdx(int x, int y, int z) { return x + VPX * (y + VPY * z); }

        int3 OwnerChunk(int wx, int wy, int wz)
        {
            return new int3(FloorDiv(wx, VX), FloorDiv(wy - (int)VolYMin, VY), FloorDiv(wz, VZ));
        }

        float GetEdit(int wx, int wy, int wz)
        {
            int3 oc = OwnerChunk(wx, wy, wz);
            if (!edits.TryGetValue(oc, out float[] g)) return 0f;
            int lx = wx - oc.x * VX + 1, ly = wy - ((int)VolYMin + oc.y * VY) + 1, lz = wz - oc.z * VZ + 1;
            return g[EditIdx(lx, ly, lz)];
        }

        void AddEdit(int wx, int wy, int wz, float delta, HashSet<int3> touched)
        {
            int3 oc = OwnerChunk(wx, wy, wz);
            int lx = wx - oc.x * VX, ly = wy - ((int)VolYMin + oc.y * VY), lz = wz - oc.z * VZ;

            // отсчёт на краю блока входит и в отступ соседнего блока — правим обе копии
            for (int ox = (lx == 0 ? -1 : 0); ox <= (lx == VX - 1 ? 1 : 0); ox++)
            {
                for (int oy = (ly == 0 ? -1 : 0); oy <= (ly == VY - 1 ? 1 : 0); oy++)
                {
                    for (int oz = (lz == 0 ? -1 : 0); oz <= (lz == VZ - 1 ? 1 : 0); oz++)
                    {
                        int3 cc = new int3(oc.x + ox, oc.y + oy, oc.z + oz);
                        if (cc.y < 0) continue;
                        if (!edits.TryGetValue(cc, out float[] g))
                        {
                            g = new float[VolumeEditSamples];
                            edits[cc] = g;
                            int2 ownerChunk = ChunkOfBlock(cc);
                            if (!editedBlocksByChunk.TryGetValue(ownerChunk, out var blockSet))
                            {
                                blockSet = new HashSet<int3>();
                                editedBlocksByChunk.Add(ownerChunk, blockSet);
                            }
                            blockSet.Add(cc);
                        }
                        int ix = wx - cc.x * VX + 1, iy = wy - ((int)VolYMin + cc.y * VY) + 1, iz = wz - cc.z * VZ + 1;
                        int idx = EditIdx(ix, iy, iz);
                        g[idx] = Mathf.Clamp(g[idx] + delta, -14f, 14f);
                        touched.Add(cc);
                    }
                }
            }
        }

        /// <summary>Колонка (wx, wz) тронута раскопками: там не ставим деревья и камни.</summary>
        void MarkDisturbed(int wx, int wz)
        {
            int cs = Mathf.RoundToInt(chunkSize);
            int2 c = new int2(FloorDiv(wx, cs), FloorDiv(wz, cs));
            if (!disturbed.TryGetValue(c, out byte[] m))
            {
                m = new byte[cs * cs];
                disturbed[c] = m;
            }
            m[FloorMod(wz, cs) * cs + FloorMod(wx, cs)] = 1;
            propsDirty.Add(c);
        }

        /// <summary>Блок с правками запоминается: чанк остаётся подробным на любом расстоянии, правки не «забываются».</summary>
        void NoteEdited(int3 block)
        {
            int2 c = ChunkOfBlock(block);
            editedChunks.Add(c);
            if (!chunkEditTop.TryGetValue(c, out int top) || block.y > top) chunkEditTop[c] = block.y;
            if (active.TryGetValue(c, out var ch) && ch.lod != 0) { relodQueue.Add(c); relodUnsorted = true; }
        }

        /// <summary>
        /// Копает (add = false) или насыпает (add = true) шар радиусом radius в мировой точке.
        /// Работает в радиусе LOD 0. Вызывает OnMined с выкопанными материалами.
        /// </summary>
        public void Terraform(Vector3 worldPoint, float radius, bool add, float strength = 3.5f)
        {
            if (!underground) return;
            Vector3 lp = transform.InverseTransformPoint(worldPoint);
            int x0 = Mathf.FloorToInt(lp.x - radius), x1 = Mathf.CeilToInt(lp.x + radius);
            int y0 = Mathf.Max(Mathf.FloorToInt(lp.y - radius), (int)VolYMin + 1), y1 = Mathf.CeilToInt(lp.y + radius);
            int z0 = Mathf.FloorToInt(lp.z - radius), z1 = Mathf.CeilToInt(lp.z + radius);

            touchedEditBlocks.Clear();
            int minedDirt = 0, minedRock = 0, minedSand = 0;
            float radiusSq = radius * radius;

            for (int wz = z0; wz <= z1; wz++)
            {
                for (int wx = x0; wx <= x1; wx++)
                {
                    float surfH = 0f;
                    bool haveCol = false, marked = false;

                    for (int wy = y0; wy <= y1; wy++)
                    {
                        float dx = wx - lp.x, dy = wy - lp.y, dz = wz - lp.z;
                        float distSq = dx * dx + dy * dy + dz * dz;
                        if (distSq >= radiusSq) continue;
                        float dist = Mathf.Sqrt(distSq);
                        float w = 1f - dist / radius;
                        w = w * w * (3f - 2f * w);
                        float delta = (add ? 1f : -1f) * strength * w;

                        if (!haveCol)
                        {
                            surfH = WorldField.Height(wx, wz, noiseParams);
                            haveCol = true;
                        }
                        if (!marked) { MarkDisturbed(wx, wz); marked = true; }

                        if (!add)
                        {
                            float baseD = VoxelField.Density(new float3(wx, wy, wz), surfH);
                            float before = baseD + GetEdit(wx, wy, wz);
                            if (before > 0f && before + delta <= 0f)
                            {
                                float moist = LowPolyNoise.Moisture(wx, wz, noiseParams);
                                int mat = VoxelField.MinedMaterial(new float3(wx, wy, wz), surfH, moist, paletteParams);
                                if (mat == (int)MatId.Dirt) minedDirt++;
                                else if (mat == (int)MatId.Rock) minedRock++;
                                else if (mat == (int)MatId.Sand) minedSand++;
                            }
                        }
                        AddEdit(wx, wy, wz, delta, touchedEditBlocks);
                    }
                }
            }


            foreach (var cc in touchedEditBlocks)
            {
                NoteEdited(cc);
                if (EnsureBlock(cc)) QueueUrgentVolume(cc);
            }
            propsDirtyTime = Time.unscaledTime + 0.6f;

            if (OnMined != null)
            {
                if (minedDirt > 0) OnMined((int)MatId.Dirt, minedDirt);
                if (minedRock > 0) OnMined((int)MatId.Rock, minedRock);
                if (minedSand > 0) OnMined((int)MatId.Sand, minedSand);
            }
        }

        /// <summary>Забыть все раскопки.</summary>
        public void ClearEdits()
        {
            edits.Clear();
            editedBlocksByChunk.Clear();
            editedChunks.Clear();
            chunkEditTop.Clear();
            disturbed.Clear();
            foreach (var kv in volActive) QueueUrgentVolume(kv.Key);
            foreach (var kv in active) propsDirty.Add(kv.Key);
            propsDirtyTime = Time.unscaledTime;
        }
    }
}
