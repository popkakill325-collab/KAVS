using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using MicahW.PointGrass;

namespace KAVS.World
{
    /// <summary>
    /// Streams Micah Wilder Point Grass Renderer blades over active InfiniteTerrain chunks.
    /// KAVS owns deterministic placement and chunk lifetime; the vendor owns blade meshes,
    /// Shader Graph shading, procedural instancing and wind deformation.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InfiniteTerrain))]
    public sealed class KavsGrass : MonoBehaviour
    {
        const float ChunkUnloadHysteresis = 16f;
        const int GroundTextureSampleSize = 32;

        static readonly float[] PresetRadius = { 28f, 40f, 55f, 75f };
        static readonly float[] PresetDensity = { 0.5f, 0.7f, 1f, 1.15f };

        static readonly ProfilerMarker ScheduleMarker = new ProfilerMarker("KAVS.PointGrass.Schedule");
        static readonly ProfilerMarker ApplyMarker = new ProfilerMarker("KAVS.PointGrass.Apply");
        static readonly ProfilerMarker UnloadMarker = new ProfilerMarker("KAVS.PointGrass.Unload");
        static readonly ProfilerMarker GroundColorMarker = new ProfilerMarker("KAVS.PointGrass.GroundColorBake");
        static readonly ProfilerMarker TextureCopyMarker = new ProfilerMarker("KAVS.PointGrass.TextureCopy");

        sealed class Pending
        {
            public int2 key;
            public int worldVersion;
            public TerrainData source;
            public Vector3 terrainPosition;
            public JobHandle handle;
            public NativeArray<PointGrassCommon.MeshPoint> points;
            public NativeArray<int> outputCount;
            public Bounds localBounds;
        }

        sealed class Tile
        {
            public int2 key;
            public TerrainData source;
            public Vector3 terrainPosition;
            public GameObject gameObject;
            public PointGrassRenderer renderer;
        }

        InfiniteTerrain terrain;
        KavsPointGrassProfile profile;
        PointGrassWind pointWind;
        bool ownsPointWind;
        Material[] runtimeMaterials;
        Texture boundGroundTexture;
        PointGrassDisplacementManager displacementManager;
        bool ownsDisplacementManager;
        GameObject playerDisplacerObject;
        PointGrassDisplacer playerDisplacer;

        readonly Dictionary<int2, Tile> tiles = new Dictionary<int2, Tile>();
        readonly Dictionary<int2, Pending> pending = new Dictionary<int2, Pending>();
        readonly Queue<Tile> pendingRelease = new Queue<Tile>();
        readonly List<int2> scratch = new List<int2>();
        readonly Dictionary<EntityId, Texture2D> textureCopies = new Dictionary<EntityId, Texture2D>();
        readonly Texture2D[] groundTextureSamples = new Texture2D[TerrainColor.LayerCount];
        readonly Vector2[] groundLayerTileSizes = new Vector2[TerrainColor.LayerCount];
        readonly Vector2[] groundLayerOffsets = new Vector2[TerrainColor.LayerCount];

        int worldVersion = -1;
        int graphicsPreset = -1;
        Matrix4x4 worldMatrix;

        internal int PendingJobCount => pending.Count;

        void OnEnable()
        {
            terrain = GetComponent<InfiniteTerrain>();
            profile = Resources.Load<KavsPointGrassProfile>("KAVSPointGrassProfile");

            if (!SystemInfo.supportsInstancing || SystemInfo.graphicsShaderLevel < 45)
            {
                Debug.LogError("[KAVS Point Grass] The active graphics device does not support procedural instancing / shader model 4.5.", this);
                enabled = false;
                return;
            }

            if (!ValidateProfile())
            {
                enabled = false;
                return;
            }

            PointGrassCommon.FindPropertyIDs();
            EnsureDisplacementManager();
            CreateRuntimeMaterials();
            ConfigureVendorWind();
        }

