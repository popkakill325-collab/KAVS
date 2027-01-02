using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;
using UnityEngine.Serialization;
using KAVS.World.Trees;
using KAVS.World.Trees.Chopping;

namespace KAVS.World
{
    /// <summary>
    /// Потоковая поверхность мира на Unity Terrain, окружение и независимая поверхность моря.
    /// Все высоты берутся из единого WorldField.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InfiniteTerrain : MonoBehaviour, ITreeKitRuntimeSource
    {
        [Header("Следить за")]
        public Transform target;
        // Set only by the development free-flight controller. The visual target can move
        // independently while this anchor keeps the player's physical terrain resident.
        [NonSerialized] internal Transform collisionAnchor;
        [Tooltip("Если цель стартует под землёй — поднять её над рельефом")]
        public bool liftTargetAboveGround = true;

        [Header("Чанки и детализация")]
        [Tooltip("Размер родительского чанка рельефа.")]
        [Min(64f)] public float chunkSize = 64f;

        [Header("Материалы Terrain (URP)")]
        public Material terrainGrassMaterial;
        public Material terrainSoilMaterial;
        public Material terrainLimestoneMaterial;
        public Material terrainSandMaterial;
        public Material terrainSnowMaterial;

        [Header("Terrain Mask Packing")]
        [Tooltip("Shader used once at world setup to pack each material's Metallic, AO, Height and Smoothness maps for Unity Terrain.")]
        public Shader terrainMaskPackShader;
        [Tooltip("URP Terrain Lit shader with world-space triplanar projection for the limestone/cliff layer.")]
        public Shader terrainLitShader;

        [Header("Unity Terrain")]
        [Tooltip("Экранная ошибка ближнего Terrain в пикселях. Дальняя детализация плавно снижается по радиусу стриминга.")]
        [Range(1f, 50f)] public float terrainHeightmapPixelError = 4f;
        [Tooltip("Ограничивает максимальную детализацию рендера Terrain. 1 = до четверти максимума треугольников; коллайдер и исходная высотная карта не меняются.")]
        [Range(0, 1)] public int terrainHeightmapMaximumLOD = 0;
        [Tooltip("Радиус видимой поверхности в чанках по 64 м.")]
        [Range(2, 24)] public int viewRadius = 10;
        [Tooltip("Верхний предел радиуса видимой поверхности Terrain.")]
        [Range(2, 24)] public int terrainViewRadiusLimit = 10;
        [Tooltip("Скрытые чанки, которые заранее генерируются за границей видимой зоны. Один чанк убирает появление рельефа при входе в следующий сектор.")]
        [Range(0, 2)] public int terrainPreloadMargin = 1;
        [Range(0, 4)] public int unloadMargin = 2;
        [Range(1, 16)] public int maxJobsInFlight = 8;
        [Tooltip("Общий лимит Jobs для поверхности и объектов.")]
        [Range(1, 24)] public int maxTotalJobsInFlight = 12;
        [FormerlySerializedAs("maxMeshesPerFrame")]
        [Tooltip("Сколько готовых результатов каждая подсистема может применить за кадр.")]
        [Range(1, 8)] public int maxApplicationsPerSystemPerFrame = 3;
        [Tooltip("Сколько Terrain heightmap LOD синхронизировать за кадр после генерации.")]
        [Range(1, 4)] public int maxTerrainHeightmapSyncsPerFrame = 1;
        [FormerlySerializedAs("maxMeshApplicationsPerFrame")]
        [Tooltip("Общий лимит применения готовых результатов Terrain и объектов за кадр.")]
        [Range(1, 24)] public int maxTotalApplicationsPerFrame = 8;
        [Tooltip("Общее время планирования/применения Terrain и props, включая SyncHeightmap. Один вызов Unity API прервать нельзя.")]
        [Range(0.25f, 4f)] public float mainThreadWorkBudgetMilliseconds = 1.5f;
        public bool hideChunksInHierarchy = true;

        [Header("Физика")]
        public bool colliders = true;
        [Range(0, 6)] public int colliderRadius = 2;

        [Header("Форма")]
        public int seed = 1337;
        public TerrainNoise shape = new TerrainNoise();

        [Header("Деревья и кусты")]
        public bool trees = true;
        [Tooltip("Дальность деревьев и камней в чанках")]
        [Range(0, 12)] public int treeRadius = 6;
        [Tooltip("Желаемый шаг размещения. При превышении бюджета 16-битного меша сетка автоматически ограничивается до 13×13 ячеек на чанк.")]
        [Range(3f, 14f)] public float treeSpacing = 5.5f;
        [Range(0f, 1f)] public float treeDensity = 0.8f;
        [Tooltip("Сила покачивания на ветру")]
        [Range(0f, 1.5f)] public float treeSway = 0.35f;

        [Header("Камни и валуны")]
        public bool rocks = true;
        [Range(0f, 1f)] public float rockDensity = 0.6f;

        [Header("Внешний вид")]
        public TerrainPalette palette = new TerrainPalette();
        [FormerlySerializedAs("shader")] public Shader propsShader;
        [Tooltip("Материал низкого подлеска и камней. Основные деревья используют собственные материалы из KAVS Tree Kit.")]
        [FormerlySerializedAs("terrainMaterial")] public Material propsMaterial;
        [Tooltip("Материал океана для ПК. Если не назначен, загружается KAVS_Water_Desktop из Resources.")]
        public Material desktopWaterMaterial;
        public bool castShadows = true;

        [Header("Туман")]
        public bool setupFog = true;
        public Color fogColor = new Color(0.72f, 0.84f, 0.95f);
        public bool tintCameraBackground = true;

        internal sealed class Chunk
        {
            public int2 coord;
            public int version;
            public bool hasProps;
            public bool hasIndividualTrees;
            public GameObject go;
            public GameObject propGO;
            public Mesh propMesh;
            public KAVSTreeChunk treeChunk;
            public GameObject terrainGO;
            public Terrain terrain;
            public TerrainCollider terrainCollider;
            public TerrainData terrainData;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            public double terrainStagingStartedAt;
#endif
        }
        sealed class TerrainJobBuffers
        {
            public int alphamapResolution;
            public NativeArray<float> heights;
            public NativeArray<float4> alpha0, alpha1;

            public void Dispose()
            {
                using var disposeSample = DisposeTerrainJobBuffersMarker.Auto();
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                TerrainBufferDisposeCountCounter.Value++;
#endif
                if (heights.IsCreated) heights.Dispose();
                if (alpha0.IsCreated) alpha0.Dispose();
                if (alpha1.IsCreated) alpha1.Dispose();
            }
        }

        enum PendingJobState
        {
            Scheduled,
            PendingCompletionCleanup
        }

        sealed class PendingJob
        {
            public int2 coord;
            public JobHandle handle;
            public TerrainJobBuffers buffers;
            public PendingJobState state;
            public int completionRecoveryAttempts;
            public bool retryAfterCleanup;
            public bool disposeAfterCleanup;
            public bool completionRecoveryExhaustedLogged;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            public double scheduledAt;
#endif
        }
        sealed class PendingTerrainApply
        {
            public int2 coord;
            public Chunk chunk;
            public TerrainJobBuffers buffers;
            public int nextRow;
        }
        sealed class PendingProps
        {
            public int2 coord;
            public int version;
            public bool individualTrees;
            public int felledTreeVersion;
            public JobHandle handle;
            public PropBuffers buffers;
            public PendingJobState state;
            public int completionRecoveryAttempts;
            public bool retryAfterCleanup;
            public bool disposeAfterCleanup;
            public bool completionRecoveryExhaustedLogged;
        }

        readonly TerrainChunkRegistry chunkRegistry = new TerrainChunkRegistry();
        readonly List<PendingJob> pending = new List<PendingJob>();
        readonly HashSet<int2> pendingSet = new HashSet<int2>();
        // Alphamaps are uploaded in bounded row batches so TerrainData never receives a full
        // 128x128x8 control map in one streaming frame.
        readonly List<PendingTerrainApply> terrainAlphamapApplyQueue = new List<PendingTerrainApply>();
        readonly HashSet<int2> terrainAlphamapApplySet = new HashSet<int2>();
        int terrainAlphamapApplyHead;
        // Heightmaps are populated immediately, but their expensive LOD synchronization is spread over frames.
        readonly List<Chunk> terrainHeightmapSyncQueue = new List<Chunk>();
        readonly HashSet<int2> terrainHeightmapSyncSet = new HashSet<int2>();
        int terrainHeightmapSyncHead;
        readonly Stack<TerrainJobBuffers> terrainBufferPool = new Stack<TerrainJobBuffers>();
        readonly List<int2> ringOffsets = new List<int2>();
        readonly List<int2> queue = new List<int2>();
        readonly List<int2> tmpKeys = new List<int2>();
        int refreshRingOffsetCursor;
        int refreshRecycleCursor;
        bool refreshInProgress;
        bool refreshActiveScanStarted;
        bool refreshActiveScanCompleted;
        // Neighbor links are refreshed once per affected tile at the end of the frame.
        readonly List<int2> terrainNeighborRefreshQueue = new List<int2>();
        readonly HashSet<int2> terrainNeighborRefreshSet = new HashSet<int2>();
        int terrainNeighborRefreshHead;
        // Per-tile pixel-error changes are queued instead of updating every resident
        // Terrain synchronously when the player crosses a chunk boundary.
        readonly List<int2> terrainLodRefreshQueue = new List<int2>();
        readonly HashSet<int2> terrainLodRefreshSet = new HashSet<int2>();
        int terrainLodRefreshHead;
        int queueHead;
        bool jobsScheduledThisFrame;
        int applicationsThisFrame;
        KavsGrass grass;
        float nextGrassRetryTime;
        int pumpRotation;
        int jobBudgetRotation;
        float nextScheduleRetryTime;
        float nextPropsApplyRetryTime;
        double mainThreadWorkStartTime;

        readonly List<PendingProps> propPending = new List<PendingProps>();
        readonly HashSet<int2> propPendingSet = new HashSet<int2>();
        readonly List<PropBuffers> propBufferPool = new List<PropBuffers>();
        readonly List<int2> propQueue = new List<int2>();
        int propQueueHead;

        readonly Queue<KAVSTreeChunk> treeSpawnQueue = new Queue<KAVSTreeChunk>();
        readonly HashSet<KAVSTreeChunk> treeSpawnQueued = new HashSet<KAVSTreeChunk>();
        readonly HashSet<ulong> felledTreeIds = new HashSet<ulong>();
        readonly List<ulong> felledTreeIdsSorted = new List<ulong>();
        int felledTreeVersion;
        Action<string> onTreeFelledSaved;
        TreeKit runtimeTreeKit;

        /// <summary>The exact TreeKit captured by Setup for this running world.</summary>
        public TreeKit RuntimeTreeKit => runtimeTreeKit;
        public bool RuntimeTreesEnabled => trees;

        public int RuntimeTreeChunkCount
        {
            get
            {
                int count = 0;
                foreach (Chunk chunk in chunkRegistry.Values)
                    if (chunk != null && chunk.go != null && chunk.go.activeInHierarchy &&
                        chunk.treeChunk != null &&
                        (chunk.treeChunk.RuntimeTreeCount > 0 || chunk.treeChunk.PendingTreeCount > 0))
                        count++;
                return count;
            }
        }

        public int RuntimeTreeInstanceCount
        {
            get
            {
                int count = 0;
                foreach (Chunk chunk in chunkRegistry.Values)
                    if (chunk != null && chunk.go != null && chunk.go.activeInHierarchy && chunk.treeChunk != null)
                        count += chunk.treeChunk.RuntimeTreeCount;
                return count;
            }
        }

        public int RuntimePendingTreeCount
        {
            get
            {
                int count = 0;
                foreach (Chunk chunk in chunkRegistry.Values)
                    if (chunk != null && chunk.go != null && chunk.go.activeInHierarchy && chunk.treeChunk != null)
                        count += chunk.treeChunk.PendingTreeCount;
                return count;
            }
        }

        const int UnityTerrainHeightmapResolution = 65;
        const int UnityTerrainAlphamapResolution = 128;
        const int TerrainAlphamapRowsPerBatch = 32;
        const int JobCompletionRecoveryAttemptLimit = 3;
        const int MaxRefreshOffsetsPerFrame = 64;
        const int MaxTreeSpawnsPerFrame = 24;
        // Chunk residency is separate from visual ownership. Keep a 10 m hysteresis band
        // around the mesh/impostor handoff so one chunk cannot rebuild repeatedly at the edge.
        const double RefreshWorkBudgetMilliseconds = 0.45;

        static int GetTerrainAlphamapResolution() => UnityTerrainAlphamapResolution;

        /// <summary>Target source texel density for terrain albedo and normal sampling.</summary>
        const float TerrainTextureTargetTexelsPerMeter = 128f;

        NoiseParams noiseParams;
        PaletteParams paletteParams;
        int chunkSizeUnits;
        float terrainMinHeight, terrainHeightRange;
        Material runtimePropsMat;
        Material activePropsMat;
        float[,,] alphamapScratch;
        float[,] heightsScratch;
        readonly TerrainOceanRuntime oceanRuntime = new TerrainOceanRuntime();
        readonly TerrainMaterialRuntime terrainMaterialRuntime = new TerrainMaterialRuntime();
        static readonly ProfilerMarker TreeSpawnPumpMarker = new ProfilerMarker("KAVS.Trees.Spawn");
        static readonly ProfilerMarker RefreshWantedMarker = new ProfilerMarker("KAVS.Terrain.RefreshWanted");
        static readonly ProfilerMarker RefreshRecycleMarker = new ProfilerMarker("KAVS.Terrain.RefreshRecycle");
        static readonly ProfilerMarker RefreshQueueMarker = new ProfilerMarker("KAVS.Terrain.RefreshQueue");
        static readonly ProfilerMarker RefreshActiveMarker = new ProfilerMarker("KAVS.Terrain.RefreshActive");
        static readonly ProfilerMarker RefreshPropsQueueMarker = new ProfilerMarker("KAVS.Terrain.RefreshPropsQueue");
        static readonly ProfilerMarker RecycleChunkMarker = new ProfilerMarker("KAVS.Terrain.RecycleChunk");
        static readonly ProfilerMarker RefreshNeighborsMarker = new ProfilerMarker("KAVS.Terrain.RefreshNeighbors");
        static readonly ProfilerMarker TerrainLodRefreshMarker = new ProfilerMarker("KAVS.Terrain.RefreshLodError");
        static readonly ProfilerMarker ScheduleTerrainMarker = new ProfilerMarker("KAVS.Terrain.Schedule");
        static readonly ProfilerMarker SchedulePropsMarker = new ProfilerMarker("KAVS.Props.Schedule");
        static readonly ProfilerMarker ScheduleBatchedJobsMarker = new ProfilerMarker("KAVS.Jobs.FlushBatchedSchedules");
        static readonly ProfilerMarker CompleteTerrainJobMarker = new ProfilerMarker("KAVS.Terrain.CompleteJob");
        static readonly ProfilerMarker CompletePropsJobMarker = new ProfilerMarker("KAVS.Props.CompleteJob");
        static readonly ProfilerMarker FinishTerrainMarker = new ProfilerMarker("KAVS.Terrain.FinishTerrain");
        static readonly ProfilerMarker CreateTerrainSurfaceMarker = new ProfilerMarker("KAVS.Terrain.CreateSurface");
        static readonly ProfilerMarker SetHeightsMarker = new ProfilerMarker("KAVS.Terrain.SetHeightsDelayLOD");
        static readonly ProfilerMarker SyncHeightmapMarker = new ProfilerMarker("KAVS.Terrain.SyncHeightmap");
        static readonly ProfilerMarker UpdateColliderMarker = new ProfilerMarker("KAVS.Terrain.UpdateCollider");
        static readonly ProfilerMarker SetAlphamapsMarker = new ProfilerMarker("KAVS.Terrain.SetAlphamaps");
        static readonly ProfilerMarker PumpJobsMarker = new ProfilerMarker("KAVS.Terrain.PumpJobs");
        static readonly ProfilerMarker PumpTerrainAlphamapApplyMarker = new ProfilerMarker("KAVS.Terrain.PumpAlphamapApply");
        static readonly ProfilerMarker PumpTerrainHeightmapSyncMarker = new ProfilerMarker("KAVS.Terrain.PumpHeightmapSync");
        static readonly ProfilerMarker ClearAllMarker = new ProfilerMarker("KAVS.Terrain.ClearAll");
        static readonly ProfilerMarker ClearAllCompleteJobsMarker = new ProfilerMarker("KAVS.Terrain.ClearAll.CompleteJobs");
        static readonly ProfilerMarker ClearAllCompleteTerrainJobsMarker = new ProfilerMarker("KAVS.Terrain.ClearAll.CompleteTerrainJobs");
        static readonly ProfilerMarker ClearAllCompletePropsJobsMarker = new ProfilerMarker("KAVS.Props.ClearAll.CompleteJobs");
        static readonly ProfilerMarker ClearAllStagingReleaseMarker = new ProfilerMarker("KAVS.Terrain.ClearAll.StagingRelease");
        static readonly ProfilerMarker ClearAllTerrainBufferPoolReleaseMarker = new ProfilerMarker("KAVS.Terrain.ClearAll.BufferPoolRelease");
        static readonly ProfilerMarker RentTerrainJobBuffersMarker = new ProfilerMarker("KAVS.Terrain.RentBuffers");
        static readonly ProfilerMarker ReturnTerrainJobBuffersMarker = new ProfilerMarker("KAVS.Terrain.ReturnBuffers");
        static readonly ProfilerMarker DisposeTerrainJobBuffersMarker = new ProfilerMarker("KAVS.Terrain.DisposeBuffers");
        static readonly ProfilerMarker FinishPropsMarker = new ProfilerMarker("KAVS.Props.Finish");

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
        static readonly ProfilerMarker SampleTerrainPipelineCountersMarker = new ProfilerMarker("KAVS.Terrain.SamplePipelineCounters");
        static readonly ProfilerCounterValue<int> TerrainScheduleQueueDepthCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Schedule Queue", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainPendingJobsCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Pending Jobs", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainAlphamapQueueDepthCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Alphamap Queue", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainHeightmapSyncQueueDepthCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Heightmap Sync Queue", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainStagedChunksCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Staged Chunks", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainBufferPoolCountCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Buffer Pool", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainBufferPoolReuseCountCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Buffer Pool Reuse Count", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainBufferAllocationCountCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Buffer Allocation Count", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainBufferDisposeCountCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Buffer Dispose Count", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> PipelineTotalPendingWorkCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Pipeline Total Pending Work", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> PipelinePendingPropsJobsCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Pipeline Pending Props Jobs", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> PipelineApplicationsThisFrameCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Pipeline Applications This Frame", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainAlphamapBatchesPerFrameCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Alphamap Batches Per Frame", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainHeightmapSyncCallsPerFrameCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain SyncHeightmap Calls Per Frame", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainRetryCountCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Retry Count", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<int> TerrainStaleDropCountCounter = new ProfilerCounterValue<int>(
            ProfilerCategory.Scripts, "KAVS Terrain Stale Drop Count", ProfilerMarkerDataUnit.Count,
            ProfilerCounterOptions.FlushOnEndOfFrame);
        static readonly ProfilerCounterValue<long> TerrainOldestStagingAgeCounter = new ProfilerCounterValue<long>(
            ProfilerCategory.Scripts, "KAVS Terrain Oldest Staging Age", ProfilerMarkerDataUnit.TimeNanoseconds,
            ProfilerCounterOptions.FlushOnEndOfFrame);
#endif
        static readonly ProfilerMarker ClearPropsMarker = new ProfilerMarker("KAVS.Props.Clear");
        static readonly ProfilerMarker CreatePropsObjectMarker = new ProfilerMarker("KAVS.Props.CreateObject");
        static readonly ProfilerMarker UploadPropsMeshMarker = new ProfilerMarker("KAVS.Props.UploadMesh");
        static readonly ProfilerMarker UploadPropsVerticesMarker = new ProfilerMarker("KAVS.Props.Upload.Vertices");
        static readonly ProfilerMarker UploadPropsNormalsMarker = new ProfilerMarker("KAVS.Props.Upload.Normals");
        static readonly ProfilerMarker UploadPropsColorsMarker = new ProfilerMarker("KAVS.Props.Upload.Colors");
        static readonly ProfilerMarker UploadPropsUvsMarker = new ProfilerMarker("KAVS.Props.Upload.UVs");
        static readonly ProfilerMarker UploadPropsIndicesMarker = new ProfilerMarker("KAVS.Props.Upload.Indices");
        int2 lastCenter;
        int2 collisionAnchorCenter;
        int2 lastCollisionAnchorCenter;
        Vector3 treeInteractionLocalPosition;
        bool hasCollisionAnchor;
        bool lastHasCollisionAnchor;
        bool requestRebuild = true, first = true;

