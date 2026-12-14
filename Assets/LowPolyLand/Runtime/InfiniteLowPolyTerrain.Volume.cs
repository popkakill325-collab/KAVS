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
    /// Объёмный грунт вокруг игрока: слои (дёрн → грунт → камень), пещеры, руды и копание.
    /// Дальше от игрока остаётся лёгкая поверхность без пещер.
    /// </summary>
    public sealed partial class InfiniteLowPolyTerrain
    {
        [Header("Подземелье: слои, пещеры, руды, копание")]
        [Tooltip("Объёмный грунт рядом с игроком: пещеры, руды, раскопки")]
        public bool underground = true;
        [Tooltip("Радиус объёмного грунта в чанках (64 м). 1.6 = около 100 м вокруг")]
        [Range(0f, 4f)] public float volumeRadius = 1.6f;
        public CaveSettings caves = new CaveSettings();
        [Tooltip("Количество руд: 0 = нет, 1 = норма, 2 = много")]
        [Range(0f, 2f)] public float oreAmount = 1f;
        [Tooltip("Расстояние от цели (м), в пределах которого подземные куски получают коллайдер")]
        [Range(16f, 160f)] public float volumeColliderDistance = 64f;

        /// <summary>Нижняя граница объёмного мира (м). Ниже — сплошное дно.</summary>
        public const float VolYMin = -96f;
        const int VN = BuildVolumeJob.N;
        const int VP = BuildVolumeJob.P;

        /// <summary>Игрок выкопал материал: id (1 грунт, 2 камень, 3 песок, 9 железо, 10 медь, 11 серебро, 12 золото) и количество (м³).</summary>
        public event Action<int, int> OnMined;

        sealed class VolChunk
        {
            public int3 coord;
            public int version;
            public Chunk hf;
            public bool ready;
            public GameObject go;
            public Mesh mesh;
            public MeshCollider col;
            public int verts;
        }
        sealed class VolPending
        {
            public int3 coord; public int version;
            public JobHandle handle; public VolBuffers buffers; public NativeArray<float> edit;
        }

        readonly Dictionary<int3, VolChunk> volActive = new Dictionary<int3, VolChunk>();
        readonly List<VolPending> volPending = new List<VolPending>();
        readonly Stack<VolChunk> volPool = new Stack<VolChunk>();
        readonly Stack<VolBuffers> volBufPool = new Stack<VolBuffers>();
        readonly Stack<NativeArray<float>> editBufPool = new Stack<NativeArray<float>>();
        readonly List<int3> volQueue = new List<int3>();
        readonly List<int3> volUrgent = new List<int3>();
        readonly Dictionary<int3, float[]> edits = new Dictionary<int3, float[]>();
        int volQueueHead;
        CaveParams caveParams;
        OreParams oreParams;
        float nextColliderCheck;

        // ---------- настройка ----------

        void SetupVolume()
        {
            caveParams = caves.ToParams(noiseParams);
            oreParams = OreParams.Make(noiseParams, oreAmount);
        }

        void MaybeEnableVolume(Chunk ch)
        {
            if (!underground || volumeRadius <= 0f || ch.vol || ch.lod != 0) return;
            if (D2(ch.coord, lastCenter) <= volumeRadius * volumeRadius) EnableVolume(ch);
        }

        void RefreshVolume(int2 center)
        {
            float r2 = volumeRadius * volumeRadius;
            float off = volumeRadius + 0.6f;
            float off2 = off * off;
            bool on = underground && volumeRadius > 0f;

            foreach (var kv in active)
            {
                Chunk ch = kv.Value;
                int dd = D2(kv.Key, center);
                if (on && ch.lod == 0 && dd <= r2 && !ch.vol) EnableVolume(ch);
                else if (ch.vol && (!on || dd > off2)) DisableVolume(ch);
            }

            if (volQueueHead > 0) { volQueue.RemoveRange(0, Mathf.Min(volQueueHead, volQueue.Count)); }
            volQueue.Sort((a, b) => VolDist(a).CompareTo(VolDist(b)));
            volQueueHead = 0;
        }

        float VolDist(int3 c)
        {
            if (target == null) return 0f;
            Vector3 mid = new Vector3(c.x * VN + 16f, VolYMin + c.y * VN + 16f, c.z * VN + 16f);
            return (mid - target.position).sqrMagnitude;
        }

        void EnableVolume(Chunk ch)
        {
            int k = Mathf.Max(1, Mathf.RoundToInt(chunkSize / VN));
            int cyMax = Mathf.Max(0, Mathf.FloorToInt((ch.maxY + 10f - VolYMin) / VN));
            if (ch.volCoords == null) ch.volCoords = new List<int3>();
            ch.volCoords.Clear();
            ch.vol = true;
            ch.volReady = 0;
            ch.volTotal = 0;

            for (int cy = 0; cy <= cyMax; cy++)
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
                        volQueue.Add(coord);
                    }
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
            if (ch.renderer != null) ch.renderer.enabled = true;
            if (ch.go != null && ch.go.activeSelf && colliders) UpdateCollider(ch, lastCenter);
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
            vc.ready = false;
            vc.verts = 0;
            vc.version++;
            vc.go.transform.localPosition = new Vector3(coord.x * VN, VolYMin + coord.y * VN, coord.z * VN);
            vc.go.SetActive(false);
            return vc;
        }

        void RecycleVol(int3 coord)
        {
            if (!volActive.TryGetValue(coord, out var vc)) return;
            volActive.Remove(coord);
            vc.version++;
            if (vc.col != null) { vc.col.sharedMesh = null; vc.col.enabled = false; }
            vc.mesh.Clear();
            vc.go.SetActive(false);
            volPool.Push(vc);
        }

        // ---------- задания ----------

        void PumpVolume()
        {
            if (volActive.Count == 0 && volPending.Count == 0) return;

            while (volPending.Count < maxJobsInFlight)
            {
                int3 c;
                if (volUrgent.Count > 0) { c = volUrgent[volUrgent.Count - 1]; volUrgent.RemoveAt(volUrgent.Count - 1); }
                else if (volQueueHead < volQueue.Count) c = volQueue[volQueueHead++];
                else break;

                if (!volActive.TryGetValue(c, out var vc)) continue;
                volPending.Add(ScheduleVol(vc));
            }
            if (volQueueHead >= volQueue.Count) { volQueue.Clear(); volQueueHead = 0; }

            int applied = 0;
            for (int i = 0; i < volPending.Count && applied < maxMeshesPerFrame + 2;)
            {
                var j = volPending[i];
                if (j.handle.IsCompleted)
                {
                    j.handle.Complete();
                    volPending.RemoveAt(i);
                    FinishVol(j);
                    applied++;
                }
                else i++;
            }

            if (Time.unscaledTime >= nextColliderCheck)
            {
                nextColliderCheck = Time.unscaledTime + 0.2f;
                UpdateVolumeColliders();
            }
        }

        VolPending ScheduleVol(VolChunk vc)
        {
            vc.version++;
            var buf = volBufPool.Count > 0 ? volBufPool.Pop() : new VolBuffers();
            NativeArray<float> eb = editBufPool.Count > 0 ? editBufPool.Pop() : new NativeArray<float>(VP * VP * VP, Allocator.Persistent);
            bool has = edits.TryGetValue(vc.coord, out float[] grid);
            if (has) eb.CopyFrom(grid);

            var job = new BuildVolumeJob
            {
                chunk = vc.coord,
                yMin = VolYMin,
                noiseP = noiseParams,
                pal = paletteParams,
                caveP = caveParams,
                oreP = oreParams,
                hasEdit = has,
                edit = eb,
                vertices = buf.vertices,
                normals = buf.normals,
                colors = buf.colors,
                uvs = buf.uvs,
                indices = buf.indices,
                count = buf.count
            };
            return new VolPending { coord = vc.coord, version = vc.version, buffers = buf, edit = eb, handle = job.Schedule() };
        }

        void ReleaseVol(VolPending j)
        {
            if (volBufPool.Count >= 10) j.buffers.Dispose(); else volBufPool.Push(j.buffers);
            if (editBufPool.Count >= 10) j.edit.Dispose(); else editBufPool.Push(j.edit);
        }

        void FinishVol(VolPending j)
        {
            if (!volActive.TryGetValue(j.coord, out var vc) || vc.version != j.version)
            {
                ReleaseVol(j);
                return;
            }

            int n = j.buffers.count[0];
            var m = vc.mesh;
            m.Clear(false);
            vc.verts = n;
            if (n > 0)
            {
                m.SetVertices(j.buffers.vertices, 0, n);
                m.SetNormals(j.buffers.normals, 0, n);
                m.SetColors(j.buffers.colors, 0, n);
                m.SetUVs(0, j.buffers.uvs, 0, n);
                m.SetIndices(j.buffers.indices, 0, n, MeshTopology.Triangles, 0, false);
                m.bounds = new Bounds(new Vector3(VN * 0.5f, VN * 0.5f, VN * 0.5f), new Vector3(VN + 2f, VN + 2f, VN + 2f));
                vc.go.SetActive(true);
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

        void HideSurface(Chunk ch)
        {
            ch.volHidden = true;
            if (ch.renderer != null) ch.renderer.enabled = false;
            if (ch.collider != null) { ch.collider.sharedMesh = null; ch.collider.enabled = false; }
        }

        void UpdateVolumeColliders()
        {
            if (target == null) return;
            if (!colliders) return;
            Vector3 tp = target.position;
            float near = volumeColliderDistance, far = volumeColliderDistance + 12f;
            int budget = 2;

            foreach (var kv in volActive)
            {
                var vc = kv.Value;
                if (!vc.ready || vc.verts == 0) continue;
                Vector3 mid = new Vector3(vc.coord.x * VN + 16f, VolYMin + vc.coord.y * VN + 16f, vc.coord.z * VN + 16f);
                float d = (mid - tp).magnitude - 24f; // до ближней грани куска
                bool has = vc.col != null && vc.col.enabled && vc.col.sharedMesh != null;
                if (d <= near && !has && budget > 0)
                {
                    if (vc.col == null) vc.col = vc.go.AddComponent<MeshCollider>();
                    vc.col.enabled = true;
                    vc.col.sharedMesh = vc.mesh;
                    budget--;
                }
                else if (d > far && vc.col != null && vc.col.enabled)
                {
                    vc.col.sharedMesh = null;
                    vc.col.enabled = false;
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

            foreach (var kv in volActive) DestroyVol(kv.Value);
            volActive.Clear();
            while (volPool.Count > 0) DestroyVol(volPool.Pop());
            while (volBufPool.Count > 0) volBufPool.Pop().Dispose();
            while (editBufPool.Count > 0) editBufPool.Pop().Dispose();
            volQueue.Clear(); volQueueHead = 0;
            volUrgent.Clear();
        }

        void DestroyVol(VolChunk vc)
        {
            if (vc.mesh) Destroy(vc.mesh);
            if (vc.go) Destroy(vc.go);
        }

        // ---------- копание ----------

        static int FloorDiv(int a, int b) { return Mathf.FloorToInt((float)a / b); }

        static int EditIdx(int x, int y, int z) { return x + VP * (y + VP * z); }

        int3 OwnerChunk(int wx, int wy, int wz)
        {
            return new int3(FloorDiv(wx, VN), FloorDiv(wy - (int)VolYMin, VN), FloorDiv(wz, VN));
        }

        float GetEdit(int wx, int wy, int wz)
        {
            int3 oc = OwnerChunk(wx, wy, wz);
            if (!edits.TryGetValue(oc, out float[] g)) return 0f;
            int lx = wx - oc.x * VN + 1, ly = wy - ((int)VolYMin + oc.y * VN) + 1, lz = wz - oc.z * VN + 1;
            return g[EditIdx(lx, ly, lz)];
        }

        void AddEdit(int wx, int wy, int wz, float delta, HashSet<int3> touched)
        {
            int3 oc = OwnerChunk(wx, wy, wz);
            int lx = wx - oc.x * VN, ly = wy - ((int)VolYMin + oc.y * VN), lz = wz - oc.z * VN;

            for (int ox = (lx == 0 ? -1 : 0); ox <= (lx == VN - 1 ? 1 : 0); ox++)
            {
                if (ox != 0 && !(ox == -1 && lx == 0) && !(ox == 1 && lx == VN - 1)) continue;
                for (int oy = (ly == 0 ? -1 : 0); oy <= (ly == VN - 1 ? 1 : 0); oy++)
                {
                    for (int oz = (lz == 0 ? -1 : 0); oz <= (lz == VN - 1 ? 1 : 0); oz++)
                    {
                        int3 cc = new int3(oc.x + ox, oc.y + oy, oc.z + oz);
                        if (cc.y < 0) continue;
                        if (!edits.TryGetValue(cc, out float[] g))
                        {
                            g = new float[VP * VP * VP];
                            edits[cc] = g;
                        }
                        int ix = wx - cc.x * VN + 1, iy = wy - ((int)VolYMin + cc.y * VN) + 1, iz = wz - cc.z * VN + 1;
                        int idx = EditIdx(ix, iy, iz);
                        g[idx] = Mathf.Clamp(g[idx] + delta, -14f, 14f);
                        touched.Add(cc);
                    }
                }
            }
        }

        /// <summary>
        /// Копает (add = false) или насыпает (add = true) шар радиусом radius в мировой точке.
        /// Работает там, где включён объёмный грунт. Вызывает OnMined с выкопанными материалами.
        /// </summary>
        public void Terraform(Vector3 worldPoint, float radius, bool add, float strength = 3.5f)
        {
            if (!underground) return;
            Vector3 lp = transform.InverseTransformPoint(worldPoint);
            int x0 = Mathf.FloorToInt(lp.x - radius), x1 = Mathf.CeilToInt(lp.x + radius);
            int y0 = Mathf.Max(Mathf.FloorToInt(lp.y - radius), (int)VolYMin + 1), y1 = Mathf.CeilToInt(lp.y + radius);
            int z0 = Mathf.FloorToInt(lp.z - radius), z1 = Mathf.CeilToInt(lp.z + radius);

            var touched = new HashSet<int3>();
            var colH = new Dictionary<int2, float>();
            var colRm = new Dictionary<int2, float>();
            int[] mined = new int[13];

            for (int wz = z0; wz <= z1; wz++)
            {
                for (int wx = x0; wx <= x1; wx++)
                {
                    int2 key = new int2(wx, wz);
                    float surfH = 0f, rm = 0f;
                    bool haveCol = false;

                    for (int wy = y0; wy <= y1; wy++)
                    {
                        float dx = wx - lp.x, dy = wy - lp.y, dz = wz - lp.z;
                        float dist = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (dist >= radius) continue;
                        float w = 1f - dist / radius;
                        w = w * w * (3f - 2f * w);
                        float delta = (add ? 1f : -1f) * strength * w;

                        if (!haveCol)
                        {
                            if (!colH.TryGetValue(key, out surfH))
                            {
                                surfH = LowPolyNoise.HeightAndRiver(wx, wz, noiseParams, out _, out rm);
                                colH[key] = surfH; colRm[key] = rm;
                            }
                            else rm = colRm[key];
                            haveCol = true;
                        }

                        if (!add)
                        {
                            float baseD = VoxelField.Density(new float3(wx, wy, wz), surfH, noiseParams, caveParams);
                            float before = baseD + GetEdit(wx, wy, wz);
                            if (before > 0f && before + delta <= 0f)
                            {
                                float moist = LowPolyNoise.Moisture(wx, wz, noiseParams);
                                int mat = VoxelField.MinedMaterial(new float3(wx, wy, wz), surfH, moist, rm, paletteParams, noiseParams, oreParams);
                                if (mat >= 0 && mat < mined.Length) mined[mat]++;
                            }
                        }
                        AddEdit(wx, wy, wz, delta, touched);
                    }
                }
            }

            foreach (var cc in touched)
                if (volActive.ContainsKey(cc)) volUrgent.Add(cc);

            if (OnMined != null)
                for (int i = 0; i < mined.Length; i++)
                    if (mined[i] > 0) OnMined(i, mined[i]);
        }

        /// <summary>Забыть все раскопки.</summary>
        public void ClearEdits()
        {
            edits.Clear();
            foreach (var kv in volActive) volUrgent.Add(kv.Key);
        }
    }
}