        void OnDisable()
        {
            Clear(true);
            DestroyPlayerDisplacer();
            ReleaseTextureCopies();
            ReleaseRuntimeMaterials();

            if (ownsDisplacementManager && displacementManager != null)
            {
                displacementManager.enabled = false;
                Destroy(displacementManager);
            }

            displacementManager = null;
            ownsDisplacementManager = false;

            if (ownsPointWind && pointWind != null)
            {
                pointWind.enabled = false;
                Destroy(pointWind);
            }

            pointWind = null;
            ownsPointWind = false;
        }

        bool ValidateProfile()
        {
            if (profile == null)
            {
                Debug.LogError("[KAVS Point Grass] Resources/KAVSPointGrassProfile is missing.", this);
                return false;
            }

            int count = profile.bladeMeshes != null ? profile.bladeMeshes.Length : 0;
            if (count == 0 || profile.bladeMaterials == null ||
                profile.bladeMaterials.Length != count ||
                profile.meshDensityWeights == null ||
                profile.meshDensityWeights.Length != count)
            {
                Debug.LogError("[KAVS Point Grass] The profile must contain matching mesh, material and density arrays.", this);
                return false;
            }

            float weightSum = 0f;
            for (int i = 0; i < count; i++)
            {
                Mesh mesh = profile.bladeMeshes[i];
                Material material = profile.bladeMaterials[i];
                float weight = profile.meshDensityWeights[i];

                if (mesh == null || material == null || material.shader == null ||
                    mesh.subMeshCount < 1 || !material.shader.isSupported)
                {
                    Debug.LogError("[KAVS Point Grass] Blade mesh or supported material shader is missing at index " + i + ".", this);
                    return false;
                }

                if (!IsFinite(weight) || weight < 0f)
                {
                    Debug.LogError("[KAVS Point Grass] Mesh density weight is invalid at index " + i + ".", this);
                    return false;
                }

                weightSum += weight;
            }

            if (weightSum <= 0f ||
                !IsFinite(profile.pointsPerSquareMetre) || profile.pointsPerSquareMetre < 1f || profile.pointsPerSquareMetre > 30f ||
                !IsFinite(profile.densityCutoff) || profile.densityCutoff < 0f || profile.densityCutoff >= 1f ||
                !IsFinite(profile.minimumUpDot) || profile.minimumUpDot < 0.5f || profile.minimumUpDot > 1f ||
                !IsFinite(profile.lengthMapping.x) || !IsFinite(profile.lengthMapping.y) ||
                profile.lengthMapping.x <= 0f || profile.lengthMapping.y < profile.lengthMapping.x ||
                !IsFinite(profile.windScale) || profile.windScale < 0f ||
                !IsFinite(profile.windNoiseRange.x) || !IsFinite(profile.windNoiseRange.y) ||
                profile.windNoiseRange.x >= profile.windNoiseRange.y ||
                !IsFinite(profile.windDirection.x) || !IsFinite(profile.windDirection.y) ||
                !IsFinite(profile.windDirection.z) || profile.windDirection.sqrMagnitude < 0.0001f ||
                !IsFinite(profile.windScroll.x) || !IsFinite(profile.windScroll.y) ||
                !IsFinite(profile.windScroll.z) ||
                !IsFinite(profile.maximumBladeHeight) || profile.maximumBladeHeight <= 0f ||
                !IsFinite(profile.topBrightness) || profile.topBrightness < 1f || profile.topBrightness > 2f ||
                !IsFinite(profile.subsurfaceDistance) || profile.subsurfaceDistance < 0f || profile.subsurfaceDistance > 2f ||
                !IsFinite(profile.subsurfacePower) || profile.subsurfacePower < 0.5f || profile.subsurfacePower > 4f ||
                !IsFinite(profile.lodFadeStart) || profile.lodFadeStart < 0.6f || profile.lodFadeStart > 0.95f ||
                !IsFinite(profile.farBladeWidthScale) || profile.farBladeWidthScale < 1f || profile.farBladeWidthScale > 1.5f ||
                !IsFinite(profile.windBoundsPadding) || profile.windBoundsPadding < 0.5f)
            {
                Debug.LogError("[KAVS Point Grass] Profile density, slope or length settings are invalid.", this);
                return false;
            }

            return true;
        }

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        void CreateRuntimeMaterials()
        {
            runtimeMaterials = new Material[profile.bladeMaterials.Length];
            Texture ground = terrain.GetGrassLayerTexture(TerrainColor.LayerGrass);

            for (int i = 0; i < runtimeMaterials.Length; i++)
            {
                runtimeMaterials[i] = new Material(profile.bladeMaterials[i])
                {
                    name = profile.bladeMaterials[i].name + " (KAVS Runtime)"
                };

                if (ground != null && runtimeMaterials[i].HasProperty("_GroundTex"))
                    runtimeMaterials[i].SetTexture("_GroundTex", ground);

                // Reintroduce the old KAVS visual response through vendor Shader Graph properties:
                // shaded green roots, more saturated sunlit tips and a restrained subsurface tint.
                if (runtimeMaterials[i].HasProperty("_BottomCol"))
                    runtimeMaterials[i].SetColor("_BottomCol", profile.rootTint);
                if (runtimeMaterials[i].HasProperty("_TopCol"))
                    runtimeMaterials[i].SetColor("_TopCol", profile.tipTint);
                if (runtimeMaterials[i].HasProperty("_TopBright"))
                    runtimeMaterials[i].SetFloat("_TopBright", profile.topBrightness);
                if (runtimeMaterials[i].HasProperty("_SubsurfaceCol"))
                    runtimeMaterials[i].SetColor("_SubsurfaceCol", profile.subsurfaceTint);
                if (runtimeMaterials[i].HasProperty("_SubsurfaceDist"))
                    runtimeMaterials[i].SetFloat("_SubsurfaceDist", profile.subsurfaceDistance);
                if (runtimeMaterials[i].HasProperty("_SubsurfacePow"))
                    runtimeMaterials[i].SetFloat("_SubsurfacePow", profile.subsurfacePower);
            }
        }