        public int ActiveChunks => chunkRegistry.Count;

        // ---------- источник данных для травы (KavsGrass) ----------

        /// <summary>Растёт при каждой перестройке мира.</summary>
        public int WorldVersion { get; private set; }
        /// <summary>Направление ветра: общее для волн и травы.</summary>
        public Vector2 WindDirection => oceanRuntime.WindDirection;
        internal bool IsGrassSourceReady => !requestRebuild && terrainMaterialRuntime.IsReady && chunkSizeUnits > 0;

        internal void GetGrassParams(out NoiseParams noiseP, out PaletteParams pal, out float minHeight, out float range)
        {
            noiseP = noiseParams;
            pal = paletteParams;
            minHeight = terrainMinHeight;
            range = terrainHeightRange;
        }

        /// <summary>Данные только полностью построенного и видимого чанка, иначе null.</summary>
        internal TerrainData GetGrassTerrainData(int2 coord, out Vector3 terrainPosition)
        {
            terrainPosition = default;
            if (!chunkRegistry.TryGetValue(coord, out Chunk chunk) || chunk.go == null || !chunk.go.activeSelf)
                return null;
            terrainPosition = chunk.terrainGO.transform.position;
            return chunk.terrainData;
        }

        internal Texture GetGrassLayerTexture(int layer) => terrainMaterialRuntime.GetGrassLayerTexture(layer);

        /// <summary>Верхняя граница радиуса стриминга Unity Terrain.</summary>
        public int MaxViewRadius => Mathf.Clamp(terrainViewRadiusLimit, 2, 24);

        /// <summary>Радиус, по которому реально грузятся чанки: viewRadius в пределах MaxViewRadius.</summary>
        public int EffectiveViewRadius => Mathf.Clamp(viewRadius, 2, MaxViewRadius);

        /// <summary>Terrain generation radius includes a hidden ring, so its heightmap and alphamap are ready before the player sees it.</summary>
        public int EffectivePreloadRadius => EffectiveViewRadius + Mathf.Clamp(terrainPreloadMargin, 0, 2);

        /// <summary>Высота рельефа в мировой точке — для спавна объектов.</summary>
        public float SampleHeight(float worldX, float worldZ)
        {
            // Terrain tiles and the canonical grid live in this component's local frame.
            Vector3 local = transform.InverseTransformPoint(new Vector3(worldX, transform.position.y, worldZ));
            int2 coord = new int2(Mathf.FloorToInt(local.x / chunkSize), Mathf.FloorToInt(local.z / chunkSize));

            // Active chunks have already completed SyncHeightmap. Sample their canonical heightmap
            // instead of evaluating the full procedural noise stack again for every physics probe.
            if (chunkRegistry.TryGetValue(coord, out Chunk chunk) && chunk.terrainData != null)
            {
                float originX = (float)WorldGrid.ChunkOrigin(coord.x, chunkSizeUnits);
                float originZ = (float)WorldGrid.ChunkOrigin(coord.y, chunkSizeUnits);
                float normalizedX = (local.x - originX) / chunkSize;
                float normalizedZ = (local.z - originZ) / chunkSize;
                float localHeight = terrainMinHeight +
                    chunk.terrainData.GetInterpolatedHeight(normalizedX, normalizedZ);
                return transform.TransformPoint(new Vector3(local.x, localHeight, local.z)).y;
            }

            // Keep the canonical field available outside the streamed/active Terrain radius.
            float generatedHeight = WorldField.Height(local.x, local.z, noiseParams);
            return transform.TransformPoint(new Vector3(local.x, generatedHeight, local.z)).y;
        }

        /// <summary>True when the streamed Terrain chunk under this point has finished building its physics collider.</summary>
        public bool IsColliderReadyAt(float worldX, float worldZ)
        {
            Vector3 local = transform.InverseTransformPoint(new Vector3(worldX, transform.position.y, worldZ));
            int2 coord = new int2(Mathf.FloorToInt(local.x / chunkSize), Mathf.FloorToInt(local.z / chunkSize));
            return chunkRegistry.TryGetValue(coord, out Chunk chunk) &&
                   chunk.terrainCollider != null &&
                   chunk.terrainCollider.enabled &&
                   chunk.terrainData != null;
        }

        [ContextMenu("Rebuild")]
        public void Rebuild() { requestRebuild = true; }

        /// <summary>Restores world-persistent felled tree IDs and registers the save callback.</summary>
        public void ConfigureTreePersistence(IList<string> savedIds, Action<string> onFelled)
        {
            felledTreeIds.Clear();
            felledTreeIdsSorted.Clear();
            if (savedIds != null)
            {
                for (int i = 0; i < savedIds.Count; i++)
                {
                    string value = savedIds[i];
                    if (ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong id))
                        felledTreeIds.Add(id);
                }
            }

