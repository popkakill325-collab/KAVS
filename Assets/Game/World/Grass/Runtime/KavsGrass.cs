using System.Collections.Generic;
using KinematicCharacterController;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace KAVS.World
{
    /// <summary>
    /// GPU-инстансированная трава и цветы поверх Unity Terrain: пространственный ветер, локальный контакт игрока,
    /// покос с отрастанием. Добавляется к InfiniteTerrain автоматически.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InfiniteTerrain))]
    public sealed class KavsGrass : MonoBehaviour
    {
        [Header("Плотность и размер")]
        [Range(4f, 30f)] public float clumpsPerSquareMetre = 14f;
        [Range(0.1f, 1f)] public float bladeHeight = 0.36f;
        [Range(0.01f, 0.12f)] public float bladeWidth = 0.048f;
        [Range(0f, 1f)] public float flowerAmount = 0.6f;

        [Header("Цвет (множители к цвету земли)")]
        [ColorUsage(false, true)] public Color rootTint = Color.white;
        [ColorUsage(false, true)] public Color tipTint = new Color(1.28f, 1.34f, 1.0f);
        [ColorUsage(false, true)] public Color sunPatchTint = new Color(1.18f, 1.08f, 0.82f);

        [Header("Ветер")]
        [Range(0f, 1f)] public float windStrength = 0.45f;
        [Range(0.05f, 1f)] public float windNoiseScale = 0.25f;
        public Vector2 windNoiseRange = new Vector2(-0.45f, 1f);
        [Tooltip("Скорость смещения 3D шумового поля в мировых координатах за секунду.")]
        public Vector3 windScroll = new Vector3(0.75f, -0.1f, 0.25f);

        [Header("Контакт с игроком")]
        [Min(0.1f)] public float playerContactRadius = 0.8f;
        [Range(0f, 1f)] public float playerContactStrength = 0.9f;

        [Header("Покос")]
        [Min(1f)] public float regrowDelay = 90f;
        [Min(1f)] public float regrowDuration = 60f;
        [Tooltip("Только в редакторе и Development Build: клавиша G косит траву перед камерой.")]
        public bool debugMowKey = true;

        const int TilesPerChunk = 4;
        // A 75 m grass radius can intersect up to a 4x4 neighborhood of 64 m Terrain chunks.
        // Retain that full neighborhood so interleaved tile scheduling does not reread the same heightmaps.
        const int MaxCachedHeightmaps = 16;

        // Радиус (м) и доля плотности для пресетов графики 0..3.
        static readonly float[] PresetRadius = { 28f, 40f, 55f, 75f };
        static readonly float[] PresetDensity = { 0.5f, 0.7f, 1f, 1.15f };

        static readonly int2 Clean = new int2(int.MaxValue, -1);
        static readonly ProfilerMarker ClearMarker = new ProfilerMarker("KAVS.Grass.Clear");
        static readonly ProfilerMarker FindNextTileMarker = new ProfilerMarker("KAVS.Grass.FindNextTile");
        static readonly ProfilerMarker ScheduleMarker = new ProfilerMarker("KAVS.Grass.Schedule");
        static readonly ProfilerMarker ApplyMarker = new ProfilerMarker("KAVS.Grass.Apply");
        static readonly ProfilerMarker UnloadMarker = new ProfilerMarker("KAVS.Grass.Unload");
        static readonly ProfilerMarker ReleaseTileMarker = new ProfilerMarker("KAVS.Grass.ReleaseTile");
        static readonly ProfilerMarker ReadHeightmapMarker = new ProfilerMarker("KAVS.Grass.ReadTerrainHeightmap");
        static readonly ProfilerMarker CreateBufferMarker = new ProfilerMarker("KAVS.Grass.CreateBuffer");
        static readonly ProfilerMarker UploadBufferMarker = new ProfilerMarker("KAVS.Grass.UploadBufferData");
        static readonly ProfilerMarker ApplyPendingCutsMarker = new ProfilerMarker("KAVS.Grass.ApplyPendingCuts");

        sealed class Tile
        {
            // Keep the completed job lists as tile-owned storage; do not copy them into second persistent arrays.
            public NativeList<GrassInstance> blades, flowers;
            public GraphicsBuffer bladeBuffer, flowerBuffer;
            public MaterialPropertyBlock bladeBlock, flowerBlock;
            public Bounds bounds;
            // Диапазоны (от, до), изменённые покосом и ещё не отправленные на GPU.
            public int2 bladeDirty = Clean, flowerDirty = Clean;

            public void Dispose()
            {
                bladeBuffer?.Release();
                flowerBuffer?.Release();
                if (blades.IsCreated) blades.Dispose();
                if (flowers.IsCreated) flowers.Dispose();
            }
        }

        sealed class Pending
        {
            public int2 key;
            public JobHandle handle;
            public NativeList<GrassInstance> blades, flowers;
            public Bounds bounds;
            public int cutRevisionAtSchedule;
        }

        sealed class HeightmapCacheEntry
        {
            public TerrainData source;
            public Vector3 terrainPosition;
            public float[,] heights;
            public int lastUsed;
        }

        InfiniteTerrain terrain;
        Material material;
        Mesh nearMesh, farMesh, flowerMesh;
        readonly Dictionary<int2, Tile> tiles = new Dictionary<int2, Tile>();
        readonly Queue<Tile> pendingRelease = new Queue<Tile>();
        readonly Dictionary<int2, Pending> pending = new Dictionary<int2, Pending>();
        readonly List<int2> scratch = new List<int2>();
        readonly Dictionary<int2, HeightmapCacheEntry> heightmapCache = new Dictionary<int2, HeightmapCacheEntry>();
        int heightmapCacheClock;
        int cutRevision;
        readonly List<GrassCut> cuts = new List<GrassCut>(); // центры в XZ относительно позиции корня
        Transform contactTarget;
        KinematicCharacterMotor contactMotor;
        Vector4 grassContact; // xyz = точка контакта в мире, w = сила (0 вне устойчивого контакта)
        Vector3 windOffset;
        int worldVersion = -1, preset = -1;
        Matrix4x4 worldMatrix;

        void OnEnable()
        {
            terrain = GetComponent<InfiniteTerrain>();
            var shader = Resources.Load<Shader>("KAVSGrass");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogError("[KAVS Grass] Шейдер Resources/KAVSGrass не найден или не поддерживается.", this);
                enabled = false;
                return;
            }
            material = new Material(shader) { name = "KAVS Grass (Runtime)" };
            nearMesh = BuildBladeMesh(8, 4);
            farMesh = BuildBladeMesh(4, 3);
            flowerMesh = BuildFlowerMesh();
        }

        void OnDisable()
        {
            Clear();
            Destroy(material);
            Destroy(nearMesh);
            Destroy(farMesh);
            Destroy(flowerMesh);
        }

        void Clear()
        {
            using var sample = ClearMarker.Auto();
            foreach (Pending p in pending.Values)
            {
                try { p.handle.Complete(); }
                catch (System.Exception exception)
                {
                    Debug.LogError($"[KAVS Grass] Grass job failed while clearing tile {p.key.x},{p.key.y}.", this);
                    Debug.LogException(exception, this);
                }

                // Complete may throw for a failed job, but its output lists still need
                // releasing. Dispose each list independently so one cleanup failure
                // cannot leak the other allocation or prevent remaining tiles clearing.
                try { if (p.blades.IsCreated) p.blades.Dispose(); }
                catch (System.Exception exception) { Debug.LogException(exception, this); }
                try { if (p.flowers.IsCreated) p.flowers.Dispose(); }
                catch (System.Exception exception) { Debug.LogException(exception, this); }
            }
            pending.Clear();

            foreach (Tile t in tiles.Values)
            {
                try { t.Dispose(); }
                catch (System.Exception exception) { Debug.LogException(exception, this); }
            }
            tiles.Clear();

            // Scene/world teardown is not a streaming frame: release every queued tile here.
            while (pendingRelease.Count > 0)
            {
                try { pendingRelease.Dequeue().Dispose(); }
                catch (System.Exception exception) { Debug.LogException(exception, this); }
            }

            heightmapCache.Clear();
        }

        // Построением тайлов управляет планировщик InfiniteTerrain (PumpGrass), здесь только кадр.
        void LateUpdate()
        {
            if (terrain == null || !terrain.isActiveAndEnabled || !terrain.IsGrassSourceReady)
            {
                if (tiles.Count > 0 || pending.Count > 0 || pendingRelease.Count > 0 || heightmapCache.Count > 0) Clear();
                return;
            }

            SyncWorld();
            Camera cam = ViewCamera();
            if (cam == null)
            {
                PumpTileReleases();
                return;
            }

            float radius = PresetRadius[preset];
            Vector3 eye = cam.transform.position;

            Unload(eye, terrain.chunkSize / TilesPerChunk, radius);
            PumpTileReleases();
            UpdatePlayerContact();
            UpdateMaterial(radius);

            if (debugMowKey && Debug.isDebugBuild && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
            {
                Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                Vector3 point = eye + forward * 1.8f;
                point.y = terrain.SampleHeight(point.x, point.z);
                Cut(point, 1.5f);
            }

            FlushCuts();
            Draw(eye, radius);
        }

        /// <summary>Сбрасывает тайлы, если мир перестроен, сменён пресет или сдвинут сам Terrain.</summary>
        void SyncWorld()
        {
            int currentPreset = Mathf.Clamp(KavsGraphicsSettings.CurrentPreset, 0, PresetRadius.Length - 1);
            Matrix4x4 matrix = transform.localToWorldMatrix;
            if (terrain.WorldVersion == worldVersion && currentPreset == preset && matrix == worldMatrix) return;

            if (terrain.WorldVersion != worldVersion)
            {
                cuts.Clear();
                windOffset = Vector3.zero;
            }
            Clear();
            worldVersion = terrain.WorldVersion;
            preset = currentPreset;
            worldMatrix = matrix;
        }

        Camera ViewCamera()
        {
            // В меню мир смотрит камера превью, она же target.
            Camera cam = terrain.target != null ? terrain.target.GetComponent<Camera>() : null;
            return cam != null ? cam : Camera.main;
        }

        // ---------- покос ----------

        /// <summary>
        /// Косит траву и цветы в круге. Возвращает число скошенных взрослых кустиков —
        /// по нему удобно выдавать ресурс. Считается только построенная трава.
        /// </summary>
        public int Cut(Vector3 center, float radius)
        {
            float now = Time.time;
            float regrowTotal = regrowDelay + regrowDuration;
            cuts.RemoveAll(c => now - c.time > regrowTotal);
            float2 c2 = new float2(center.x, center.z);
            int revision = ++cutRevision;
            cuts.Add(new GrassCut { center = ToRootRelativeXZ(c2), radiusSq = radius * radius, time = now, revision = revision });

            int count = 0;
            float grown = regrowDelay + regrowDuration * 0.5f;
            foreach (Tile tile in tiles.Values)
            {
                Bounds b = tile.bounds;
                if (center.x + radius < b.min.x || center.x - radius > b.max.x ||
                    center.z + radius < b.min.z || center.z - radius > b.max.z)
                    continue;
                if (tile.blades.IsCreated)
                    count += CutArray(tile.blades.AsArray(), ref tile.bladeDirty, c2, radius * radius, now, grown);
                if (tile.flowers.IsCreated)
                    CutArray(tile.flowers.AsArray(), ref tile.flowerDirty, c2, radius * radius, now, grown);
            }
            return count;
        }

        float2 WorldOffset => new float2(transform.position.x, transform.position.z);

        // Покос хранится относительно только XZ-позиции корня; Y не участвует в радиусе.
        float2 ToRootRelativeXZ(float2 worldXZ) => worldXZ - WorldOffset;
        float2 ToWorldXZ(float2 rootRelativeXZ) => rootRelativeXZ + WorldOffset;

        /// <summary>Меняет только CPU-копию и расширяет грязный диапазон; на GPU уходит в FlushCuts.</summary>
        static int CutArray(NativeArray<GrassInstance> data, ref int2 dirty, float2 center,
            float radiusSq, float now, float grown)
        {
            if (!data.IsCreated) return 0;
            int count = 0;
            for (int i = 0; i < data.Length; i++)
            {
                GrassInstance g = data[i];
                if (math.distancesq(g.position.xz, center) > radiusSq) continue;
                if (now - g.cutTime > grown) count++;
                g.cutTime = now;
                data[i] = g;
                dirty = new int2(math.min(dirty.x, i), math.max(dirty.y, i));
            }
            return count;
        }

        /// <summary>Не больше одной загрузки на буфер за кадр, сколько бы раз ни вызывали Cut.</summary>
        void FlushCuts()
        {
            foreach (Tile tile in tiles.Values)
            {
                if (tile.blades.IsCreated)
                    Flush(tile.blades.AsArray(), tile.bladeBuffer, ref tile.bladeDirty);
                if (tile.flowers.IsCreated)
                    Flush(tile.flowers.AsArray(), tile.flowerBuffer, ref tile.flowerDirty);
            }
        }

        static void Flush(NativeArray<GrassInstance> data, GraphicsBuffer buffer, ref int2 dirty)
        {
            if (dirty.y < dirty.x) return;
            buffer.SetData(data, dirty.x, dirty.x, dirty.y - dirty.x + 1);
            dirty = Clean;
        }

        // ---------- стриминг тайлов (вызывается из InfiniteTerrain.PumpGrass) ----------

        internal int PendingJobCount => pending.Count;

        /// <summary>Ставит job для ближайшего недостающего тайла. false - ставить нечего или занято.</summary>
        internal bool TryScheduleNext(int maxPendingJobs)
        {
            using var sample = FindNextTileMarker.Auto();
            SyncWorld();
            Camera cam = ViewCamera();
            if (cam == null || pending.Count >= Mathf.Max(1, maxPendingJobs)) return false;

            float tileSize = terrain.chunkSize / TilesPerChunk;
            float radius = PresetRadius[preset];
            Vector3 eye = cam.transform.position;
            Vector3 localEye = transform.InverseTransformPoint(eye);
            int2 center = (int2)math.floor(new float2(localEye.x, localEye.z) / tileSize);
            int reach = Mathf.CeilToInt(radius / tileSize);

            // Кольцами от камеры: ближняя трава появляется первой.
            for (int ring = 0; ring <= reach; ring++)
                for (int dz = -ring; dz <= ring; dz++)
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;
                        int2 key = center + new int2(dx, dz);
                        if (tiles.ContainsKey(key) || pending.ContainsKey(key)) continue;
                        if (!TryGetTile(key, tileSize, out TerrainData data, out Vector3 terrainPosition)) continue;
                        if (NearestDistance(key, tileSize, terrainPosition, eye) > radius) continue;
                        Schedule(key, tileSize, data, terrainPosition);
                        return true;
                    }
            return false;
        }

        bool TryGetTile(int2 key, float tileSize, out TerrainData data, out Vector3 terrainPosition)
        {
            int2 chunk = (int2)math.floor((float2)key / TilesPerChunk);
            data = terrain.GetGrassTerrainData(chunk, out terrainPosition);
            return data != null;
        }

        bool IsTileRetained(int2 key, float tileSize, float radius, Vector3 eye)
        {
            if (!TryGetTile(key, tileSize, out _, out Vector3 terrainPosition))
                return false;

            return NearestDistance(key, tileSize, terrainPosition, eye) <= radius + tileSize;
        }

        float[,] GetChunkHeightmap(int2 chunkKey, TerrainData data, Vector3 terrainPosition)
        {
            if (heightmapCache.TryGetValue(chunkKey, out HeightmapCacheEntry cached) &&
                object.ReferenceEquals(cached.source, data) &&
                (cached.terrainPosition - terrainPosition).sqrMagnitude <= 0.0001f)
            {
                cached.lastUsed = ++heightmapCacheClock;
                return cached.heights;
            }

            int resolution = data.heightmapResolution;
            float[,] heights;
            using (ReadHeightmapMarker.Auto())
                heights = data.GetHeights(0, 0, resolution, resolution);
            heightmapCache[chunkKey] = new HeightmapCacheEntry
            {
                source = data,
                terrainPosition = terrainPosition,
                heights = heights,
                lastUsed = ++heightmapCacheClock
            };

            if (heightmapCache.Count > MaxCachedHeightmaps)
            {
                int2 oldestKey = default;
                int oldestUse = int.MaxValue;
                foreach (var pair in heightmapCache)
                {
                    if (pair.Key.Equals(chunkKey) || pair.Value.lastUsed >= oldestUse) continue;
                    oldestKey = pair.Key;
                    oldestUse = pair.Value.lastUsed;
                }
                if (oldestUse != int.MaxValue) heightmapCache.Remove(oldestKey);
            }
            return heights;
        }

        void Schedule(int2 key, float tileSize, TerrainData data, Vector3 terrainPosition)
        {
            using var sample = ScheduleMarker.Auto();
            int samples = (data.heightmapResolution - 1) / TilesPerChunk + 1;
            int2 chunkKey = (int2)math.floor((float2)key / TilesPerChunk);
            int2 local = key - chunkKey * TilesPerChunk;
            float[,] managed = GetChunkHeightmap(chunkKey, data, terrainPosition);
            int startX = local.x * (samples - 1);
            int startZ = local.y * (samples - 1);

            NativeArray<float> heights = default;
            NativeArray<GrassCut> nativeCuts = default;
            Pending item = null;
            JobHandle handle = default;
            bool jobScheduled = false;
            try
            {
                heights = new NativeArray<float>(samples * samples, Allocator.Persistent);
                float min = 1f, max = 0f;
                for (int z = 0; z < samples; z++)
                    for (int x = 0; x < samples; x++)
                    {
                        float h = managed[startZ + z, startX + x];
                        heights[z * samples + x] = h;
                        min = Mathf.Min(min, h);
                        max = Mathf.Max(max, h);
                    }

                terrain.GetGrassParams(out NoiseParams noiseP, out PaletteParams pal, out float minHeight, out float range);
                nativeCuts = new NativeArray<GrassCut>(cuts.Count, Allocator.Persistent);
                for (int i = 0; i < cuts.Count; i++) nativeCuts[i] = ToWorld(cuts[i]);

                float area = tileSize * tileSize;
                int bladeCandidates = Mathf.RoundToInt(area * clumpsPerSquareMetre * PresetDensity[preset]);
                int flowerCandidates = Mathf.Max(0, Mathf.RoundToInt(area * 1.2f * flowerAmount));
                item = new Pending
                {
                    key = key,
                    cutRevisionAtSchedule = cutRevision,
                    blades = new NativeList<GrassInstance>(bladeCandidates, Allocator.Persistent)
                };
                // The job may emit up to flowerCandidates entries. Pre-size the persistent list
                // instead of forcing NativeList to reallocate from inside the scheduled job.
                item.flowers = new NativeList<GrassInstance>(flowerCandidates, Allocator.Persistent);

                // Unity Terrain ignores parent rotation and scale; use its actual world position.
                float x0 = terrainPosition.x + local.x * tileSize;
                float z0 = terrainPosition.z + local.y * tileSize;
                float low = terrainPosition.y + min * range;
                float high = terrainPosition.y + max * range + 1.5f;
                item.bounds = new Bounds(
                    new Vector3(x0 + tileSize * 0.5f, (low + high) * 0.5f, z0 + tileSize * 0.5f),
                    new Vector3(tileSize + 1.5f, high - low, tileSize + 1.5f));

                handle = new BuildGrassTileJob
                {
                    heights = heights,
                    cuts = nativeCuts,
                    samples = samples,
                    sampleStep = tileSize / (samples - 1),
                    tileOrigin = new float2(key.x, key.y) * tileSize,
                    tileSize = tileSize,
                    worldOrigin = new float3(x0, terrainPosition.y - minHeight, z0),
                    minHeight = minHeight,
                    heightRange = range,
                    noiseP = noiseP,
                    pal = pal,
                    bladeCandidates = bladeCandidates,
                    flowerCandidates = flowerCandidates,
                    seed = math.hash(new int3(key, terrain.seed)) | 1u,
                    blades = item.blades,
                    flowers = item.flowers
                }.Schedule();
                jobScheduled = true;
                item.handle = handle;
                pending.Add(key, item);
            }
            catch
            {
                try
                {
                    if (jobScheduled)
                        handle.Complete(); // DeallocateOnJobCompletion owns heights and nativeCuts.
                }
                finally
                {
                    if (!jobScheduled)
                    {
                        if (heights.IsCreated) heights.Dispose();
                        if (nativeCuts.IsCreated) nativeCuts.Dispose();
                    }

                    if (item != null)
                    {
                        if (item.blades.IsCreated) item.blades.Dispose();
                        if (item.flowers.IsCreated) item.flowers.Dispose();
                    }
                }
                throw;
            }
        }

        GrassCut ToWorld(GrassCut cut)
        {
            cut.center = ToWorldXZ(cut.center);
            return cut;
        }

        /// <summary>Загружает на GPU один готовый тайл. false - готовых нет.</summary>
        internal bool TryApplyNext()
        {
            SyncWorld();
            Pending ready = null;
            foreach (Pending p in pending.Values)
                if (p.handle.IsCompleted) { ready = p; break; }
            if (ready == null) return false;

            using var sample = ApplyMarker.Auto();
            pending.Remove(ready.key);
            Tile tile = null;
            try
            {
                ready.handle.Complete();

                // A job can finish after the player has moved out of its retention area or
                // the source Terrain chunk has been recycled. Drop stale results before
                // creating/uploading any GPU buffer.
                Camera cam = ViewCamera();
                float tileSize = terrain.chunkSize / TilesPerChunk;
                float radius = PresetRadius[preset];
                if (cam == null || !IsTileRetained(ready.key, tileSize, radius, cam.transform.position))
                    return true;

                tile = new Tile { bounds = ready.bounds };

                // Transfer NativeList ownership from the completed job to the resident tile.
                // This avoids allocating and copying a second persistent array on the main thread.
                if (ready.blades.IsCreated && ready.blades.Length > 0)
                {
                    tile.blades = ready.blades;
                    ready.blades = default;
                    Upload(tile.blades, ready.cutRevisionAtSchedule, out tile.bladeBuffer, out tile.bladeBlock);
                }
                else if (ready.blades.IsCreated)
                {
                    NativeList<GrassInstance> emptyBlades = ready.blades;
                    ready.blades = default;
                    emptyBlades.Dispose();
                }

                if (ready.flowers.IsCreated && ready.flowers.Length > 0)
                {
                    tile.flowers = ready.flowers;
                    ready.flowers = default;
                    Upload(tile.flowers, ready.cutRevisionAtSchedule, out tile.flowerBuffer, out tile.flowerBlock);
                }
                else if (ready.flowers.IsCreated)
                {
                    NativeList<GrassInstance> emptyFlowers = ready.flowers;
                    ready.flowers = default;
                    emptyFlowers.Dispose();
                }
                tiles[ready.key] = tile;
            }
            catch
            {
                tile?.Dispose();
                throw;
            }
            finally
            {
                if (ready.blades.IsCreated) ready.blades.Dispose();
                if (ready.flowers.IsCreated) ready.flowers.Dispose();
            }
            return true;
        }

        void Upload(NativeList<GrassInstance> source, int cutRevisionAtSchedule, out GraphicsBuffer buffer, out MaterialPropertyBlock block)
        {
            buffer = null;
            block = null;
            if (source.Length == 0) return;
            NativeArray<GrassInstance> data = source.AsArray();

            // Покос мог случиться, пока тайл строился: учитываем до единственной загрузки.
            if (cutRevision > cutRevisionAtSchedule && cuts.Count > 0)
            {
                // Cuts are appended with increasing revisions; RemoveAll preserves that order.
                // Binary-search the first cut missing from this job's snapshot.
                int low = 0;
                int high = cuts.Count;
                while (low < high)
                {
                    int middle = low + (high - low) / 2;
                    if (cuts[middle].revision <= cutRevisionAtSchedule)
                        low = middle + 1;
                    else
                        high = middle;
                }

                if (low < cuts.Count)
                {
                    int2 unused = Clean;
                    using (ApplyPendingCutsMarker.Auto())
                    for (int i = low; i < cuts.Count; i++)
                    {
                        GrassCut worldCut = ToWorld(cuts[i]);
                        CutArray(data, ref unused, worldCut.center, worldCut.radiusSq, worldCut.time, float.MaxValue);
                    }
                }
            }

            using (CreateBufferMarker.Auto())
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, source.Length, GrassInstance.Stride);
            using (UploadBufferMarker.Auto())
                buffer.SetData(data);
            block = new MaterialPropertyBlock();
            block.SetBuffer("_Grass", buffer);
        }

        void Unload(Vector3 eye, float tileSize, float radius)
        {
            using var unloadSample = UnloadMarker.Auto();
            scratch.Clear();
            foreach (int2 key in tiles.Keys)
                if (!IsTileRetained(key, tileSize, radius, eye))
                    scratch.Add(key);
            foreach (int2 key in scratch)
            {
                if (!tiles.TryGetValue(key, out Tile tile))
                    continue;

                // Remove stale geometry from the draw list immediately, but defer GPU/CPU
                // resource release so a chunk transition cannot destroy many buffers at once.
                tiles.Remove(key);
                pendingRelease.Enqueue(tile);
            }
        }

        void PumpTileReleases()
        {
            // One resident tile per frame bounds the number of GPU buffer releases and
            // persistent NativeList disposals performed by grass streaming.
            if (pendingRelease.Count == 0)
                return;

            using var sample = ReleaseTileMarker.Auto();
            Tile tile = pendingRelease.Dequeue();
            try
            {
                tile.Dispose();
            }
            catch (System.Exception exception)
            {
                Debug.LogError("[KAVS Grass] Failed to release a streamed grass tile.", this);
                Debug.LogException(exception, this);
            }
        }

        static float NearestDistance(int2 key, float tileSize, Vector3 terrainPosition, Vector3 eye)
        {
            int2 local = key - (int2)math.floor((float2)key / TilesPerChunk) * TilesPerChunk;
            float2 min = new float2(terrainPosition.x, terrainPosition.z) + (float2)local * tileSize;
            float2 point = new float2(eye.x, eye.z);
            return math.distance(point, math.clamp(point, min, min + tileSize));
        }

        // ---------- отрисовка ----------

        void Draw(Vector3 eye, float radius)
        {
            var parameters = new RenderParams(material)
            {
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                lightProbeUsage = LightProbeUsage.BlendProbes // иначе нет ambient-света
            };

            foreach (Tile tile in tiles.Values)
            {
                float2 e = new float2(eye.x, eye.z);
                float2 min = new float2(tile.bounds.min.x, tile.bounds.min.z);
                float2 max = new float2(tile.bounds.max.x, tile.bounds.max.z);
                float distance = math.distance(e, math.clamp(e, min, max));
                if (distance > radius) continue;

                parameters.worldBounds = tile.bounds;
                if (tile.blades.IsCreated && tile.bladeBuffer != null)
                {
                    // Та же формула, что keepAt() в шейдере, поэтому прореживание без скачков.
                    float keep = math.lerp(1f, 0.3f, math.smoothstep(16f, 48f, distance));
                    int count = Mathf.Min(tile.blades.Length, Mathf.CeilToInt(tile.blades.Length * (keep + 0.03f)));
                    parameters.matProps = tile.bladeBlock;
                    Graphics.RenderMeshPrimitives(parameters, distance < 23f ? nearMesh : farMesh, 0, count);
                }
                if (tile.flowers.IsCreated && tile.flowerBuffer != null)
                {
                    parameters.matProps = tile.flowerBlock;
                    Graphics.RenderMeshPrimitives(parameters, flowerMesh, 0, tile.flowers.Length);
                }
            }
        }

        void UpdatePlayerContact()
        {
            Transform target = terrain != null ? terrain.target : null;
            if (target != contactTarget)
            {
                contactTarget = target;
                contactMotor = target != null
                    ? target.GetComponentInParent<KinematicCharacterMotor>()
                    : null;
            }

            // No history: jump, fall, disabled motor or missing target removes contact this frame.
            grassContact = Vector4.zero;
            if (target == null || contactMotor == null || !contactMotor.enabled ||
                contactMotor.Capsule == null || !contactMotor.GroundingStatus.IsStableOnGround)
                return;

            Vector3 position = target.position;
            position.y = terrain.SampleHeight(position.x, position.z) + 0.05f;
            grassContact = new Vector4(position.x, position.y, position.z,
                Mathf.Clamp01(playerContactStrength));
        }

        static float SafeGroundMip(Texture texture)
        {
            return texture != null ? Mathf.Clamp(16f, 0f, texture.mipmapCount - 1) : 0f;
        }

        void UpdateMaterial(float radius)
        {
            Vector2 wind = terrain.WindDirection;
            Vector3 windDirection = new Vector3(wind.x, -0.1f, wind.y);
            windDirection = windDirection.sqrMagnitude > 1e-4f
                ? windDirection.normalized
                : Vector3.forward;

            windOffset += windScroll * Time.deltaTime;
            material.SetVector("_GrassWindVectorA",
                new Vector4(windDirection.x, windDirection.y, windDirection.z, windNoiseRange.x));
            material.SetVector("_GrassWindVectorB",
                new Vector4(windOffset.x, windOffset.y, windOffset.z, windNoiseRange.y));
            material.SetFloat("_GrassWindScale", windNoiseScale);
            material.SetFloat("_GrassWindStrength", windStrength);
            material.SetVector("_Shape", new Vector4(bladeHeight, bladeWidth, radius, 0f));
            material.SetVector("_Regrow", new Vector4(regrowDelay, regrowDuration, 0f, 0f));
            material.SetVector("_GrassContact", grassContact);
            material.SetFloat("_GrassContactRadius", Mathf.Max(0.1f, playerContactRadius));
            // Это множители в линейном пространстве, поэтому SetVector без конвертации.
            material.SetVector("_RootTint", rootTint);
            material.SetVector("_TipTint", tipTint);
            material.SetVector("_SunTint", sunPatchTint);
            Texture grass = terrain.GetGrassLayerTexture(TerrainColor.LayerGrass);
            material.SetTexture("_GroundMap", grass);
            material.SetFloat("_GroundMip", SafeGroundMip(grass));
        }

        // ---------- меши ----------

        // vertex: x = сторона (-1..1), y = доля высоты. uv0: xy = корень в кустике (м), z = поворот, w = высота.
        // uv1: x = наклон, y = номер травинки, z = часть (0 лист/стебель, 1 лепесток, 2 сердцевина).
        // Asymmetric, hand-spaced root layout. The first four roots are shared by both LODs,
        // while the extra four near blades fill the gaps instead of forming another regular ring.
        static readonly float2[] BladeRootLayout =
        {
            new float2(-0.092f, -0.052f),
            new float2( 0.008f, -0.124f),
            new float2( 0.105f, -0.012f),
            new float2(-0.030f,  0.038f),
            new float2(-0.125f,  0.055f),
            new float2( 0.055f,  0.118f),
            new float2( 0.133f, -0.067f),
            new float2(-0.060f, -0.125f)
        };

        static Mesh BuildBladeMesh(int bladesPerClump, int segments)
        {
            var v = new List<Vector3>();
            var a = new List<Vector4>();
            var b = new List<Vector4>();
            var indices = new List<int>();
            var random = new Unity.Mathematics.Random(20261223u);
            int bladeCount = Mathf.Min(bladesPerClump, BladeRootLayout.Length);

            // Re-seeded generation keeps the first four blade shapes identical between near and far LODs.
            for (int i = 0; i < bladeCount; i++)
            {
                float2 offset = BladeRootLayout[i];
                float outwardAngle = math.atan2(offset.y, offset.x);
                float yaw = outwardAngle + random.NextFloat(-0.78f, 0.78f);
                float height = random.NextFloat(0.78f, 1.22f);
                float width = random.NextFloat(0.84f, 1.18f);
                float lean = random.NextFloat(0.14f, 0.48f);

                var root = new Vector4(offset.x, offset.y, yaw, height);
                var extra = new Vector4(lean, i, 0f, width);
                AddStrip(v, a, b, indices, root, extra, segments, 1f, true);
            }

            return MakeMesh("KAVS Grass Clump", v, a, b, indices);
        }

        static void AddStrip(List<Vector3> v, List<Vector4> a, List<Vector4> b, List<int> indices,
            Vector4 root, Vector4 extra, int segments, float widthScale, bool organicBladeProfile = false)
        {
            int first = v.Count;
            for (int s = 0; s < segments; s++)
            {
                float t = s / (float)segments;
                // Grass blades have a subtly fuller middle and shoulders, tapering into a narrow root.
                // Flower stems keep their original straight profile.
                float profile = organicBladeProfile
                    ? 0.72f + 0.28f * math.pow(math.saturate(math.sin(t * math.PI)), 0.72f)
                    : 1f;
                float halfWidth = widthScale * profile;
                v.Add(new Vector3(-halfWidth, t, 0f)); a.Add(root); b.Add(extra);
                v.Add(new Vector3(halfWidth, t, 0f)); a.Add(root); b.Add(extra);
            }
            v.Add(new Vector3(0f, 1f, 0f)); a.Add(root); b.Add(extra);

            for (int s = 0; s < segments - 1; s++)
            {
                int k = first + s * 2;
                indices.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
            }
            int last = first + (segments - 1) * 2;
            indices.AddRange(new[] { last, first + segments * 2, last + 1 });
        }

        static Mesh BuildFlowerMesh()
        {
            var v = new List<Vector3>();
            var a = new List<Vector4>();
            var b = new List<Vector4>();
            var indices = new List<int>();
            var root = new Vector4(0f, 0f, 0f, 1f);
            AddStrip(v, a, b, indices, root, new Vector4(0.12f, 0f, 0f, 0f), 3, 0.3f);

            // Головка: 6 лепестков и шестиугольная сердцевина; координаты в долях радиуса.
            var petal = new Vector4(0.12f, 0f, 1f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float c = i * Mathf.PI / 3f;
                int k = v.Count;
                Add(Vector3.zero, petal);
                Add(new Vector3(Mathf.Cos(c - 0.48f) * 0.75f, 0.14f, Mathf.Sin(c - 0.48f) * 0.75f), petal);
                Add(new Vector3(Mathf.Cos(c), 0.22f, Mathf.Sin(c)), petal);
                Add(new Vector3(Mathf.Cos(c + 0.48f) * 0.75f, 0.14f, Mathf.Sin(c + 0.48f) * 0.75f), petal);
                indices.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var heart = new Vector4(0.12f, 0f, 2f, 0f);
            int center = v.Count;
            Add(new Vector3(0f, 0.2f, 0f), heart);
            for (int i = 0; i < 6; i++)
            {
                float c = i * Mathf.PI / 3f;
                Add(new Vector3(Mathf.Cos(c) * 0.3f, 0.09f, Mathf.Sin(c) * 0.3f), heart);
            }
            for (int i = 0; i < 6; i++)
                indices.AddRange(new[] { center, center + 1 + i, center + 1 + (i + 1) % 6 });
            return MakeMesh("KAVS Flower", v, a, b, indices);

            void Add(Vector3 position, Vector4 extra) { v.Add(position); a.Add(root); b.Add(extra); }
        }

        static Mesh MakeMesh(string name, List<Vector3> v, List<Vector4> a, List<Vector4> b, List<int> indices)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetUVs(0, a);
            mesh.SetUVs(1, b);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return mesh;
        }
    }
}