        void ReleaseRuntimeMaterials()
        {
            if (runtimeMaterials == null)
                return;

            for (int i = 0; i < runtimeMaterials.Length; i++)
                if (runtimeMaterials[i] != null)
                    Destroy(runtimeMaterials[i]);

            runtimeMaterials = null;
            boundGroundTexture = null;
        }

        void SyncGroundMaterial()
        {
            Texture ground = terrain.GetGrassLayerTexture(TerrainColor.LayerGrass);
            if (ground == null || ground == boundGroundTexture || runtimeMaterials == null)
                return;

            for (int i = 0; i < runtimeMaterials.Length; i++)
                if (runtimeMaterials[i] != null && runtimeMaterials[i].HasProperty("_GroundTex"))
                    runtimeMaterials[i].SetTexture("_GroundTex", ground);

            boundGroundTexture = ground;
        }

        void EnsureDisplacementManager()
        {
            displacementManager = PointGrassDisplacementManager.instance;
            if (displacementManager != null)
                return;

            // A disabled manager has already released its buffer and cannot be revived
            // by toggling enabled (its allocation is performed in Awake).
            PointGrassDisplacementManager stale = GetComponent<PointGrassDisplacementManager>();
            if (stale != null)
                Destroy(stale);

            displacementManager = gameObject.AddComponent<PointGrassDisplacementManager>();
            ownsDisplacementManager = displacementManager != null;
        }

        void ConfigureVendorWind()
        {
            pointWind = GetComponent<PointGrassWind>();
            if (pointWind == null)
            {
                pointWind = gameObject.AddComponent<PointGrassWind>();
                ownsPointWind = true;
            }
            else if (!pointWind.enabled)
            {
                pointWind.enabled = true;
            }

            pointWind.windScale = profile.windScale;
            pointWind.noiseRange = profile.windNoiseRange;
            pointWind.windDirection = profile.windDirection;
            pointWind.windScroll = profile.windScroll;
            pointWind.RefreshValues();
        }