            felledTreeIdsSorted.AddRange(felledTreeIds);
            felledTreeIdsSorted.Sort();
            felledTreeVersion++;
            onTreeFelledSaved = onFelled;
        }

        bool IsTreeFelled(ulong id) => felledTreeIds.Contains(id);

        void MarkTreeFelled(ulong id)
        {
            if (!felledTreeIds.Add(id))
                return;

            int index = felledTreeIdsSorted.BinarySearch(id);
            if (index < 0)
                felledTreeIdsSorted.Insert(~index, id);
            felledTreeVersion++;
            onTreeFelledSaved?.Invoke(id.ToString("X16", CultureInfo.InvariantCulture));
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed() { seed = UnityEngine.Random.Range(1, 1000000); Rebuild(); }

        void OnEnable()
        {
            KavsGraphicsSettings.PresetChanged += oceanRuntime.ApplyGraphicsPreset;
            requestRebuild = true;
            grass = GetComponent<KavsGrass>();
            if (Application.isPlaying && grass == null)
                grass = gameObject.AddComponent<KavsGrass>();
        }

        void OnDisable()
        {
            KavsGraphicsSettings.PresetChanged -= oceanRuntime.ApplyGraphicsPreset;
            ClearAll(true);
            oceanRuntime.Dispose();
            DestroyRuntimeObject(runtimePropsMat);
            runtimePropsMat = null;
            activePropsMat = null;

            terrainMaterialRuntime.Dispose();
        }

        void OnValidate()
        {
            chunkSize = Mathf.Max(WorldGrid.DefaultChunkSize, Mathf.Round(chunkSize / WorldGrid.DefaultChunkSize) * WorldGrid.DefaultChunkSize);
            viewRadius = Mathf.Clamp(viewRadius, 2, 24);
            terrainViewRadiusLimit = Mathf.Clamp(terrainViewRadiusLimit, 2, 24);
            terrainPreloadMargin = Mathf.Clamp(terrainPreloadMargin, 0, 2);
            terrainHeightmapPixelError = Mathf.Clamp(terrainHeightmapPixelError, 1f, 50f);
            terrainHeightmapMaximumLOD = Mathf.Clamp(terrainHeightmapMaximumLOD, 0, 1);
            mainThreadWorkBudgetMilliseconds = Mathf.Clamp(mainThreadWorkBudgetMilliseconds, 0.25f, 4f);
            if (Application.isPlaying && isActiveAndEnabled) requestRebuild = true;
        }

        void LateUpdate()
        {
            if (target == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                target = cam.transform;
            }

            mainThreadWorkStartTime = Time.realtimeSinceStartupAsDouble;

            if (requestRebuild)
            {
                requestRebuild = false;
                ClearAll(false);
                Setup();
                first = true;
            }

            if (first && liftTargetAboveGround) LiftTarget();

            int2 c = WorldToChunk(target.position);
            hasCollisionAnchor = colliders && collisionAnchor != null;
            Transform treeInteractionTarget = hasCollisionAnchor ? collisionAnchor : target;
            treeInteractionLocalPosition = transform.InverseTransformPoint(treeInteractionTarget.position);
            if (hasCollisionAnchor)
                collisionAnchorCenter = WorldToChunk(collisionAnchor.position);

            bool collisionAnchorChanged =
                hasCollisionAnchor != lastHasCollisionAnchor ||
                (hasCollisionAnchor && !collisionAnchorCenter.Equals(lastCollisionAnchorCenter));
            if (first || !c.Equals(lastCenter) || collisionAnchorChanged)
            {
                BeginRefreshWanted(c);
                lastHasCollisionAnchor = hasCollisionAnchor;
                lastCollisionAnchorCenter = collisionAnchorCenter;
                // The queue is distance-sorted: the spawn tile is scheduled first by PumpJobs,
                // but no JobHandle.Complete is allowed to stall the first world frame.
                if (first) first = false;
            }

            PumpRefreshWanted();

            applicationsThisFrame = 0;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            TerrainAlphamapBatchesPerFrameCounter.Value = 0;
            TerrainHeightmapSyncCallsPerFrameCounter.Value = 0;
#endif
            jobsScheduledThisFrame = false;
            switch (pumpRotation)
            {
                case 0:
                    PumpJobs();
                    if (trees || rocks) PumpProps();
                    break;
                default:
                    if (trees || rocks) PumpProps();
                    PumpJobs();
                    break;
            }

            if (jobsScheduledThisFrame)
            {
                using var scheduleFlush = ScheduleBatchedJobsMarker.Auto();
                JobHandle.ScheduleBatchedJobs();
            }

            PumpTerrainAlphamapApply();
            // The refresh pass walks the active dictionary over multiple frames.
            // Do not publish into that dictionary until its enumerator has finished.
            if (!chunkRegistry.IsActiveScanInProgress)
                PumpTerrainHeightmapSync();
            PumpTerrainLodRefreshQueue();
            FlushTerrainNeighborRefreshQueue();
            PumpGrass();
            PumpTreeSpawnQueue();
            SampleTerrainPipelineCounters();

            pumpRotation = (pumpRotation + 1) % 2;
            jobBudgetRotation = (jobBudgetRotation + 1) % 2;
        }

        // ---------- setup ----------

        void Setup()
        {
            if (shape == null) shape = new TerrainNoise();
            if (palette == null) palette = new TerrainPalette();
            noiseParams = shape.ToParams(seed);
            paletteParams = palette.ToParams();
            runtimeTreeKit = TreeKit.LoadDefault();
            if (trees && runtimeTreeKit == null)
                Debug.LogError("[KAVS Trees] Baked Tree Kit is missing. Open Tree Studio and build the Active Set.", this);
            chunkSize = Mathf.Max(WorldGrid.DefaultChunkSize,
                Mathf.Round(chunkSize / WorldGrid.DefaultChunkSize) * WorldGrid.DefaultChunkSize);
            chunkSizeUnits = Mathf.RoundToInt(chunkSize);
            SetupUnityTerrain();
            ringOffsets.Clear();
            int preloadRadius = EffectivePreloadRadius;
            for (int dz = -preloadRadius; dz <= preloadRadius; dz++)
                for (int dx = -preloadRadius; dx <= preloadRadius; dx++)
                    if (dx * dx + dz * dz <= preloadRadius * preloadRadius)
                        ringOffsets.Add(new int2(dx, dz));
            ringOffsets.Sort((a, b) => (a.x * a.x + a.y * a.y).CompareTo(b.x * b.x + b.y * b.y));
            if (propsMaterial != null)
            {
                // A scene reference to the material also keeps the custom shader in player builds.
                // Never mutate the shared asset: sway is a per-world runtime setting.
                propsShader = propsMaterial.shader;
                if (runtimePropsMat == null || runtimePropsMat.shader != propsMaterial.shader)
                {
                    DestroyRuntimeObject(runtimePropsMat);
                    runtimePropsMat = new Material(propsMaterial) { name = "KAVS Props (Runtime)" };
                }
                else
                {
                    runtimePropsMat.CopyPropertiesFromMaterial(propsMaterial);
                }
            }
            else
            {
                if (propsShader == null) propsShader = Shader.Find("KAVS/Props PBR");
                if (runtimePropsMat == null || runtimePropsMat.shader != propsShader)
                {
                    DestroyRuntimeObject(runtimePropsMat);
                    runtimePropsMat = MakeMaterial("KAVS Props", propsShader);
                }
            }

            if (runtimePropsMat != null && runtimePropsMat.HasProperty("_Sway"))
                runtimePropsMat.SetFloat("_Sway", treeSway);
            activePropsMat = runtimePropsMat;
            ConfigureFog();
            oceanRuntime.Setup(desktopWaterMaterial, transform, palette.waterLevel, seed,
                hideChunksInHierarchy, EffectiveViewRadius, target);
            WorldVersion++;
        }

        void SetupUnityTerrain()
        {
            // Use the sanitized parameters that are also passed to the height jobs.
            // Reading raw inspector values here could reintroduce NaN/Infinity into the
            // shared TerrainData height range after ToParams had already sanitized them.
            float oceanDepth = Mathf.Max(10f, noiseParams.oceanDepth);
            float landLow = Mathf.Min(noiseParams.plainsHeight * 0.3f, noiseParams.plainsHeight * 1.15f);
            float landHigh = Mathf.Max(noiseParams.plainsHeight * 0.3f, noiseParams.plainsHeight * 1.15f);
            float baseMin = Mathf.Min(-oceanDepth, landLow);
            float baseMax = Mathf.Max(-1.2f, landHigh);
            float roll = Mathf.Max(Mathf.Abs(noiseParams.plainsRoll), Mathf.Abs(noiseParams.hillHeight));
            float mountainMin = Mathf.Min(0f, noiseParams.mountainHeight);
            float mountainMax = Mathf.Max(0f, noiseParams.mountainHeight);
            float bump = Mathf.Abs(noiseParams.bumpHeight);
            float terraceDrop = Mathf.Max(0f, noiseParams.terraceStep) * Mathf.Clamp01(noiseParams.terraceStrength);

            // One shared vertical range is mandatory: per-chunk normalization would create edge cliffs.
            terrainMinHeight = baseMin - roll + mountainMin - bump - terraceDrop - 1f;
            float terrainMaxHeight = baseMax + roll + mountainMax + bump + 1f;
            terrainHeightRange = Mathf.Max(1f, terrainMaxHeight - terrainMinHeight);

            Material[] terrainMaterials =
            {
                terrainGrassMaterial, terrainSoilMaterial, terrainLimestoneMaterial,
                terrainSandMaterial, terrainSnowMaterial
            };
            terrainMaterialRuntime.Setup(
                terrainMaterials,
                terrainMaskPackShader,
                terrainLitShader,
                chunkSize,
                paletteParams,
                this);
        }

        /// <summary>Queue one resident Terrain tile for budgeted neighbor relinking.</summary>
        void QueueTerrainNeighborRefresh(int2 c)
        {
            // Inactive resident chunks are queued too, so their old links are cleared
            // under the same per-frame budget as the adjacent active chunks.
            if (chunkRegistry.TryGetValue(c, out Chunk chunk) &&
                chunk.terrain != null && chunk.go != null &&
                terrainNeighborRefreshSet.Add(c))
                terrainNeighborRefreshQueue.Add(c);
        }

        /// <summary>
        /// Queue the center tile on activation/deactivation and adjacent tiles on recycle.
        /// Duplicate coordinates are collapsed before Unity Terrain receives SetNeighbors.
        /// </summary>
        void QueueTerrainNeighborsAround(int2 c, bool includeCenter)
        {
            if (includeCenter)
                QueueTerrainNeighborRefresh(c);

            QueueTerrainNeighborRefresh(new int2(c.x - 1, c.y));
            QueueTerrainNeighborRefresh(new int2(c.x + 1, c.y));
            QueueTerrainNeighborRefresh(new int2(c.x, c.y - 1));
            QueueTerrainNeighborRefresh(new int2(c.x, c.y + 1));
        }

        void QueueTerrainLodRefresh(int2 coord)
        {
            if (chunkRegistry.TryGetValue(coord, out Chunk chunk) &&
                chunk.terrain != null && chunk.go != null &&
                terrainLodRefreshSet.Add(coord))
                terrainLodRefreshQueue.Add(coord);
        }

        void PumpTerrainLodRefreshQueue()
        {
            if (terrainLodRefreshHead >= terrainLodRefreshQueue.Count)
                return;

            while (terrainLodRefreshHead < terrainLodRefreshQueue.Count &&
                   HasMainThreadWorkBudget())
            {
                int2 coord = terrainLodRefreshQueue[terrainLodRefreshHead++];
                if (!terrainLodRefreshSet.Remove(coord) ||
                    !chunkRegistry.TryGetValue(coord, out Chunk chunk) ||
                    chunk.terrain == null)
                    continue;

                float pixelError = GetTerrainPixelError(coord, lastCenter);
                if (!Mathf.Approximately(chunk.terrain.heightmapPixelError, pixelError))
                {
                    using var sample = TerrainLodRefreshMarker.Auto();
                    chunk.terrain.heightmapPixelError = pixelError;
                }
            }

            if (terrainLodRefreshHead >= terrainLodRefreshQueue.Count)
            {
                terrainLodRefreshQueue.Clear();
                terrainLodRefreshSet.Clear();
                terrainLodRefreshHead = 0;
            }
            else if (terrainLodRefreshHead >= 32)
            {
                terrainLodRefreshQueue.RemoveRange(0, terrainLodRefreshHead);
                terrainLodRefreshHead = 0;
            }
        }

        void FlushTerrainNeighborRefreshQueue()
        {
            if (terrainNeighborRefreshHead >= terrainNeighborRefreshQueue.Count)
                return;

            using var sample = RefreshNeighborsMarker.Auto();
            while (terrainNeighborRefreshHead < terrainNeighborRefreshQueue.Count &&
                   HasMainThreadWorkBudget())
            {
                int2 coord = terrainNeighborRefreshQueue[terrainNeighborRefreshHead++];
                if (terrainNeighborRefreshSet.Remove(coord))
                    RefreshTerrainNeighbors(coord);
            }

            if (terrainNeighborRefreshHead >= terrainNeighborRefreshQueue.Count)
            {
                terrainNeighborRefreshQueue.Clear();
                terrainNeighborRefreshSet.Clear();
                terrainNeighborRefreshHead = 0;
            }
            else if (terrainNeighborRefreshHead >= 32)
            {
                terrainNeighborRefreshQueue.RemoveRange(0, terrainNeighborRefreshHead);
                terrainNeighborRefreshHead = 0;
            }
        }

        void RefreshTerrainNeighbors(int2 c)
        {
            if (!chunkRegistry.TryGetValue(c, out var ch) || ch.terrain == null || ch.go == null)
                return;

            if (!ch.go.activeSelf)
            {
                ch.terrain.SetNeighbors(null, null, null, null);
                return;
            }

            ch.terrain.SetNeighbors(
                GetTerrainAt(new int2(c.x - 1, c.y)),
                GetTerrainAt(new int2(c.x, c.y + 1)),
                GetTerrainAt(new int2(c.x + 1, c.y)),
                GetTerrainAt(new int2(c.x, c.y - 1)));
        }

        Terrain GetTerrainAt(int2 c)
        {
            return chunkRegistry.TryGetValue(c, out var ch) &&
                   ch.go != null && ch.go.activeSelf
                ? ch.terrain
                : null;
        }

        Material MakeMaterial(string name, Shader sh)
        {
            if (sh == null)
            {
                Debug.LogError("[KAVS] Не найден шейдер для " + name + ". Назначь шейдеры в полях шейдера пропов или воды.");
                sh = Shader.Find("Universal Render Pipeline/Unlit");
            }
            return new Material(sh) { name = name };
        }

        void ConfigureFog()
        {
            if (!setupFog) return;
            float far = EffectiveViewRadius * chunkSize;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = far * 0.55f;
            RenderSettings.fogEndDistance = far * 0.95f;
            RenderSettings.fogColor = fogColor;

            var cam = Camera.main;
            if (cam != null)
            {
                if (cam.farClipPlane < far * 1.1f) cam.farClipPlane = far * 1.1f;
                if (tintCameraBackground)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = fogColor;
                }

                // Bootstrap creates the underwater controller before the first Terrain setup.
                // Refresh its dry baseline after this world-specific fog/background has been applied.
                var underwater = cam.GetComponent<KAVS.Water.KAVSUnderwaterController>();
                if (underwater != null)
                    underwater.CaptureEnvironmentBaseline();
            }
        }

        void LiftTarget()
        {
            Vector3 p = target.position;
            float worldWaterLevel = transform.TransformPoint(new Vector3(0f, palette.waterLevel, 0f)).y;
            float ground = Mathf.Max(SampleHeight(p.x, p.z), worldWaterLevel);
            float minY = ground + 12f;
            if (p.y < minY) target.position = new Vector3(p.x, minY, p.z);
        }

        // ---------- streaming ----------

        static double D2(int2 a, int2 b)
        {
            // Chunk coordinates may grow far beyond the range where int subtraction/squaring is safe.
            double dx = (double)a.x - b.x;
            double dz = (double)a.y - b.y;
            return dx * dx + dz * dz;
        }

        int2 WorldToChunk(Vector3 world)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            return new int2(Mathf.FloorToInt(l.x / chunkSize), Mathf.FloorToInt(l.z / chunkSize));
        }

        bool IsWithinCollisionAnchorArea(int2 coord)
        {
            return hasCollisionAnchor &&
                   D2(coord, collisionAnchorCenter) <= colliderRadius * colliderRadius;
        }

        bool IsCollisionWanted(Chunk chunk, int2 visualCenter)
        {
            if (!colliders || chunk == null || chunk.go == null || !chunk.go.activeSelf)
                return false;

            double radiusSquared = colliderRadius * colliderRadius;
            return D2(chunk.coord, visualCenter) <= radiusSquared ||
                   IsWithinCollisionAnchorArea(chunk.coord);
        }

        bool IsChunkVisuallyWanted(Chunk chunk)
        {
            if (chunk == null) return false;
            double visibleRadius = EffectiveViewRadius;
            return D2(chunk.coord, lastCenter) <= visibleRadius * visibleRadius ||
                   (chunk.treeChunk != null && chunk.treeChunk.HasFellingTrees);
        }

        bool IsIndividualTreesWanted(int2 coord)
        {
            // A chunk coordinate is its lower-left origin, not its center. Measure from the
            // interaction anchor to the chunk AABB, then apply hysteresis to the published mode.
            // A near chunk exits at 190 m; a far chunk re-enters at 180 m. While a new
            // representation is staged, the old published mode remains the hysteresis owner.
            bool hasPublishedRepresentation = chunkRegistry.TryGetValue(coord, out Chunk chunk) &&
                                              chunk != null && chunk.hasProps;
            bool currentlyIndividual = hasPublishedRepresentation && chunk.hasIndividualTrees;
            double radiusMeters = currentlyIndividual
                ? TreeLODPolicy.NearRepresentationExit
                : TreeLODPolicy.NearRepresentationEnter;

            double minX = (double)coord.x * chunkSize;
            double minZ = (double)coord.y * chunkSize;
            double maxX = minX + chunkSize;
            double maxZ = minZ + chunkSize;
            double dx = treeInteractionLocalPosition.x < minX
                ? minX - treeInteractionLocalPosition.x
                : treeInteractionLocalPosition.x > maxX
                    ? treeInteractionLocalPosition.x - maxX
                    : 0.0;
            double dz = treeInteractionLocalPosition.z < minZ
                ? minZ - treeInteractionLocalPosition.z
                : treeInteractionLocalPosition.z > maxZ
                    ? treeInteractionLocalPosition.z - maxZ
                    : 0.0;
            double radiusSquared = radiusMeters * radiusMeters;
            return dx * dx + dz * dz <= radiusSquared;
        }

        void SetChunkVisualsEnabled(Chunk chunk, bool enabled)
        {
            if (chunk == null) return;

            if (chunk.terrain != null && chunk.terrain.drawHeightmap != enabled)
                chunk.terrain.drawHeightmap = enabled;

            bool showProps = enabled && chunk.hasProps &&
                             chunk.propGO != null && chunk.propMesh != null &&
                             chunk.propMesh.vertexCount > 0;
            if (chunk.propGO != null && chunk.propGO.activeSelf != showProps)
                chunk.propGO.SetActive(showProps);

            if (chunk.treeChunk != null)
                chunk.treeChunk.SetRenderingEnabled(enabled);
        }

        // Increase terrain LOD error gradually with distance. A hard ring threshold
        // makes the terrain silhouette visibly change when the player crosses a tile.
        float GetTerrainPixelError(int2 coord, int2 center)
        {
            float distance = Mathf.Sqrt((float)D2(coord, center));
            float radius = EffectiveViewRadius;
            float start = Mathf.Min(4f, radius * 0.25f);
            float end = Mathf.Max(start + 1f, radius * 0.9f);
            float t = Mathf.Clamp01((distance - start) / (end - start));
            t = t * t * (3f - 2f * t);
            float farError = Mathf.Max(terrainHeightmapPixelError, 16f);
            return Mathf.Lerp(terrainHeightmapPixelError, farError, t);
        }

        void BeginRefreshWanted(int2 center)
        {
            lastCenter = center;

            queue.Clear();
            queueHead = 0;
            propQueue.Clear();
            propQueueHead = 0;
            tmpKeys.Clear();

            refreshRingOffsetCursor = 0;
            refreshRecycleCursor = 0;
            chunkRegistry.CancelActiveScan();
            refreshActiveScanStarted = false;
            refreshActiveScanCompleted = false;
            refreshInProgress = true;
        }

        bool HasRefreshWorkBudget(double refreshStartTime)
        {
            double elapsed = (Time.realtimeSinceStartupAsDouble - refreshStartTime) * 1000.0;
            double budget = Math.Min(
                RefreshWorkBudgetMilliseconds,
                Math.Max(0.05, mainThreadWorkBudgetMilliseconds * 0.4));
            return elapsed < budget && HasMainThreadWorkBudget();
        }

        void PumpRefreshWanted()
        {
            if (!refreshInProgress)
                return;

            using var refreshSample = RefreshWantedMarker.Auto();
            double refreshStartTime = Time.realtimeSinceStartupAsDouble;
            int visibleRadius = EffectiveViewRadius;
            int preloadRadius = EffectivePreloadRadius;
            double unload = (double)preloadRadius + Mathf.Clamp(unloadMargin, 0, 4);
            double unload2 = unload * unload;
            double visible2 = (double)visibleRadius * visibleRadius;
            double preload2 = (double)preloadRadius * preloadRadius;
            double drop = (double)treeRadius + 1.0;
            double drop2 = drop * drop;
            int treeRadiusSquared = treeRadius * treeRadius;

            // ringOffsets is sorted nearest-first. Process only a bounded prefix so the
            // nearest terrain coordinates enter PumpJobs immediately while the rest of the
            // wanted set is built over subsequent frames.
            using (RefreshQueueMarker.Auto())
            using (RefreshPropsQueueMarker.Auto())
            {
                int processed = 0;
                while (refreshRingOffsetCursor < ringOffsets.Count &&
                       processed < MaxRefreshOffsetsPerFrame &&
                       HasRefreshWorkBudget(refreshStartTime))
                {
                    int2 offset = ringOffsets[refreshRingOffsetCursor++];
                    int2 coord = lastCenter + offset;
                    double distanceSquared = D2(coord, lastCenter);
                    bool keepForCollision = IsWithinCollisionAnchorArea(coord);
                    bool hasActive = chunkRegistry.TryGetValue(coord, out Chunk chunk);
                    bool keepForFelling = hasActive && chunk.treeChunk != null && chunk.treeChunk.HasFellingTrees;
                    bool shouldBeVisible = distanceSquared <= visible2 || keepForFelling;
                    bool shouldStayLoaded = shouldBeVisible || keepForCollision;

                    if (hasActive)
                    {
                        bool isLoaded = chunk.go != null && chunk.go.activeSelf;
                        if (shouldStayLoaded && !isLoaded)
                        {
                            chunk.go.SetActive(true);
                            if (shouldBeVisible)
                                QueueTerrainNeighborsAround(coord, true);
                        }
                        else if (!shouldStayLoaded && isLoaded)
                        {
                            if (chunk.terrainCollider != null)
                                chunk.terrainCollider.enabled = false;
                            ClearProps(chunk);
                            chunk.go.SetActive(false);
                            QueueTerrainNeighborsAround(coord, true);
                        }

                        if (shouldStayLoaded)
                            SetChunkVisualsEnabled(chunk, shouldBeVisible);

                        UpdateCollider(chunk, lastCenter);

                        if (shouldBeVisible && chunk.terrain != null)
                        {
                            float pixelError = GetTerrainPixelError(coord, lastCenter);
                            if (!Mathf.Approximately(chunk.terrain.heightmapPixelError, pixelError))
                                QueueTerrainLodRefresh(coord);
                        }

                        if (trees || rocks)
                        {
                            bool wantsIndividualTrees = trees && runtimeTreeKit != null &&
                                                         IsIndividualTreesWanted(coord);
                            if (chunk.hasProps &&
                                chunk.hasIndividualTrees != wantsIndividualTrees && !keepForFelling)
                                QueueProps(coord); // Stage the new tree representation; keep the old one visible.

                            bool retainProps = (shouldBeVisible && distanceSquared <= drop2) ||
                                               (keepForCollision && wantsIndividualTrees) ||
                                               keepForFelling;
                            if (!retainProps && chunk.hasProps)
                                ClearProps(chunk);

                            bool needsProps = (shouldBeVisible && distanceSquared <= treeRadiusSquared) ||
                                              (keepForCollision && wantsIndividualTrees);
                            if (needsProps && shouldStayLoaded &&
                                chunk.go != null && chunk.go.activeSelf &&
                                !chunk.hasProps && !propPendingSet.Contains(coord))
                                propQueue.Add(coord);
                        }
                    }
                    else if (!pendingSet.Contains(coord) &&
                             !terrainAlphamapApplySet.Contains(coord) &&
                             !terrainHeightmapSyncSet.Contains(coord))
                    {
                        queue.Add(coord);
                    }

                    processed++;
                }
            }

            // Start the dictionary pass only after the nearest-first work queue is populated.
            // Terrain publication is paused while this enumerator is alive so the Dictionary
            // cannot be structurally modified between frames.
            if (refreshRingOffsetCursor >= ringOffsets.Count && !refreshActiveScanStarted)
            {
                tmpKeys.Clear();
                refreshRecycleCursor = 0;
                chunkRegistry.BeginActiveScan();
                refreshActiveScanStarted = true;
                refreshActiveScanCompleted = !chunkRegistry.IsActiveScanInProgress;
            }

            using (RefreshActiveMarker.Auto())
            {
                while (chunkRegistry.IsActiveScanInProgress &&
                       HasRefreshWorkBudget(refreshStartTime))
                {
                    if (!chunkRegistry.TryMoveNextActive(out KeyValuePair<int2, Chunk> entry))
                    {
                        refreshActiveScanCompleted = true;
                        break;
                    }
                    double distanceSquared = D2(entry.Key, lastCenter);
                    Chunk chunk = entry.Value;
                    bool keepForCollision = IsWithinCollisionAnchorArea(entry.Key);
                    bool keepForFelling = chunk.treeChunk != null && chunk.treeChunk.HasFellingTrees;
                    if (distanceSquared > unload2 && !keepForCollision && !keepForFelling)
                    {
                        tmpKeys.Add(entry.Key);
                        continue;
                    }

                    // All coordinates inside the preload ring were already handled in
                    // nearest-first order above. This pass only handles retained outer chunks.
                    if (distanceSquared <= preload2)
                        continue;

                    bool shouldBeVisible = distanceSquared <= visible2 || keepForFelling;
                    bool shouldStayLoaded = shouldBeVisible || keepForCollision;
                    bool isLoaded = chunk.go != null && chunk.go.activeSelf;
                    if (shouldStayLoaded && !isLoaded)
                    {
                        chunk.go.SetActive(true);
                        if (shouldBeVisible)
                            QueueTerrainNeighborsAround(entry.Key, true);
                    }
                    else if (!shouldStayLoaded && isLoaded)
                    {
                        if (chunk.terrainCollider != null)
                            chunk.terrainCollider.enabled = false;
                        ClearProps(chunk);
                        chunk.go.SetActive(false);
                        QueueTerrainNeighborsAround(entry.Key, true);
                    }

                    if (shouldStayLoaded)
                        SetChunkVisualsEnabled(chunk, shouldBeVisible);

                    UpdateCollider(chunk, lastCenter);

                    if (shouldBeVisible && chunk.terrain != null)
                    {
                        float pixelError = GetTerrainPixelError(entry.Key, lastCenter);
                        if (!Mathf.Approximately(chunk.terrain.heightmapPixelError, pixelError))
                            QueueTerrainLodRefresh(entry.Key);
                    }

                    bool wantsIndividualTrees = trees && runtimeTreeKit != null &&
                                                 IsIndividualTreesWanted(entry.Key);
                    if (trees || rocks)
                    {
                        if (chunk.hasProps &&
                            chunk.hasIndividualTrees != wantsIndividualTrees && !keepForFelling)
                            QueueProps(entry.Key); // Stage the new tree representation; keep the old one visible.

                        bool retainProps = (shouldBeVisible && distanceSquared <= drop2) ||
                                           (keepForCollision && wantsIndividualTrees) ||
                                           keepForFelling;
                        if (!retainProps && chunk.hasProps)
                            ClearProps(chunk);
                    }

                    bool needsProps = (shouldBeVisible && distanceSquared <= treeRadiusSquared) ||
                                      (keepForCollision && wantsIndividualTrees);
                    if ((trees || rocks) && needsProps &&
                        shouldStayLoaded && !chunk.hasProps)
                        QueueProps(entry.Key);
                }
            }

            if (refreshActiveScanCompleted)
            {
                using (RefreshRecycleMarker.Auto())
                {
                    while (refreshRecycleCursor < tmpKeys.Count &&
                           HasRefreshWorkBudget(refreshStartTime))
                    {
                        Recycle(tmpKeys[refreshRecycleCursor]);
                        refreshRecycleCursor++;
                    }
                }

                if (refreshRecycleCursor >= tmpKeys.Count)
                {
                    tmpKeys.Clear();
                    refreshInProgress = false;
                    refreshActiveScanStarted = false;
                    refreshActiveScanCompleted = false;
                    refreshRecycleCursor = 0;
                }
            }
        }

        int PendingTerrainAlphamapApplies =>
            Mathf.Max(0, terrainAlphamapApplyQueue.Count - terrainAlphamapApplyHead);

        int PendingTerrainHeightmapSyncs =>
            Mathf.Max(0, terrainHeightmapSyncQueue.Count - terrainHeightmapSyncHead);

        int TotalPendingJobs =>
            pending.Count + propPending.Count + PendingTerrainAlphamapApplies + PendingTerrainHeightmapSyncs +
            (grass != null ? grass.PendingJobCount : 0);

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        void SampleTerrainPipelineCounters()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            using var sample = SampleTerrainPipelineCountersMarker.Auto();
            TerrainScheduleQueueDepthCounter.Value = Mathf.Max(0, queue.Count - queueHead);
            TerrainPendingJobsCounter.Value = pending.Count;
            TerrainAlphamapQueueDepthCounter.Value = PendingTerrainAlphamapApplies;
            TerrainHeightmapSyncQueueDepthCounter.Value = PendingTerrainHeightmapSyncs;
            TerrainStagedChunksCounter.Value = PendingTerrainAlphamapApplies + PendingTerrainHeightmapSyncs;
            TerrainBufferPoolCountCounter.Value = terrainBufferPool.Count;
            PipelineTotalPendingWorkCounter.Value = TotalPendingJobs;
            PipelinePendingPropsJobsCounter.Value = propPending.Count;
            PipelineApplicationsThisFrameCounter.Value = applicationsThisFrame;

            double now = Time.realtimeSinceStartupAsDouble;
            double oldestStartedAt = double.MaxValue;
            for (int i = 0; i < pending.Count; i++)
            {
                PendingJob job = pending[i];
                if (job != null && job.scheduledAt > 0.0 && job.scheduledAt < oldestStartedAt)
                    oldestStartedAt = job.scheduledAt;
            }

            for (int i = terrainAlphamapApplyHead; i < terrainAlphamapApplyQueue.Count; i++)
            {
                PendingTerrainApply apply = terrainAlphamapApplyQueue[i];
                double startedAt = apply != null && apply.chunk != null
                    ? apply.chunk.terrainStagingStartedAt
                    : 0.0;
                if (startedAt > 0.0 && startedAt < oldestStartedAt)
                    oldestStartedAt = startedAt;
            }

            for (int i = terrainHeightmapSyncHead; i < terrainHeightmapSyncQueue.Count; i++)
            {
                Chunk chunk = terrainHeightmapSyncQueue[i];
                double startedAt = chunk != null ? chunk.terrainStagingStartedAt : 0.0;
                if (startedAt > 0.0 && startedAt < oldestStartedAt)
                    oldestStartedAt = startedAt;
            }

            TerrainOldestStagingAgeCounter.Value = oldestStartedAt < double.MaxValue
                ? (long)Math.Max(0.0, (now - oldestStartedAt) * 1_000_000_000.0)
                : 0L;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        void RecordTerrainRetry()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            TerrainRetryCountCounter.Value++;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        void RecordTerrainStaleDrop()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            TerrainStaleDropCountCounter.Value++;
#endif
        }

        void DeferScheduleRetry(string system, Exception exception)
        {
            nextScheduleRetryTime = Time.unscaledTime + 1f;
            Debug.LogError($"[KAVS] Failed to schedule {system}; the chunk remains queued and will be retried.", this);
            Debug.LogException(exception, this);
        }

        bool HasSurfaceQueueWork()
        {
            return queueHead < queue.Count;
        }

        bool HasPropsQueueWork()
        {
            return propQueueHead < propQueue.Count;
        }

        int GetJobQuota(int system)
        {
            bool surfaceWork = HasSurfaceQueueWork();
            bool propsWork = HasPropsQueueWork();
            int activeSystems = (surfaceWork ? 1 : 0) + (propsWork ? 1 : 0);

            bool requestedWork = system == 0 ? surfaceWork : propsWork;
            if (!requestedWork || activeSystems == 0) return 0;

            int totalBudget = Mathf.Min(
                Mathf.Max(1, maxTotalJobsInFlight),
                Mathf.Max(1, maxJobsInFlight) * activeSystems);
            int baseQuota = totalBudget / activeSystems;
            int extraQuota = totalBudget % activeSystems;
            int rotation = jobBudgetRotation % 2;

            for (int offset = 0; offset < 2; offset++)
            {
                int candidate = (rotation + offset) % 2;
                bool candidateWork = candidate == 0 ? surfaceWork : propsWork;
                if (!candidateWork) continue;
                if (candidate == system)
                {
                    int quota = baseQuota + (extraQuota > 0 ? 1 : 0);
                    // Keep the foliage/rock builder's original smaller per-system ceiling.
                    return system == 1 ? Mathf.Min(quota, Mathf.Max(1, maxJobsInFlight / 2)) : quota;
                }
                if (extraQuota > 0) extraQuota--;
            }
            return baseQuota;
        }

        bool HasMainThreadWorkBudget()
        {
            double elapsedMilliseconds =
                (Time.realtimeSinceStartupAsDouble - mainThreadWorkStartTime) * 1000.0;
            return elapsedMilliseconds < mainThreadWorkBudgetMilliseconds;
        }

        bool TryCompleteTerrainJob(PendingJob job, string phase)
        {
            if (job == null) return true;
            if (job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit)
            {
                if (!job.completionRecoveryExhaustedLogged)
                {
                    job.completionRecoveryExhaustedLogged = true;
                    Debug.LogError($"[KAVS] Terrain completion remains unresolved for chunk {job.coord.x},{job.coord.y} after {job.completionRecoveryAttempts} attempts during {phase}; NativeArray buffers remain owned and were not returned or disposed.", this);
                }
                return false;
            }

            try
            {
                job.handle.Complete();
                return true;
            }
            catch (Exception exception)
            {
                bool firstFailure = job.state != PendingJobState.PendingCompletionCleanup;
                job.state = PendingJobState.PendingCompletionCleanup;
                job.retryAfterCleanup = true;
                job.completionRecoveryAttempts++;
                if (firstFailure) RecordTerrainRetry();
                nextScheduleRetryTime = Time.unscaledTime + 1f;

                bool exhausted = job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit;
                if (firstFailure || exhausted)
                {
                    string outcome = exhausted
                        ? "recovery attempts exhausted; buffers remain owned and were not released"
                        : "retaining buffers and retrying the completion barrier";
                    Debug.LogError($"[KAVS] Terrain JobHandle.Complete failed for chunk {job.coord.x},{job.coord.y} during {phase} (attempt {job.completionRecoveryAttempts}/{JobCompletionRecoveryAttemptLimit}); {outcome}.", this);
                    Debug.LogException(exception, this);
                }

                if (exhausted)
                    job.completionRecoveryExhaustedLogged = true;
                return false;
            }
        }

        void ReleasePendingTerrainJobBuffers(PendingJob job)
        {
            if (job == null || job.buffers == null) return;

            TerrainJobBuffers buffers = job.buffers;
            if (job.disposeAfterCleanup)
                buffers.Dispose();
            else
                ReturnTerrainJobBuffers(buffers);
            job.buffers = null;
        }

        void FinishPendingTerrainCleanup(PendingJob job)
        {
            if (job == null) return;
            int2 coord = job.coord;
            bool queueRetry = job.retryAfterCleanup && isActiveAndEnabled;
            ReleasePendingTerrainJobBuffers(job);
            if (queueRetry)
                QueueTerrain(coord);
        }

        void PumpJobs()
        {
            using var pumpSample = PumpJobsMarker.Auto();
            int scheduleQuota = GetJobQuota(0);
            while (Time.unscaledTime >= nextScheduleRetryTime &&
                   HasMainThreadWorkBudget() &&
                   pending.Count < scheduleQuota &&
                   TotalPendingJobs < Mathf.Clamp(maxTotalJobsInFlight, 1, 24) &&
                   queueHead < queue.Count)
            {
                int2 coord = queue[queueHead];
                if (chunkRegistry.ContainsKey(coord) || pendingSet.Contains(coord))
                {
                    queueHead++;
                    continue;
                }

                PendingJob job;
                try
                {
                    job = Schedule(coord);
                }
                catch (Exception exception)
                {
                    RecordTerrainRetry();
                    DeferScheduleRetry("Terrain chunk", exception);
                    break;
                }

                pending.Add(job);
                pendingSet.Add(coord);
                jobsScheduledThisFrame = true;
                queueHead++;
            }

            int applied = 0;
            for (int i = 0; i < pending.Count &&
                            applied < Mathf.Clamp(maxApplicationsPerSystemPerFrame, 1, 8) &&
                            applicationsThisFrame < Mathf.Clamp(maxTotalApplicationsPerFrame, 1, 24) &&
                            HasMainThreadWorkBudget();)
            {
                PendingJob job = pending[i];
                if (job.state == PendingJobState.PendingCompletionCleanup &&
                    job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit)
                {
                    // The owner remains rooted until an explicit ClearAll starts a new
                    // bounded recovery pass; do not poll or consume the per-frame quota.
                    i++;
                    continue;
                }

                if (job.state == PendingJobState.PendingCompletionCleanup)
                {
                    bool recovered;
                    using (CompleteTerrainJobMarker.Auto())
                        recovered = TryCompleteTerrainJob(job, "PumpJobs cleanup recovery");

                    if (recovered)
                    {
                        pending.RemoveAt(i);
                        pendingSet.Remove(job.coord);
                        FinishPendingTerrainCleanup(job);
                    }
                    else i++;
                }
                else if (job.handle.IsCompleted)
                {
                    bool completed;
                    using (CompleteTerrainJobMarker.Auto())
                        completed = TryCompleteTerrainJob(job, "PumpJobs completion");

                    if (completed)
                    {
                        pending.RemoveAt(i);
                        pendingSet.Remove(job.coord);
                        FinishTerrain(job);
                    }
                    else i++;
                }
                else
                {
                    i++;
                    continue;
                }

                // Preserve the original applicationsThisFrame rule: each actual completion
                // barrier attempt consumes one application slot, even when Complete throws.
                applied++;
                applicationsThisFrame++;
            }
        }

        // Трава идёт последней и берёт только остаток лимитов поверхности и объектов.
        void PumpGrass()
        {
            if (grass == null || !grass.isActiveAndEnabled || !IsGrassSourceReady ||
                Time.unscaledTime < nextGrassRetryTime)
                return;

            try
            {
                bool scheduled = false;
                while (HasMainThreadWorkBudget() &&
                       TotalPendingJobs < Mathf.Clamp(maxTotalJobsInFlight, 1, 24) &&
                       grass.TryScheduleNext(maxJobsInFlight))
                    scheduled = true;
                if (scheduled) JobHandle.ScheduleBatchedJobs();

                for (int applied = 0;
                     applied < Mathf.Clamp(maxApplicationsPerSystemPerFrame, 1, 8) &&
                     applicationsThisFrame < Mathf.Clamp(maxTotalApplicationsPerFrame, 1, 24) &&
                     HasMainThreadWorkBudget() && grass.TryApplyNext();
                     applied++)
                    applicationsThisFrame++;
            }
            catch (Exception exception)
            {
                nextGrassRetryTime = Time.unscaledTime + 1f;
                Debug.LogError("[KAVS] Grass streaming failed; retrying.", this);
                Debug.LogException(exception, this);
            }
        }

        PendingJob Schedule(int2 coord)
        {
            using var scheduleSample = ScheduleTerrainMarker.Auto();
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            double scheduledAt = Time.realtimeSinceStartupAsDouble;
#endif
            int resolution = UnityTerrainHeightmapResolution;
            int alphaRes = GetTerrainAlphamapResolution();
            int terrainStep = chunkSizeUnits / (resolution - 1);
            TerrainJobBuffers buffers = RentTerrainJobBuffers(alphaRes);
            NativeArray<float> heights = buffers.heights;
            NativeArray<float4> alpha0 = buffers.alpha0;
            NativeArray<float4> alpha1 = buffers.alpha1;
            JobHandle heightHandle = default;
            JobHandle alphaHandle = default;
            bool heightScheduled = false;
            bool alphaScheduled = false;

            try
            {
                var heightJob = new BuildTerrainHeightmapJob
                {
                    coord = coord,
                    chunkSize = chunkSizeUnits,
                    sampleStep = terrainStep,
                    resolution = resolution,
                    minHeight = terrainMinHeight,
                    heightRange = terrainHeightRange,
                    noiseP = noiseParams,
                    heights = heights
                };

                var alphaJob = new BuildTerrainAlphamapJob
                {
                    coord = coord,
                    chunkSize = chunkSizeUnits,
                    resolution = alphaRes,
                    noiseP = noiseParams,
                    pal = paletteParams,
                    terrainHeights = heights,
                    heightmapResolution = resolution,
                    heightmapSampleStep = terrainStep,
                    terrainMinHeight = terrainMinHeight,
                    terrainHeightRange = terrainHeightRange,
                    alpha0 = alpha0,
                    alpha1 = alpha1
                };

                heightHandle = heightJob.Schedule(heights.Length, 64);
                heightScheduled = true;
                // Alphamap uses the heightmap for its slope estimate, so schedule it after the canonical height pass.
                alphaHandle = alphaJob.Schedule(alpha0.Length, 64, heightHandle);
                alphaScheduled = true;

                var pendingJob = new PendingJob
                {
                    coord = coord,
                    buffers = buffers,
                    handle = alphaHandle
                };
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                pendingJob.scheduledAt = scheduledAt;
#endif
                return pendingJob;
            }
            catch (Exception scheduleException)
            {
                if (alphaScheduled || heightScheduled)
                {
                    var cleanupJob = new PendingJob
                    {
                        coord = coord,
                        buffers = buffers,
                        handle = alphaScheduled ? alphaHandle : heightHandle,
                        retryAfterCleanup = true
                    };
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                    cleanupJob.scheduledAt = scheduledAt;
#endif

                    if (!TryCompleteTerrainJob(cleanupJob, "Schedule rollback"))
                    {
                        Debug.LogError($"[KAVS] Terrain scheduling failed for chunk {coord.x},{coord.y}; completion is not confirmed, so its buffers are retained in PendingCompletionCleanup.", this);
                        Debug.LogException(scheduleException, this);
                        return cleanupJob;
                    }
                }

                // No scheduled job can access these buffers now; a confirmed completion barrier
                // allows the normal return path. Never release them from a failed Complete().
                ReturnTerrainJobBuffers(buffers);
                throw;
            }
        }

        void FinishTerrain(PendingJob j)
        {
            using var finishSample = FinishTerrainMarker.Auto();
            bool valid = D2(j.coord, lastCenter) <= EffectivePreloadRadius * EffectivePreloadRadius &&
                         !chunkRegistry.ContainsKey(j.coord);
            if (!valid)
            {
                RecordTerrainStaleDrop();
                ReturnTerrainJobBuffers(j.buffers);
                return;
            }

            Chunk ch = null;
            bool buffersTransferred = false;
            try
            {
                // Terrain creation and height upload stay on the main thread. The larger
                // control-map conversion/upload is moved into the budgeted apply queue below.
                ch = RentChunk(j.coord);
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                ch.terrainStagingStartedAt = j.scheduledAt;
#endif
                if (ch.terrainData == null || ch.terrain == null)
                    throw new InvalidOperationException("Unity Terrain chunk was not initialized.");

                if (heightsScratch == null)
                    heightsScratch = new float[UnityTerrainHeightmapResolution, UnityTerrainHeightmapResolution];
                for (int z = 0; z < UnityTerrainHeightmapResolution; z++)
                    for (int x = 0; x < UnityTerrainHeightmapResolution; x++)
                        heightsScratch[z, x] = j.buffers.heights[z * UnityTerrainHeightmapResolution + x];

                if (ch.terrainCollider != null)
                    ch.terrainCollider.enabled = false;

                using (SetHeightsMarker.Auto())
                    ch.terrainData.SetHeightsDelayLOD(0, 0, heightsScratch);

                if (terrainAlphamapApplySet.Contains(j.coord))
                    throw new InvalidOperationException($"Terrain alphamap apply is already queued for chunk {j.coord.x},{j.coord.y}.");

                terrainAlphamapApplyQueue.Add(new PendingTerrainApply
                {
                    coord = j.coord,
                    chunk = ch,
                    buffers = j.buffers,
                    nextRow = 0
                });
                terrainAlphamapApplySet.Add(j.coord);
                buffersTransferred = true;
            }
            catch (Exception exception)
            {
                RecordTerrainRetry();
                terrainAlphamapApplySet.Remove(j.coord);
                if (ch != null) DestroyChunk(ch);
                nextScheduleRetryTime = Time.unscaledTime + 1f;
                QueueTerrain(j.coord);
                Debug.LogError($"[KAVS] Failed to prepare Terrain data for chunk {j.coord.x},{j.coord.y}; retrying.", this);
                Debug.LogException(exception, this);
            }
            finally
            {
                if (!buffersTransferred)
                    ReturnTerrainJobBuffers(j.buffers);
            }
        }

        void PumpTerrainAlphamapApply()
        {
            using var pumpSample = PumpTerrainAlphamapApplyMarker.Auto();
            int radiusSquared = EffectivePreloadRadius * EffectivePreloadRadius;
            int resolution = GetTerrainAlphamapResolution();

            while (terrainAlphamapApplyHead < terrainAlphamapApplyQueue.Count &&
                   HasMainThreadWorkBudget())
            {
                PendingTerrainApply apply = terrainAlphamapApplyQueue[terrainAlphamapApplyHead];
                if (apply == null)
                {
                    RecordTerrainStaleDrop();
                    terrainAlphamapApplyHead++;
                    continue;
                }

                Chunk ch = apply.chunk;
                int2 coord = apply.coord;
                if (ch == null || ch.go == null || !terrainAlphamapApplySet.Contains(coord) ||
                    chunkRegistry.ContainsKey(coord) || D2(coord, lastCenter) > radiusSquared)
                {
                    RecordTerrainStaleDrop();
                    terrainAlphamapApplySet.Remove(coord);
                    ReturnTerrainJobBuffers(apply.buffers);
                    if (ch != null)
                    {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                        ch.terrainStagingStartedAt = 0.0;
#endif
                        if (ch.terrainCollider != null)
                            ch.terrainCollider.enabled = false;
                        if (ch.go != null)
                        {
                            ch.go.SetActive(false);
                            chunkRegistry.ReturnPooled(ch);
                        }
                        else
                        {
                            DestroyChunk(ch);
                        }
                    }
                    terrainAlphamapApplyHead++;
                    continue;
                }

                try
                {
                    ApplyTerrainAlphamapBatch(apply);
                }
                catch (Exception exception)
                {
                    RecordTerrainRetry();
                    terrainAlphamapApplySet.Remove(coord);
                    ReturnTerrainJobBuffers(apply.buffers);
                    DestroyChunk(ch);
                    nextScheduleRetryTime = Time.unscaledTime + 1f;
                    QueueTerrain(coord);
                    Debug.LogError($"[KAVS] Failed to upload Terrain alphamap for chunk {coord.x},{coord.y}; retrying.", this);
                    Debug.LogException(exception, this);
                    terrainAlphamapApplyHead++;
                    continue;
                }

                if (apply.nextRow >= resolution)
                {
                    terrainAlphamapApplySet.Remove(coord);
                    terrainHeightmapSyncSet.Add(coord);
                    terrainHeightmapSyncQueue.Add(ch);
                    ReturnTerrainJobBuffers(apply.buffers);
                    terrainAlphamapApplyHead++;
                }
            }

            if (terrainAlphamapApplyHead >= terrainAlphamapApplyQueue.Count)
            {
                terrainAlphamapApplyQueue.Clear();
                terrainAlphamapApplyHead = 0;
            }
            else if (terrainAlphamapApplyHead >= 16)
            {
                terrainAlphamapApplyQueue.RemoveRange(0, terrainAlphamapApplyHead);
                terrainAlphamapApplyHead = 0;
            }
        }

        void PumpTerrainHeightmapSync()
        {
            using var pumpSample = PumpTerrainHeightmapSyncMarker.Auto();
            int syncBudget = Mathf.Clamp(maxTerrainHeightmapSyncsPerFrame, 1, 4);
            int synced = 0;
            int radiusSquared = EffectivePreloadRadius * EffectivePreloadRadius;
            int visibleRadiusSquared = EffectiveViewRadius * EffectiveViewRadius;

            while (terrainHeightmapSyncHead < terrainHeightmapSyncQueue.Count &&
                   synced < syncBudget && HasMainThreadWorkBudget())
            {
                Chunk ch = terrainHeightmapSyncQueue[terrainHeightmapSyncHead++];
                if (ch == null)
                {
                    RecordTerrainStaleDrop();
                    continue;
                }

                int2 coord = ch.coord;
                if (!terrainHeightmapSyncSet.Remove(coord))
                {
                    RecordTerrainStaleDrop();
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                    ch.terrainStagingStartedAt = 0.0;
#endif
                    // A stale queue entry must never retain or re-publish an already released chunk.
                    if (ch.go != null)
                    {
                        ch.go.SetActive(false);
                        chunkRegistry.ReturnPooled(ch);
                    }
                    continue;
                }

                if (chunkRegistry.ContainsKey(coord) || D2(coord, lastCenter) > radiusSquared)
                {
                    RecordTerrainStaleDrop();
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                    ch.terrainStagingStartedAt = 0.0;
#endif
                    if (ch.terrainCollider != null)
                        ch.terrainCollider.enabled = false;
                    if (ch.go != null)
                    {
                        ch.go.SetActive(false);
                        chunkRegistry.ReturnPooled(ch);
                    }
                    else
                    {
                        DestroyChunk(ch);
                    }
                    continue;
                }

                try
                {
                    using (SyncHeightmapMarker.Auto())
                    {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                        TerrainHeightmapSyncCallsPerFrameCounter.Value++;
#endif
                        ch.terrainData.SyncHeightmap();
                    }
                }
                catch (Exception exception)
                {
                    RecordTerrainRetry();
                    if (ch != null)
                        DestroyChunk(ch);
                    nextScheduleRetryTime = Time.unscaledTime + 1f;
                    QueueTerrain(coord);
                    Debug.LogError($"[KAVS] Failed to synchronize Terrain heightmap for chunk {coord.x},{coord.y}; retrying.", this);
                    Debug.LogException(exception, this);
                    synced++;
                    continue;
                }

                // Publish only after heightmap and alphamap are complete. Chunks outside
                // the visible radius stay inactive but resident in the prepared Terrain set.
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                ch.terrainStagingStartedAt = 0.0;
#endif
                bool visible = D2(coord, lastCenter) <= visibleRadiusSquared;
                // A newly created TerrainCollider defaults to enabled. Keep it disabled before
                // activating the chunk root so chunks outside colliderRadius are never briefly
                // re-enabled for collision and do not request an unnecessary heightfield build.
                if (ch.terrainCollider != null)
                    ch.terrainCollider.enabled = false;
                ch.go.SetActive(visible);
                chunkRegistry.Publish(ch);
                UpdateCollider(ch, lastCenter);
                if (visible)
                {
                    QueueTerrainNeighborsAround(coord, true);
                    if (trees || rocks)
                        QueueProps(coord);
                }
                synced++;
            }

            if (terrainHeightmapSyncHead >= terrainHeightmapSyncQueue.Count)
            {
                terrainHeightmapSyncQueue.Clear();
                terrainHeightmapSyncHead = 0;
            }
        }

        void ApplyTerrainAlphamapBatch(PendingTerrainApply apply)
        {
            using var sample = SetAlphamapsMarker.Auto();
            if (apply == null || apply.chunk == null || apply.chunk.terrainData == null)
                throw new InvalidOperationException("Terrain chunk was destroyed before its alphamap upload completed.");

            TerrainData data = apply.chunk.terrainData;
            int res = data.alphamapResolution;
            int layers = TerrainColor.LayerCount;
            TerrainJobBuffers buffers = apply.buffers;
            if (buffers == null || !buffers.alpha0.IsCreated || !buffers.alpha1.IsCreated ||
                buffers.alphamapResolution != res ||
                buffers.alpha0.Length != res * res ||
                buffers.alpha1.Length != res * res ||
                apply.nextRow < 0 || apply.nextRow >= res)
            {
                throw new InvalidOperationException("Terrain alphamap buffers do not match the target TerrainData resolution.");
            }

            int rows = Mathf.Min(TerrainAlphamapRowsPerBatch, res - apply.nextRow);
            if (alphamapScratch == null ||
                alphamapScratch.GetLength(0) != rows ||
                alphamapScratch.GetLength(1) != res ||
                alphamapScratch.GetLength(2) != layers)
                alphamapScratch = new float[rows, res, layers];

            for (int row = 0; row < rows; row++)
            {
                int sourceRow = apply.nextRow + row;
                for (int x = 0; x < res; x++)
                {
                    int k = sourceRow * res + x;
                    float4 a = buffers.alpha0[k];
                    float4 b = buffers.alpha1[k];
                    alphamapScratch[row, x, 0] = a.x; // GRAS
                    alphamapScratch[row, x, 1] = a.y; // SOIL
                    alphamapScratch[row, x, 2] = a.z; // LIMESTONE
                    alphamapScratch[row, x, 3] = a.w; // SAND
                    alphamapScratch[row, x, 4] = b.x; // SNOW
                }
            }

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            TerrainAlphamapBatchesPerFrameCounter.Value++;
#endif
            data.SetAlphamaps(0, apply.nextRow, alphamapScratch);
            apply.nextRow += rows;
        }

        TerrainJobBuffers RentTerrainJobBuffers(int alphaResolution)
        {
            using var rentSample = RentTerrainJobBuffersMarker.Auto();
            // The pool may contain buffers from a previous platform/quality configuration.
            // Reuse only an exact match; never hand a smaller control map to a larger job.
            while (terrainBufferPool.Count > 0)
            {
                TerrainJobBuffers pooled = terrainBufferPool.Pop();
                if (pooled.alphamapResolution == alphaResolution &&
                    pooled.heights.IsCreated &&
                    pooled.alpha0.IsCreated && pooled.alpha1.IsCreated &&
                    pooled.alpha0.Length == alphaResolution * alphaResolution &&
                    pooled.alpha1.Length == alphaResolution * alphaResolution)
                {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                    TerrainBufferPoolReuseCountCounter.Value++;
#endif
                    return pooled;
                }

                pooled.Dispose();
            }

            var buffers = new TerrainJobBuffers { alphamapResolution = alphaResolution };
            try
            {
                buffers.heights = new NativeArray<float>(
                    UnityTerrainHeightmapResolution * UnityTerrainHeightmapResolution,
                    Allocator.Persistent, NativeArrayOptions.UninitializedMemory);

                int alphaLength = alphaResolution * alphaResolution;
                buffers.alpha0 = new NativeArray<float4>(
                    alphaLength, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                buffers.alpha1 = new NativeArray<float4>(
                    alphaLength, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                TerrainBufferAllocationCountCounter.Value++;
#endif
                return buffers;
            }
            catch
            {
                buffers.Dispose();
                throw;
            }
        }

        void ReturnTerrainJobBuffers(TerrainJobBuffers buffers)
        {
            using var returnSample = ReturnTerrainJobBuffersMarker.Auto();
            if (buffers == null) return;
            if (buffers.alphamapResolution != GetTerrainAlphamapResolution())
            {
                buffers.Dispose();
                return;
            }

            int poolCapacity = Mathf.Clamp(maxTotalJobsInFlight, 1, 24);
            while (terrainBufferPool.Count > poolCapacity)
                terrainBufferPool.Pop().Dispose();

            if (terrainBufferPool.Count < poolCapacity)
                terrainBufferPool.Push(buffers);
            else
                buffers.Dispose();
        }

        // ---------- деревья, кусты, камни ----------

        bool TryCompletePropsJob(PendingProps job, string phase)
        {
            if (job == null) return true;
            if (job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit)
            {
                if (!job.completionRecoveryExhaustedLogged)
                {
                    job.completionRecoveryExhaustedLogged = true;
                    Debug.LogError($"[KAVS] Props completion remains unresolved for chunk {job.coord.x},{job.coord.y} after {job.completionRecoveryAttempts} attempts during {phase}; PropBuffers remain owned and were not returned or disposed.", this);
                }
                return false;
            }

            try
            {
                job.handle.Complete();
                return true;
            }
            catch (Exception exception)
            {
                bool firstFailure = job.state != PendingJobState.PendingCompletionCleanup;
                job.state = PendingJobState.PendingCompletionCleanup;
                job.retryAfterCleanup = true;
                job.completionRecoveryAttempts++;
                nextPropsApplyRetryTime = Time.unscaledTime + 1f;

                bool exhausted = job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit;
                if (firstFailure || exhausted)
                {
                    string outcome = exhausted
                        ? "recovery attempts exhausted; buffers remain owned and were not released"
                        : "retaining buffers and retrying the completion barrier";
                    Debug.LogError($"[KAVS] Props JobHandle.Complete failed for chunk {job.coord.x},{job.coord.y} during {phase} (attempt {job.completionRecoveryAttempts}/{JobCompletionRecoveryAttemptLimit}); {outcome}.", this);
                    Debug.LogException(exception, this);
                }

                if (exhausted)
                    job.completionRecoveryExhaustedLogged = true;
                return false;
            }
        }

        void ReleasePendingPropsJobBuffers(PendingProps job)
        {
            if (job == null || job.buffers == null) return;

            PropBuffers buffers = job.buffers;
            if (job.disposeAfterCleanup)
                buffers.Dispose();
            else
                ReturnPropBuffers(buffers);
            job.buffers = null;
        }

        void FinishPendingPropsCleanup(PendingProps job)
        {
            if (job == null) return;
            int2 coord = job.coord;
            bool queueRetry = job.retryAfterCleanup && isActiveAndEnabled;
            ReleasePendingPropsJobBuffers(job);
            if (queueRetry)
                QueueProps(coord);
        }

        void PumpProps()
        {
            int maxProps = GetJobQuota(1);
            while (Time.unscaledTime >= nextScheduleRetryTime &&
                   Time.unscaledTime >= nextPropsApplyRetryTime &&
                   HasMainThreadWorkBudget() &&
                   propPending.Count < maxProps &&
                   TotalPendingJobs < Mathf.Clamp(maxTotalJobsInFlight, 1, 24) &&
                   propQueueHead < propQueue.Count)
            {
                int2 c = propQueue[propQueueHead];
                if (!chunkRegistry.TryGetValue(c, out var ch) ||
                    ch.go == null || !ch.go.activeSelf ||
                    propPendingSet.Contains(c))
                {
                    propQueueHead++;
                    continue;
                }

                bool wantsIndividualTrees = trees && runtimeTreeKit != null && IsIndividualTreesWanted(c);
                bool treeApplyRetry = ch.treeChunk != null && ch.treeChunk.ApplyFailed;
                bool representationRefresh = ch.hasProps &&
                                             (ch.hasIndividualTrees != wantsIndividualTrees || treeApplyRetry);
                if (ch.hasProps && !representationRefresh && !treeApplyRetry)
                {
                    propQueueHead++;
                    continue;
                }

                PendingProps job;
                try
                {
                    job = ScheduleProps(ch);
                }
                catch (Exception exception)
                {
                    DeferScheduleRetry("Props chunk", exception);
                    break;
                }

                propPending.Add(job);
                propPendingSet.Add(c);
                jobsScheduledThisFrame = true;
                propQueueHead++;
            }

            int applied = 0;
            for (int i = 0; i < propPending.Count &&
                            applied < Mathf.Clamp(maxApplicationsPerSystemPerFrame, 1, 8) &&
                            applicationsThisFrame < Mathf.Clamp(maxTotalApplicationsPerFrame, 1, 24) &&
                            HasMainThreadWorkBudget();)
            {
                PendingProps job = propPending[i];
                if (job.state == PendingJobState.PendingCompletionCleanup &&
                    job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit)
                {
                    // Do not poll an exhausted owner every frame or spend application quota.
                    // A later explicit ClearAll opens the next bounded completion pass.
                    i++;
                    continue;
                }

                if (job.state == PendingJobState.PendingCompletionCleanup)
                {
                    bool recovered;
                    using (CompletePropsJobMarker.Auto())
                        recovered = TryCompletePropsJob(job, "PumpProps cleanup recovery");

                    if (recovered)
                    {
                        propPending.RemoveAt(i);
                        propPendingSet.Remove(job.coord);
                        FinishPendingPropsCleanup(job);
                    }
                    else i++;
                }
                else if (job.handle.IsCompleted)
                {
                    bool completed;
                    using (CompletePropsJobMarker.Auto())
                        completed = TryCompletePropsJob(job, "PumpProps completion");

                    if (completed)
                    {
                        propPending.RemoveAt(i);
                        propPendingSet.Remove(job.coord);
                        FinishProps(job);
                    }
                    else i++;
                }
                else
                {
                    i++;
                    continue;
                }

                applied++;
                applicationsThisFrame++;
            }
        }

        PendingProps ScheduleProps(Chunk ch)
        {
            using var scheduleSample = SchedulePropsMarker.Auto();
            // Keep the vegetation and shade-mask grids identical at every supported spacing.
            int cells = WorldNoise.PropCellsPerChunk(chunkSize, treeSpacing);
            int treeCapacity = cells * cells;
            int cap = treeCapacity * BuildPropsJob.MaxPerCell;
            bool individualTrees = trees && runtimeTreeKit != null && IsIndividualTreesWanted(ch.coord);
            int felledCount = felledTreeIdsSorted.Count;
            int felledCapacity = Mathf.NextPowerOfTwo(Mathf.Max(1, felledCount));
            var buf = RentPropBuffers(cap, treeCapacity, felledCapacity);
            try
            {
                for (int i = 0; i < felledCount; i++)
                    buf.felledIds[i] = felledTreeIdsSorted[i];
                var job = new BuildPropsJob
                {
                    coord = ch.coord,
                    chunkSize = chunkSize,
                    cells = cells,
                    seed = seed,
                    treeDensity = treeDensity,
                    rockDensity = rockDensity,
                    makeTrees = trees,
                    makeRocks = rocks,
                    noiseP = noiseParams,
                    pal = paletteParams,
                    trees = buf.trees,
                    treeInfo = buf.treeInfo,
                    felledIds = buf.felledIds,
                    felledCount = felledCount,
                    vertices = buf.vertices,
                    normals = buf.normals,
                    colors = buf.colors,
                    uvs = buf.uvs,
                    indices = buf.indices,
                    info = buf.info
                };

                // Allocate the owner record before scheduling so there is no allocation window
                // after the Job has acquired the NativeArrays but before an owner can be returned.
                var pendingJob = new PendingProps
                {
                    coord = ch.coord,
                    version = ch.version,
                    individualTrees = individualTrees,
                    felledTreeVersion = felledTreeVersion,
                    buffers = buf
                };
                pendingJob.handle = job.Schedule();
                return pendingJob;
            }
            catch
            {
                // Schedule throws before returning a handle, so no JobHandle owns these arrays.
                ReturnPropBuffers(buf);
                throw;
            }
        }

        void FinishProps(PendingProps j)
        {
            using var sample = FinishPropsMarker.Auto();
            double lim = treeRadius + 1.0;
            bool wantsIndividualTrees = trees && runtimeTreeKit != null &&
                                        IsIndividualTreesWanted(j.coord);
            bool withinInteractiveAnchor = j.individualTrees &&
                                           IsWithinCollisionAnchorArea(j.coord) &&
                                           wantsIndividualTrees;
            if (!chunkRegistry.TryGetValue(j.coord, out var ch) || ch.version != j.version ||
                ch.go == null || !ch.go.activeSelf ||
                (D2(j.coord, lastCenter) > lim * lim && !withinInteractiveAnchor) ||
                j.individualTrees != wantsIndividualTrees ||
                j.felledTreeVersion != felledTreeVersion)
            {
                ReturnPropBuffers(j.buffers);

                // A stale job may finish after this coordinate has already been recycled and rebuilt.
                // Its old queue entry may have been skipped while propPendingSet still contained the coordinate.
                QueueProps(j.coord);
                return;
            }
            bool treeApplyRetry = ch.treeChunk != null && ch.treeChunk.ApplyFailed;
            bool representationRefresh = ch.hasProps &&
                                         (ch.hasIndividualTrees != j.individualTrees || treeApplyRetry);
            try
            {
                float3 info = j.buffers.info[0];
                int count = (int)info.x;
                int treeCount = Mathf.Clamp(j.buffers.treeInfo[0], 0, j.buffers.trees.Length);
                // A tree-mode refresh does not change bushes or rocks. Keep the existing
                // published Props mesh instead of clearing/re-uploading it during the swap.
                if (!representationRefresh && count > 0)
                {
                    EnsurePropObject(ch);
                    var m = ch.propMesh;
                    using (UploadPropsMeshMarker.Auto())
                    {
                        m.Clear(false);
                        using (UploadPropsVerticesMarker.Auto())
                            m.SetVertices(j.buffers.vertices, 0, count);
                        using (UploadPropsNormalsMarker.Auto())
                            m.SetNormals(j.buffers.normals, 0, count);
                        using (UploadPropsColorsMarker.Auto())
                            m.SetColors(j.buffers.colors, 0, count);
                        using (UploadPropsUvsMarker.Auto())
                            m.SetUVs(0, j.buffers.uvs, 0, count);
                        using (UploadPropsIndicesMarker.Auto())
                            m.SetIndices(j.buffers.indices, 0, count, MeshTopology.Triangles, 0, false);
                    }
                    // The largest acacia/oak crowns and clustered boulders can extend
                    // more than 5 m beyond a chunk edge. Include their full generated footprint
                    // so renderer frustum/occlusion culling does not pop edge vegetation.
                    const float propsBoundsPadding = 8f;
                    var b = new Bounds();
                    b.SetMinMax(
                        new Vector3(-propsBoundsPadding, info.y - 1f, -propsBoundsPadding),
                        new Vector3(chunkSize + propsBoundsPadding, info.z + 1f, chunkSize + propsBoundsPadding));
                    m.bounds = b;
                    ch.propGO.SetActive(true);
                }
                else if (!representationRefresh && ch.propGO != null) ch.propGO.SetActive(false);

                bool wantsTreeChunk = trees && runtimeTreeKit != null &&
                                      (treeCount > 0 || ch.treeChunk != null);
                if (wantsTreeChunk)
                    EnsureTreeChunk(ch);

                // Commit the parent Terrain chunk's published props/representation state before
                // EndApply: an empty tree list can complete synchronously inside EndApply.
                ch.hasProps = true;
                ch.hasIndividualTrees = j.individualTrees;
                SetChunkVisualsEnabled(ch, IsChunkVisuallyWanted(ch));

                if (wantsTreeChunk)
                {
                    // Every visible tree now comes from the same baked Tree Kit.
                    // Near chunks use interactive prefab instances; farther chunks batch their
                    // baked impostors into one renderer and keep the old merged prop mesh tree-free.
                    ch.treeChunk.SetTerrainSurface(ch.terrainData, terrainMinHeight, chunkSize);
                    ch.treeChunk.BeginApply(runtimeTreeKit, IsTreeFelled, MarkTreeFelled,
                                             j.individualTrees);
                    for (int i = 0; i < treeCount; i++)
                        ch.treeChunk.Enqueue(j.buffers.trees[i]);

                    // Record the desired collision policy before EndApply. If the tree list is
                    // empty, EndApply commits and activates synchronously; it must see the
                    // parent chunk and collision state as already published.
                    ch.treeChunk.SetCollisionEnabled(j.individualTrees &&
                                                      IsCollisionWanted(ch, lastCenter));
                    ch.treeChunk.EndApply();
                    QueueTreeSpawnApply(ch.treeChunk);
                }
                else if (ch.treeChunk != null)
                {
                    ch.treeChunk.Clear();
                }

                if (ch.treeChunk != null && ch.treeChunk.ApplyFailed)
                {
                    nextPropsApplyRetryTime = Time.unscaledTime + 1f;
                    QueueProps(j.coord);
                }
            }
            catch (Exception exception)
            {
                // A representation-only refresh must not destroy the last published layout.
                // KAVSTreeChunk keeps its previous representation alive until CompleteApply.
                if (!representationRefresh)
                {
                    ch.hasProps = false;
                    if (ch.propMesh != null) ch.propMesh.Clear(false);
                    if (ch.propGO != null) ch.propGO.SetActive(false);
                    if (ch.treeChunk != null) ch.treeChunk.Clear();
                }
                else
                {
                    QueueTreeSpawnApply(ch.treeChunk);
                }

                nextPropsApplyRetryTime = Time.unscaledTime + 1f;
                Debug.LogError($"[KAVS] Failed to apply Props mesh for chunk {j.coord.x},{j.coord.y}; retrying.", this);
                Debug.LogException(exception, this);
                QueueProps(j.coord);
            }
            finally
            {
                ReturnPropBuffers(j.buffers);
            }
        }

        void QueueTerrain(int2 coord)
        {
            if (chunkRegistry.ContainsKey(coord) ||
                pendingSet.Contains(coord) ||
                terrainAlphamapApplySet.Contains(coord) ||
                terrainHeightmapSyncSet.Contains(coord) ||
                D2(coord, lastCenter) > EffectivePreloadRadius * EffectivePreloadRadius)
                return;

            // Failed chunks are retried after the current distance-sorted batch.
            for (int i = queueHead; i < queue.Count; i++)
                if (queue[i].Equals(coord))
                    return;

            queue.Add(coord);
        }

        void QueueProps(int2 coord)
        {
            bool withinVisualPropsRadius = D2(coord, lastCenter) <= treeRadius * treeRadius;
            bool withinInteractiveAnchor = trees && runtimeTreeKit != null &&
                                           IsWithinCollisionAnchorArea(coord) &&
                                           IsIndividualTreesWanted(coord);
            if (!(trees || rocks) ||
                !chunkRegistry.TryGetValue(coord, out var chunk) ||
                chunk.go == null || !chunk.go.activeSelf ||
                propPendingSet.Contains(coord) ||
                (!withinVisualPropsRadius && !withinInteractiveAnchor))
                return;

            bool wantsIndividualTrees = trees && runtimeTreeKit != null && IsIndividualTreesWanted(coord);
            bool treeApplyRetry = chunk.treeChunk != null && chunk.treeChunk.ApplyFailed;
            bool representationRefresh = chunk.hasProps &&
                                         (chunk.hasIndividualTrees != wantsIndividualTrees || treeApplyRetry);
            if (chunk.hasProps && !representationRefresh && !treeApplyRetry)
                return;

            // Avoid accumulating duplicate queue entries when a recycled chunk is retried.
            for (int i = propQueueHead; i < propQueue.Count; i++)
                if (propQueue[i].Equals(coord))
                    return;

            propQueue.Add(coord);
        }

        void EnsurePropObject(Chunk ch)
        {
            if (ch.propGO != null) return;
            using var sample = CreatePropsObjectMarker.Auto();
            var go = new GameObject("Props");
            go.transform.SetParent(ch.go.transform, false);
            if (hideChunksInHierarchy) go.hideFlags = HideFlags.HideInHierarchy;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = activePropsMat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            var mesh = new Mesh { name = "KAVS Props", indexFormat = IndexFormat.UInt16 };
            mesh.MarkDynamic();
            mf.sharedMesh = mesh;
            ch.propGO = go;
            ch.propMesh = mesh;
        }

        void EnsureTreeChunk(Chunk ch)
        {
            if (ch.treeChunk != null)
                return;

            var go = new GameObject("Trees");
            go.transform.SetParent(ch.go.transform, false);
            ch.treeChunk = go.AddComponent<KAVSTreeChunk>();
        }

        void QueueTreeSpawnApply(KAVSTreeChunk chunk)
        {
            if (chunk != null && chunk.HasPending && treeSpawnQueued.Add(chunk))
                treeSpawnQueue.Enqueue(chunk);
        }

        void PumpTreeSpawnQueue()
        {
            using var sample = TreeSpawnPumpMarker.Auto();
            int applied = 0;

            while (treeSpawnQueue.Count > 0 &&
                   applied < MaxTreeSpawnsPerFrame &&
                   HasMainThreadWorkBudget())
            {
                KAVSTreeChunk chunk = treeSpawnQueue.Dequeue();
                if (chunk == null || !chunk.HasPending)
                {
                    treeSpawnQueued.Remove(chunk);
                    continue;
                }

                chunk.PumpOne();
                applied++;

                if (chunk.HasPending)
                    treeSpawnQueue.Enqueue(chunk);
                else
                {
                    treeSpawnQueued.Remove(chunk);
                    if (chunk.ApplyFailed)
                        RetryFailedTreeApply(chunk);
                }
            }
        }

        void RetryFailedTreeApply(KAVSTreeChunk treeChunk)
        {
            if (treeChunk == null)
                return;

            foreach (Chunk chunk in chunkRegistry.Values)
            {
                if (chunk.treeChunk != treeChunk)
                    continue;

                nextPropsApplyRetryTime = Time.unscaledTime + 1f;
                QueueProps(chunk.coord);
                return;
            }
        }

        void ClearProps(Chunk ch)
        {
            using var sample = ClearPropsMarker.Auto();
            ch.hasProps = false;
            ch.hasIndividualTrees = false;
            if (ch.propMesh != null) ch.propMesh.Clear();
            if (ch.propGO != null) ch.propGO.SetActive(false);
            if (ch.treeChunk != null) ch.treeChunk.Clear();
        }

        PropBuffers RentPropBuffers(int cap, int treeCap, int felledCap)
        {
            // Prop buffers can have different capacities after density/spacing/felled-ID changes.
            // Search the small pool instead of disposing a mismatched top entry.
            for (int i = propBufferPool.Count - 1; i >= 0; i--)
            {
                PropBuffers buffer = propBufferPool[i];
                if (buffer.capacity != cap || buffer.treeCapacity != treeCap ||
                    buffer.felledCapacity != felledCap) continue;

                propBufferPool.RemoveAt(i);
                return buffer;
            }

            return new PropBuffers(cap, treeCap, felledCap);
        }

        void ReturnPropBuffers(PropBuffers buffer)
        {
            if (buffer == null) return;

            // Props have a smaller per-system concurrency ceiling than total Terrain + props jobs.
            int poolCapacity = Mathf.Min(
                Mathf.Clamp(maxTotalJobsInFlight, 1, 24),
                Mathf.Max(1, maxJobsInFlight / 2));

            while (propBufferPool.Count > poolCapacity)
            {
                int last = propBufferPool.Count - 1;
                propBufferPool[last].Dispose();
                propBufferPool.RemoveAt(last);
            }

            if (propBufferPool.Count >= poolCapacity)
            {
                buffer.Dispose();
                return;
            }

            propBufferPool.Add(buffer);
        }

        // ---------- чанки Unity Terrain ----------

        Chunk RentChunk(int2 c)
        {
            Chunk ch;
            if (!chunkRegistry.TryTakePooled(out ch))
            {
                var go = new GameObject("Chunk");
                go.transform.SetParent(transform, false);
                if (hideChunksInHierarchy) go.hideFlags = HideFlags.HideInHierarchy;
                ch = new Chunk { go = go };
            }

            try
            {
                // Do not display a blank/reused Terrain while its new heightmap is pending.
                ch.go.SetActive(false);
                float pixelError = GetTerrainPixelError(c, lastCenter);
                if (ch.terrain == null)
                {
                    CreateUnityTerrainSurface(ch, pixelError);
                }
                else
                {
                    // A pooled Terrain may still reference its previous neighbours.
                    // Detach it while the parent chunk is hidden, before assigning a new coordinate.
                    ch.terrain.SetNeighbors(null, null, null, null);
                    ch.terrainGO.SetActive(true);
                    ch.terrainGO.transform.localPosition = new Vector3(0f, terrainMinHeight, 0f);
                    ch.terrain.heightmapPixelError = pixelError;
                    ch.terrain.heightmapMaximumLOD = terrainHeightmapMaximumLOD;
                    ch.terrain.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }

                ch.coord = c;
                ch.version++;
                ch.hasProps = false;
                ch.hasIndividualTrees = false;
                ch.go.name = "Chunk " + c.x + "," + c.y;
                ch.go.transform.localPosition = new Vector3(c.x * chunkSize, 0f, c.y * chunkSize);
                return ch;
            }
            catch
            {
                // A failed pooled/new chunk must not disappear from the pool while retaining
                // a partially-created GameObject, TerrainData or collider.
                DestroyChunk(ch);
                throw;
            }
        }

        void CreateUnityTerrainSurface(Chunk ch, float pixelError)
        {
            using var sample = CreateTerrainSurfaceMarker.Auto();
            var data = new TerrainData();
            GameObject surface = null;
            try
            {
                data.heightmapResolution = UnityTerrainHeightmapResolution;
                data.alphamapResolution = GetTerrainAlphamapResolution();
                data.baseMapResolution = 128;
                data.size = new Vector3(chunkSize, terrainHeightRange, chunkSize);
                data.terrainLayers = terrainMaterialRuntime.Layers;

                surface = Terrain.CreateTerrainGameObject(data);
                // Terrain.CreateTerrainGameObject returns an active Terrain + TerrainCollider.
                // Deactivate it immediately while the streamed heightmap is still uninitialized.
                surface.SetActive(false);
                surface.name = "Terrain";
                surface.transform.SetParent(ch.go.transform, false);
                surface.transform.localPosition = new Vector3(0f, terrainMinHeight, 0f);

                var terrain = surface.GetComponent<Terrain>();
                terrain.heightmapPixelError = pixelError;
                terrain.heightmapMaximumLOD = terrainHeightmapMaximumLOD;
                terrain.basemapDistance = chunkSize * 3f;
                terrain.drawInstanced = true;
                terrain.drawTreesAndFoliage = false;
                terrain.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (terrainMaterialRuntime.TerrainMaterial != null)
                    terrain.materialTemplate = terrainMaterialRuntime.TerrainMaterial;

                var terrainCollider = surface.GetComponent<TerrainCollider>();
                terrainCollider.enabled = false;
                terrainCollider.terrainData = data;
                // Restore the child active state while its parent chunk remains inactive.
                // The renderer can be published later; collision is enabled separately by radius.
                surface.SetActive(true);

                ch.terrainGO = surface;
                ch.terrain = terrain;
                ch.terrainCollider = terrainCollider;
                ch.terrainData = data;
            }
            catch
            {
                if (surface != null) DestroyRuntimeObject(surface);
                DestroyRuntimeObject(data);
                throw;
            }
        }

        void Recycle(int2 c)
        {
            using var sample = RecycleChunkMarker.Auto();
            if (IsWithinCollisionAnchorArea(c)) return;
            if (!chunkRegistry.TryGetValue(c, out var chunk)) return;
            if (chunk.treeChunk != null && chunk.treeChunk.HasFellingTrees) return;
            chunkRegistry.Remove(c);
            chunk.version++;
            ClearProps(chunk);
            if (chunk.terrainCollider != null) chunk.terrainCollider.enabled = false;
            chunk.go.SetActive(false);
            chunkRegistry.ReturnPooled(chunk);
            QueueTerrainNeighborsAround(c, false);
        }

        void UpdateCollider(Chunk ch, int2 center)
        {
            using var sample = UpdateColliderMarker.Auto();
            bool collisionWanted = IsCollisionWanted(ch, center);

            if (ch.treeChunk != null)
                ch.treeChunk.SetCollisionEnabled(collisionWanted);

            if (ch.terrainCollider == null) return;
            if (ch.terrainCollider.enabled != collisionWanted)
                ch.terrainCollider.enabled = collisionWanted;
        }

        void ClearAll(bool releaseTerrainBuffers)
        {
            using var clearSample = ClearAllMarker.Auto();
            // Invalidate any multi-frame refresh before clearing the active dictionary.
            refreshInProgress = false;
            refreshRingOffsetCursor = 0;
            refreshRecycleCursor = 0;
            refreshActiveScanStarted = false;
            refreshActiveScanCompleted = false;
            chunkRegistry.CancelActiveScan();
            tmpKeys.Clear();

            using (ClearAllCompleteJobsMarker.Auto())
            {
                using (ClearAllCompleteTerrainJobsMarker.Auto())
                {
                    for (int i = 0; i < pending.Count;)
                    {
                        PendingJob job = pending[i];

                        // Recovery is bounded per explicit cleanup pass. If a previous pass
                        // exhausted its three attempts, a later ClearAll (for example the
                        // OnEnable rebuild path) opens one new bounded recovery window.
                        if (job.state == PendingJobState.PendingCompletionCleanup &&
                            job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit)
                        {
                            job.completionRecoveryAttempts = 0;
                            job.completionRecoveryExhaustedLogged = false;
                        }

                        job.retryAfterCleanup = true;
                        // An OnDisable disposal request must survive a later ClearAll(false)
                        // rebuild pass if the completion barrier was previously unresolved.
                        job.disposeAfterCleanup |= releaseTerrainBuffers;

                        bool completed = false;
                        while (!completed &&
                               job.completionRecoveryAttempts < JobCompletionRecoveryAttemptLimit)
                        {
                            using (CompleteTerrainJobMarker.Auto())
                                completed = TryCompleteTerrainJob(job, "ClearAll");
                        }

                        if (completed)
                        {
                            pending.RemoveAt(i);
                            pendingSet.Remove(job.coord);
                            ReleasePendingTerrainJobBuffers(job);
                        }
                        else
                        {
                            // Keep the original owner record and its buffers visible to the next
                            // lifecycle pass. Do not clear pendingSet or hand these arrays to the pool.
                            i++;
                        }
                    }
                }

                using (ClearAllCompletePropsJobsMarker.Auto())
                {
                    for (int i = 0; i < propPending.Count;)
                    {
                        PendingProps job = propPending[i];

                        // ClearAll is a terminal disposition for pending Props jobs: completed
                        // buffers are disposed, never returned to the Props reuse pool.
                        if (job.state == PendingJobState.PendingCompletionCleanup &&
                            job.completionRecoveryAttempts >= JobCompletionRecoveryAttemptLimit)
                        {
                            job.completionRecoveryAttempts = 0;
                            job.completionRecoveryExhaustedLogged = false;
                        }

                        job.retryAfterCleanup = false;
                        job.disposeAfterCleanup = true;

                        bool completed = false;
                        while (!completed &&
                               job.completionRecoveryAttempts < JobCompletionRecoveryAttemptLimit)
                        {
                            using (CompletePropsJobMarker.Auto())
                                completed = TryCompletePropsJob(job, "ClearAll");
                        }

                        if (completed)
                        {
                            propPending.RemoveAt(i);
                            propPendingSet.Remove(job.coord);
                            ReleasePendingPropsJobBuffers(job);
                        }
                        else
                        {
                            // ClearAll is terminal, so a later successful completion disposes
                            // this record rather than queueing another generation pass.
                            job.retryAfterCleanup = false;
                            job.disposeAfterCleanup = true;
                            // Keep the original record and PropBuffers rooted in the active owner
                            // collection; never clear the set or Dispose memory still owned by a Job.
                            i++;
                        }
                    }
                }
            }

            using (ClearAllStagingReleaseMarker.Auto())
            {
                // These chunks are not yet in the active registry or its pool; release them before rebuilding.
                for (int i = terrainAlphamapApplyHead; i < terrainAlphamapApplyQueue.Count; i++)
                {
                    PendingTerrainApply apply = terrainAlphamapApplyQueue[i];
                    if (apply == null) continue;
                    ReturnTerrainJobBuffers(apply.buffers);
                    if (apply.chunk != null)
                        DestroyChunk(apply.chunk);
                }
                terrainAlphamapApplyQueue.Clear();
                terrainAlphamapApplySet.Clear();
                terrainAlphamapApplyHead = 0;

                for (int i = terrainHeightmapSyncHead; i < terrainHeightmapSyncQueue.Count; i++)
                {
                    Chunk ch = terrainHeightmapSyncQueue[i];
                    if (ch != null)
                        DestroyChunk(ch);
                }
                terrainHeightmapSyncQueue.Clear();
                terrainHeightmapSyncSet.Clear();
                terrainHeightmapSyncHead = 0;

                while (chunkRegistry.TryTakeAnyActive(out Chunk activeChunk)) DestroyChunk(activeChunk);
                while (chunkRegistry.TryTakePooled(out Chunk pooledChunk)) DestroyChunk(pooledChunk);

            }
            for (int i = 0; i < propBufferPool.Count; i++)
                propBufferPool[i].Dispose();
            propBufferPool.Clear();
            if (releaseTerrainBuffers)
            {
                using var poolReleaseSample = ClearAllTerrainBufferPoolReleaseMarker.Auto();
                while (terrainBufferPool.Count > 0) terrainBufferPool.Pop().Dispose();
            }

            queue.Clear(); queueHead = 0;
            propQueue.Clear(); propQueueHead = 0;
            treeSpawnQueue.Clear();
            treeSpawnQueued.Clear();
            terrainNeighborRefreshQueue.Clear();
            terrainNeighborRefreshSet.Clear();
            terrainNeighborRefreshHead = 0;
            terrainLodRefreshQueue.Clear();
            terrainLodRefreshSet.Clear();
            terrainLodRefreshHead = 0;
            jobsScheduledThisFrame = false;
        }

        void DestroyChunk(Chunk c)
        {
            // Deactivate immediately so renderers/colliders stop participating before deferred Destroy runs.
            if (c.go != null)
                c.go.SetActive(false);

            DestroyRuntimeObject(c.propMesh);
            DestroyRuntimeObject(c.terrainData);
            DestroyRuntimeObject(c.go);
            c.treeChunk = null;
        }

        static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }



    }
}