        void EnsurePlayerDisplacer()
        {
            if (playerDisplacerObject != null)
                return;

            playerDisplacerObject = new GameObject("KAVS Point Grass Player Displacer");
            playerDisplacerObject.layer = gameObject.layer;
            playerDisplacer = playerDisplacerObject.AddComponent<PointGrassDisplacer>();
            playerDisplacer.localPosition = Vector3.zero;
            playerDisplacer.radius = 0.8f;
            playerDisplacer.strength = 0.9f;
        }

        void DestroyPlayerDisplacer()
        {
            if (playerDisplacerObject == null)
                return;

            playerDisplacerObject.SetActive(false);
            Destroy(playerDisplacerObject);
            playerDisplacerObject = null;
            playerDisplacer = null;
        }

        void UpdatePlayerDisplacer()
        {
            if (terrain.target == null)
            {
                if (playerDisplacer != null)
                    playerDisplacer.strength = 0f;
                return;
            }

            EnsurePlayerDisplacer();

            Vector3 position = terrain.target.position;
            float ground = terrain.SampleHeight(position.x, position.z);

            // The vendor's displacement field is grounded; do not bend grass under a flying player.
            if (position.y - ground > 2.6f)
            {
                playerDisplacer.strength = 0f;
                return;
            }

            position.y = ground + 0.05f;
            playerDisplacerObject.transform.position = position;
            playerDisplacer.strength = 0.9f;
        }

        void LateUpdate()
        {
            PumpTileReleases();

            if (terrain == null || !terrain.isActiveAndEnabled || !terrain.IsGrassSourceReady)
            {
                if (tiles.Count > 0 || pending.Count > 0 || pendingRelease.Count > 0)
                    Clear(false);
                return;
            }

            SyncWorld();
            SyncGroundMaterial();
            UpdatePlayerDisplacer();

            Camera camera = ViewCamera();
            if (camera == null)
                return;

            Unload(camera.transform.position, PresetRadius[graphicsPreset]);
            UpdateTileLod(camera.transform.position, PresetRadius[graphicsPreset]);
        }

        void SyncWorld()
        {
            int currentPreset = Mathf.Clamp(KavsGraphicsSettings.CurrentPreset, 0, PresetRadius.Length - 1);
            Matrix4x4 matrix = transform.localToWorldMatrix;
            bool sourceChanged = terrain.WorldVersion != worldVersion || matrix != worldMatrix;

            if (!sourceChanged && currentPreset == graphicsPreset)
                return;

            Clear(false);
            // Texture copies are valid across graphics-preset changes; only discard them
            // when the Terrain source or world transform actually changes.
            if (sourceChanged)
                ReleaseTextureCopies();

            worldVersion = terrain.WorldVersion;
            graphicsPreset = currentPreset;
            worldMatrix = matrix;
        }

        Camera ViewCamera()
        {
            Camera targetCamera = terrain.target != null ? terrain.target.GetComponent<Camera>() : null;
            return targetCamera != null ? targetCamera : Camera.main;
        }

        /// <summary>Schedules the nearest active Terrain chunk that does not yet have Point Grass.</summary>
        internal bool TryScheduleNext(int maxPendingJobs)
        {
            using var sample = ScheduleMarker.Auto();
            SyncWorld();

            Camera camera = ViewCamera();
            if (camera == null || pending.Count >= Mathf.Max(1, maxPendingJobs))
                return false;

            float chunkSize = Mathf.Max(1f, terrain.chunkSize);
            float radius = PresetRadius[graphicsPreset];
            Vector3 localEye = terrain.transform.InverseTransformPoint(camera.transform.position);
            int2 center = (int2)math.floor(new float2(localEye.x, localEye.z) / chunkSize);
            int reach = Mathf.CeilToInt(radius / chunkSize);

            // Ring order makes the nearest grass chunks publish first.
            for (int ring = 0; ring <= reach; ring++)
            {
                for (int dz = -ring; dz <= ring; dz++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring)
                            continue;

                        int2 key = center + new int2(dx, dz);
                        if (tiles.ContainsKey(key) || pending.ContainsKey(key))
                            continue;

                        TerrainData data = terrain.GetGrassTerrainData(key, out Vector3 terrainPosition);
                        if (data == null)
                            continue;

                        if (NearestDistance(terrainPosition, data.size, camera.transform.position) > radius)
                            continue;

                        Schedule(key, data, terrainPosition);
                        return true;
                    }
                }
            }

            return false;
        }

        void Schedule(int2 key, TerrainData data, Vector3 terrainPosition)
        {
            int heightResolution = data.heightmapResolution;
            int alphaResolution = data.alphamapResolution;
            if (heightResolution < 2 || alphaResolution < 2 || data.alphamapLayers <= 0)
                throw new InvalidOperationException("Point Grass received TerrainData without valid height / alphamap data.");

            float[,] managedHeights = data.GetHeights(0, 0, heightResolution, heightResolution);
            float[,,] alphamaps = data.GetAlphamaps(0, 0, alphaResolution, alphaResolution);
            TerrainLayer[] layers = data.terrainLayers;

            NativeArray<float> heights = default;
            NativeArray<float> grassWeights = default;
            NativeArray<float4> groundColors = default;
            NativeArray<PointGrassCommon.MeshPoint> points = default;
            NativeArray<int> outputCount = default;
            JobHandle handle = default;
            bool jobScheduled = false;

            try
            {
                int heightSampleCount = heightResolution * heightResolution;
                int alphaSampleCount = alphaResolution * alphaResolution;

                heights = new NativeArray<float>(heightSampleCount, Allocator.Persistent);
                grassWeights = new NativeArray<float>(alphaSampleCount, Allocator.Persistent);
                groundColors = new NativeArray<float4>(heightSampleCount, Allocator.Persistent);

                int grassLayer = Mathf.Clamp(TerrainColor.LayerGrass, 0, data.alphamapLayers - 1);
                for (int z = 0; z < alphaResolution; z++)
                    for (int x = 0; x < alphaResolution; x++)
                        grassWeights[z * alphaResolution + x] = alphamaps[z, x, grassLayer];

                using (GroundColorMarker.Auto())
                    BuildGroundColorSamples(data, layers, alphamaps, heightResolution, alphaResolution, groundColors);

                float minimumTerrainHeight = float.MaxValue;
                float maximumTerrainHeight = float.MinValue;
                for (int z = 0; z < heightResolution; z++)
                    for (int x = 0; x < heightResolution; x++)
                    {
                        float normalizedHeight = managedHeights[z, x];
                        heights[z * heightResolution + x] = normalizedHeight;
                        float localHeight = normalizedHeight * data.size.y;
                        minimumTerrainHeight = Mathf.Min(minimumTerrainHeight, localHeight);
                        maximumTerrainHeight = Mathf.Max(maximumTerrainHeight, localHeight);
                    }

                // Candidate capacity includes the steepest supported surface-area expansion.
                // The job applies the corresponding bounded slope probability per accepted point.
                int candidateCount = Mathf.Max(1, Mathf.CeilToInt(
                    data.size.x * data.size.z * profile.pointsPerSquareMetre *
                    PresetDensity[graphicsPreset] / profile.minimumUpDot));

                points = new NativeArray<PointGrassCommon.MeshPoint>(candidateCount, Allocator.Persistent);
                outputCount = new NativeArray<int>(1, Allocator.Persistent);

                float boundsHeight = Mathf.Max(0.01f, maximumTerrainHeight - minimumTerrainHeight);
                Bounds localBounds = new Bounds(
                    new Vector3(data.size.x * 0.5f,
                        (minimumTerrainHeight + maximumTerrainHeight) * 0.5f,
                        data.size.z * 0.5f),
                    new Vector3(data.size.x, boundsHeight, data.size.z));
                uint seed = math.hash(new int3(key.x, key.y, terrain.seed)) | 1u;

                handle = new BuildPointGrassTileJob
                {
                    heights = heights,
                    grassWeights = grassWeights,
                    groundColors = groundColors,
                    points = points,
                    outputCount = outputCount,
                    heightResolution = heightResolution,
                    alphaResolution = alphaResolution,
                    candidateCount = candidateCount,
                    terrainSize = new float3(data.size.x, data.size.y, data.size.z),
                    densityCutoff = profile.densityCutoff,
                    minimumUpDot = profile.minimumUpDot,
                    lengthMapping = new float2(profile.lengthMapping.x, profile.lengthMapping.y),
                    seed = seed
                }.Schedule();

                jobScheduled = true;
                pending.Add(key, new Pending
                {
                    key = key,
                    worldVersion = worldVersion,
                    source = data,
                    terrainPosition = terrainPosition,
                    handle = handle,
                    points = points,
                    outputCount = outputCount,
                    localBounds = localBounds
                });
            }
            catch
            {
                if (jobScheduled)
                {
                    try { handle.Complete(); }
                    finally
                    {
                        if (points.IsCreated) points.Dispose();
                        if (outputCount.IsCreated) outputCount.Dispose();
                    }
                }
                else
                {
                    if (heights.IsCreated) heights.Dispose();
                    if (grassWeights.IsCreated) grassWeights.Dispose();
                    if (groundColors.IsCreated) groundColors.Dispose();
                    if (points.IsCreated) points.Dispose();
                    if (outputCount.IsCreated) outputCount.Dispose();
                }

                throw;
            }
        }

        void BuildGroundColorSamples(
            TerrainData data,
            TerrainLayer[] layers,
            float[,,] alphamaps,
            int heightResolution,
            int alphaResolution,
            NativeArray<float4> destination)
        {
            int layerCount = Mathf.Min(
                TerrainColor.LayerCount,
                Mathf.Min(data.alphamapLayers, layers != null ? layers.Length : 0));

            for (int i = 0; i < layerCount; i++)
            {
                TerrainLayer layer = layers[i];
                groundTextureSamples[i] = layer != null ? GetTextureCopy(layer.diffuseTexture) : null;
                groundLayerTileSizes[i] = layer != null
                    ? new Vector2(Mathf.Max(0.001f, layer.tileSize.x), Mathf.Max(0.001f, layer.tileSize.y))
                    : Vector2.one;
                groundLayerOffsets[i] = layer != null ? layer.tileOffset : Vector2.zero;
            }

            for (int z = 0; z < heightResolution; z++)
            {
                float v = z / (float)(heightResolution - 1);
                int alphaZ = Mathf.Clamp(Mathf.FloorToInt(v * (alphaResolution - 1)), 0, alphaResolution - 1);
                float localZ = v * data.size.z;

                for (int x = 0; x < heightResolution; x++)
                {
                    float u = x / (float)(heightResolution - 1);
                    int alphaX = Mathf.Clamp(Mathf.FloorToInt(u * (alphaResolution - 1)), 0, alphaResolution - 1);
                    float localX = u * data.size.x;
                    Color blended = Color.black;

                    for (int layerIndex = 0; layerIndex < layerCount; layerIndex++)
                    {
                        Texture2D texture = groundTextureSamples[layerIndex];
                        if (texture == null)
                            continue;

                        float weight = alphamaps[alphaZ, alphaX, layerIndex];
                        if (weight <= 0.0001f)
                            continue;

                        Vector2 uv = new Vector2(
                            localX / groundLayerTileSizes[layerIndex].x + groundLayerOffsets[layerIndex].x,
                            localZ / groundLayerTileSizes[layerIndex].y + groundLayerOffsets[layerIndex].y);
                        blended += texture.GetPixelBilinear(uv.x, uv.y) * weight;
                    }

                    if (blended.maxColorComponent <= 0.001f)
                        blended = Color.white;

                    destination[z * heightResolution + x] = new float4(
                        blended.r, blended.g, blended.b, blended.a);
                }
            }
        }

        Texture2D GetTextureCopy(Texture2D source)
        {
            if (source == null)
                return null;

            EntityId id = source.GetEntityId();
            if (textureCopies.TryGetValue(id, out Texture2D cached) && cached != null)
                return cached;

            using var sample = TextureCopyMarker.Auto();
            const int size = GroundTextureSampleSize;
            RenderTexture temporary = RenderTexture.GetTemporary(
                size, size, 0, RenderTextureFormat.Default, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            Texture2D copy = null;

            try
            {
                Graphics.Blit(source, temporary);
                RenderTexture.active = temporary;
                copy = new Texture2D(size, size, TextureFormat.RGB24, false)
                {
                    name = source.name + " (Point Grass Sample)"
                };
                copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                copy.Apply(false, false);
                textureCopies[id] = copy;
                return copy;
            }
            catch
            {
                if (copy != null)
                    Destroy(copy);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
        }

        /// <summary>Publishes one completed tile into the vendor renderer and transfers the GPU draw ownership.</summary>
        internal bool TryApplyNext()
        {
            Pending ready = null;
            foreach (Pending item in pending.Values)
            {
                if (!item.handle.IsCompleted)
                    continue;

                ready = item;
                break;
            }

            if (ready == null)
                return false;

            using var sample = ApplyMarker.Auto();
            pending.Remove(ready.key);

            GameObject go = null;
            bool published = false;
            try
            {
                ready.handle.Complete();

                if (ready.worldVersion != worldVersion)
                    return true;

                TerrainData current = terrain.GetGrassTerrainData(ready.key, out Vector3 currentPosition);
                if (current != ready.source ||
                    (currentPosition - ready.terrainPosition).sqrMagnitude > 0.0001f)
                    return true;

                Camera camera = ViewCamera();
                if (camera == null ||
                    NearestDistance(ready.terrainPosition, ready.source.size, camera.transform.position) >
                    PresetRadius[graphicsPreset] + ChunkUnloadHysteresis)
                    return true;

                // Cache empty chunks as resident too; otherwise a fully non-grass chunk would
                // be scheduled again every frame and repeatedly read the same TerrainData.
                if (ready.outputCount[0] <= 0)
                {
                    tiles.Add(ready.key, new Tile
                    {
                        key = ready.key,
                        source = ready.source,
                        terrainPosition = ready.terrainPosition
                    });
                    published = true;
                    return true;
                }

                go = new GameObject("Point Grass " + ready.key.x + " " + ready.key.y);
                go.layer = gameObject.layer;
                go.transform.position = ready.terrainPosition;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                go.SetActive(false);

                PointGrassRenderer renderer = go.AddComponent<PointGrassRenderer>();
                renderer.externalPointSource = true;

                bool configured = renderer.SetExternalPointData(
                    profile.bladeMeshes,
                    runtimeMaterials,
                    profile.meshDensityWeights,
                    ready.points,
                    ready.outputCount[0],
                    ready.localBounds);

                if (!configured)
                    return true;

                renderer.SetBladeWidthScale(1f);
                renderer.SetBoundingBoxOffset(new Bounds(
                    Vector3.zero,
                    new Vector3(
                        profile.windBoundsPadding * 2f,
                        profile.maximumBladeHeight + profile.windBoundsPadding,
                        profile.windBoundsPadding * 2f)));

                go.SetActive(true);
                tiles.Add(ready.key, new Tile
                {
                    key = ready.key,
                    source = ready.source,
                    terrainPosition = ready.terrainPosition,
                    gameObject = go,
                    renderer = renderer
                });
                published = true;
            }
            catch (Exception exception)
            {
                Debug.LogError("[KAVS Point Grass] Failed to publish streamed Terrain chunk " +
                    ready.key.x + "," + ready.key.y + ".", this);
                Debug.LogException(exception, this);
                throw;
            }
            finally
            {
                if (!published && go != null)
                {
                    go.SetActive(false);
                    Destroy(go);
                }

                if (ready.points.IsCreated) ready.points.Dispose();
                if (ready.outputCount.IsCreated) ready.outputCount.Dispose();
            }

            return true;
        }

        void Unload(Vector3 eye, float radius)
        {
            using var sample = UnloadMarker.Auto();
            scratch.Clear();

            foreach (KeyValuePair<int2, Tile> pair in tiles)
            {
                Tile tile = pair.Value;
                TerrainData current = terrain.GetGrassTerrainData(tile.key, out Vector3 currentPosition);
                if (current != tile.source ||
                    (currentPosition - tile.terrainPosition).sqrMagnitude > 0.0001f ||
                    NearestDistance(tile.terrainPosition, tile.source.size, eye) > radius + ChunkUnloadHysteresis)
                    scratch.Add(pair.Key);
            }

            for (int i = 0; i < scratch.Count; i++)
            {
                if (!tiles.TryGetValue(scratch[i], out Tile tile))
                    continue;

                tiles.Remove(scratch[i]);
                if (tile.gameObject == null)
                    continue; // An empty processed chunk owns no renderer or GPU resources.

                // Remove draw submissions immediately; release the vendor ComputeBuffers
                // one renderer per frame to bound chunk-transition cleanup cost.
                if (tile.renderer != null)
                    tile.renderer.SetPointLODFactor(0f);
                pendingRelease.Enqueue(tile);
            }
        }

        void PumpTileReleases()
        {
            if (pendingRelease.Count == 0)
                return;

            DestroyTile(pendingRelease.Dequeue());
        }

        void UpdateTileLod(Vector3 eye, float radius)
        {
            foreach (Tile tile in tiles.Values)
            {
                if (tile.renderer == null || tile.source == null)
                    continue;

                float distance = NearestDistance(tile.terrainPosition, tile.source.size, eye);
                // Hold full visual density through most of the playable radius. The previous
                // 0.55 start point thinned the field too early and made distant grass look sparse.
                float fadeStart = radius * profile.lodFadeStart;
                float fadeEnd = radius + ChunkUnloadHysteresis;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeStart, fadeEnd, distance));
                tile.renderer.SetPointLODFactor(Mathf.Lerp(1f, 0f, t));
                // Slightly widen surviving blades as density fades; this is a coverage LOD,
                // not a substitute for a future lower-triangle mesh LOD.
                tile.renderer.SetBladeWidthScale(Mathf.Lerp(1f, profile.farBladeWidthScale, t));
            }
        }

        static float NearestDistance(Vector3 origin, Vector3 size, Vector3 point)
        {
            Vector2 min = new Vector2(origin.x, origin.z);
            Vector2 max = min + new Vector2(size.x, size.z);
            Vector2 p = new Vector2(point.x, point.z);
            Vector2 nearest = new Vector2(
                Mathf.Clamp(p.x, min.x, max.x),
                Mathf.Clamp(p.y, min.y, max.y));
            return Vector2.Distance(p, nearest);
        }

        void Clear(bool immediate)
        {
            foreach (Pending item in pending.Values)
                DisposePending(item);
            pending.Clear();

            foreach (Tile tile in tiles.Values)
            {
                if (tile.gameObject == null)
                    continue;

                if (immediate)
                    DestroyTile(tile);
                else
                {
                    if (tile.renderer != null)
                        tile.renderer.SetPointLODFactor(0f);
                    pendingRelease.Enqueue(tile);
                }
            }
            tiles.Clear();

            if (immediate)
            {
                // Component teardown releases everything synchronously; normal streaming
                // and world rebuilds drain this queue one renderer per frame.
                while (pendingRelease.Count > 0)
                    DestroyTile(pendingRelease.Dequeue());
            }

            scratch.Clear();
        }

        void DisposePending(Pending item)
        {
            try
            {
                item.handle.Complete();
            }
            catch (Exception exception)
            {
                Debug.LogError("[KAVS Point Grass] Job failed while clearing tile " +
                    item.key.x + "," + item.key.y + ".", this);
                Debug.LogException(exception, this);
            }
            finally
            {
                if (item.points.IsCreated) item.points.Dispose();
                if (item.outputCount.IsCreated) item.outputCount.Dispose();
            }
        }

        void DestroyTile(Tile tile)
        {
            if (tile == null || tile.gameObject == null)
                return;

            tile.gameObject.SetActive(false);
            Destroy(tile.gameObject);
        }

        void ReleaseTextureCopies()
        {
            foreach (Texture2D copy in textureCopies.Values)
                if (copy != null)
                    Destroy(copy);
            textureCopies.Clear();
        }
    }
}
