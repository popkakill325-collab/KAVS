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
    /// Бесконечный low-poly мир: рельеф вокруг игрока с уровнями детализации,
    /// деревья, камни и независимая поверхность моря. Повесь на пустой объект в начале координат (scale 1),
    /// назначь Target (камера/игрок).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InfiniteLowPolyTerrain : MonoBehaviour
    {
        [Header("Следить за")]
        public Transform target;
        [Tooltip("Если цель стартует под землёй — поднять её над рельефом")]
        public bool liftTargetAboveGround = true;

        [Header("Чанки и детализация")]
        [Tooltip("Размер родительского чанка рельефа.")]
        [Min(64f)] public float chunkSize = 64f;

        [Header("Рендер поверхности")]
        [Tooltip("Использовать Unity Terrain с общей картой высот 65×65. Отключение возвращает прежний mesh/LOD renderer.")]
        public bool useUnityTerrain = true;
        [Range(1f, 20f)] public float terrainHeightmapPixelError = 4f;
        [Tooltip("Желаемый шаг сетки в метрах. Для чанка 64 м выбираются целочисленные шаги 1, 2 или 4 м; все пять LOD остаются вложенными.")]
        [Range(1f, 4f)] public float quadSize = 1f;
        [Tooltip("Радиус прорисовки в чанках по 64 м; LOD 4 закрывает внешнее кольцо.")]
        [Range(2, 24)] public int viewRadius = 22;
        [Tooltip("Потолок радиуса прорисовки (в чанках) в режиме Unity Terrain. Каждый тайл — отдельный Terrain с картой высот, alphamap и коллайдером, а LOD у них нет, поэтому большой радиус дорог. Поле viewRadius не меняется.")]
        [Range(2, 24)] public int terrainViewRadiusLimit = 10;
        [Range(0, 4)] public int unloadMargin = 2;
        [Tooltip("Внешние радиусы колец LOD в чанках. LOD 0 при радиусе 1.5 покрывает центральные 3×3 чанка.")]
        public float lodRadius0 = 1.5f;
        public float lodRadius1 = 6f;
        public float lodRadius2 = 11f;
        public float lodRadius3 = 16.5f;
        [Range(1, 16)] public int maxJobsInFlight = 8;
        [Tooltip("Общий лимит Jobs для поверхности и объектов.")]
        [Range(1, 24)] public int maxTotalJobsInFlight = 12;
        [Range(1, 8)] public int maxMeshesPerFrame = 3;
        [Tooltip("Общий лимит применений готовых мешей за кадр для всех подсистем.")]
        [Range(1, 24)] public int maxMeshApplicationsPerFrame = 8;
        [Tooltip("Квадратный радиус мгновенной загрузки в чанках: 1 = центральные 3×3 чанка.")]
        [Range(0, 6)] public int immediateRadius = 1;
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
        [Range(3f, 14f)] public float treeSpacing = 5.5f;
        [Range(0f, 1f)] public float treeDensity = 0.8f;
        [Tooltip("Сила покачивания на ветру")]
        [Range(0f, 1.5f)] public float treeSway = 0.35f;

        [Header("Камни и валуны")]
        public bool rocks = true;
        [Range(0f, 1f)] public float rockDensity = 0.6f;

        [Header("Внешний вид")]
        public TerrainPalette palette = new TerrainPalette();
        public Shader shader;
        public Shader waterShader;
        [Tooltip("Необязательно: свои материалы (Tools → LowPoly Terrain → Create Materials создаёт их в проекте)")]
        public Material terrainMaterial;
        public Material waterMaterial;
        [Tooltip("Необязательно: своя текстура деталей вместо процедурной")]
        public Texture2D detailTexture;
        public bool castShadows = true;

        [Header("Море")]
        public bool water = true;
        public Color waterColor = new Color(0.16f, 0.50f, 0.72f, 0.74f);

        [Header("Туман")]
        public bool setupFog = true;
        public Color fogColor = new Color(0.72f, 0.84f, 0.95f);
        public bool tintCameraBackground = true;

        sealed class Chunk
        {
            public int2 coord;
            public int version;
            public int lod;
            public int stitch;            // сшивка границ с более грубыми соседями (3 бита на сторону)
            public GameObject go;
            public Mesh mesh;
            public MeshCollider collider;
            public bool hasProps;
            public GameObject propGO;
            public Mesh propMesh;
            public MeshRenderer renderer;
            public GameObject terrainGO;
            public Terrain terrain;
            public TerrainCollider terrainCollider;
            public TerrainData terrainData;
            public float minY, maxY;
        }
        sealed class PendingJob
        {
            public int2 coord; public int lod; public int stitch; public bool relod; public int version;
            public JobHandle handle;
            public ChunkBuffers buffers;
            public NativeArray<float> terrainHeights;
            public NativeArray<float4> terrainAlpha0, terrainAlpha1;
            public bool isTerrain;
        }
        sealed class PendingProps { public int2 coord; public int version; public JobHandle handle; public PropBuffers buffers; }

        readonly Dictionary<int2, Chunk> active = new Dictionary<int2, Chunk>();
        readonly List<PendingJob> pending = new List<PendingJob>();
        readonly HashSet<int2> pendingSet = new HashSet<int2>();
        readonly HashSet<int2> relodSet = new HashSet<int2>();
        readonly Stack<Chunk> chunkPool = new Stack<Chunk>();
        readonly Stack<ChunkBuffers> bufferPool = new Stack<ChunkBuffers>();
        readonly List<int2> ringOffsets = new List<int2>();
        readonly List<int2> queue = new List<int2>();
        readonly List<int2> relodQueue = new List<int2>();
        readonly List<int2> tmpKeys = new List<int2>();
        int queueHead, relodHead;
        bool relodUnsorted;
        IComparer<int2> relodOrder;
        int meshApplicationsThisFrame;
        int pumpRotation;
        int jobBudgetRotation;

        // сшивка границ между LOD
        readonly HashSet<int2> stitchCheck = new HashSet<int2>();
        readonly List<int2> stitchTmp = new List<int2>();

        readonly List<PendingProps> propPending = new List<PendingProps>();
        readonly HashSet<int2> propPendingSet = new HashSet<int2>();
        readonly Stack<PropBuffers> propBufferPool = new Stack<PropBuffers>();
        readonly List<int2> propQueue = new List<int2>();
        int propQueueHead;

        float lod0Radius, lod1Radius, lod2Radius, lod3Radius;

        const int UnityTerrainHeightmapResolution = 65;
        /// <summary>Тексель alphamap на метр: 64 текселя на чанк 64 м. Степень двойки, как требует Unity.</summary>
        const int UnityTerrainAlphamapResolution = 64;

        NoiseParams noiseParams;
        PaletteParams paletteParams;
        int lod0Res, lod0SampleStep, chunkSizeUnits, terrainCap;
        float terrainMinHeight, terrainHeightRange;
        Material runtimeTerrainMat, runtimeWaterMat;
        Material runtimeUnityTerrainMaterial;
        Material activeTerrainMat, activeWaterMat;
        Texture2D runtimeDetail;
        Texture2D[] runtimeTerrainLayerTextures;
        TerrainLayer[] runtimeTerrainLayers;
        float[,,] alphamapScratch;
        GameObject waterGO;
        int2 lastCenter;
        bool requestRebuild = true, first = true;

        public int ActiveChunks => active.Count;

        /// <summary>Верхняя граница радиуса прорисовки для текущего режима поверхности.</summary>
        public int MaxViewRadius => useUnityTerrain ? Mathf.Min(24, terrainViewRadiusLimit) : 24;

        /// <summary>Радиус, по которому реально грузятся чанки: viewRadius в пределах MaxViewRadius.</summary>
        public int EffectiveViewRadius => Mathf.Clamp(viewRadius, 2, MaxViewRadius);

        /// <summary>Высота рельефа в мировой точке — для спавна объектов.</summary>
        public float SampleHeight(float worldX, float worldZ)
        {
            // Generated meshes and the canonical grid live in this component's local frame.
            Vector3 local = transform.InverseTransformPoint(new Vector3(worldX, transform.position.y, worldZ));
            float localHeight = WorldField.Height(local.x, local.z, noiseParams);
            return transform.TransformPoint(new Vector3(local.x, localHeight, local.z)).y;
        }

        [ContextMenu("Rebuild")]
        public void Rebuild() { requestRebuild = true; }

        [ContextMenu("Random Seed")]
        public void RandomSeed() { seed = UnityEngine.Random.Range(1, 1000000); Rebuild(); }

        void OnEnable() { requestRebuild = true; }

        void OnDisable()
        {
            ClearAll();
            DestroyWater();
            if (runtimeTerrainMat) Destroy(runtimeTerrainMat);
            if (runtimeWaterMat) Destroy(runtimeWaterMat);
            if (runtimeDetail) Destroy(runtimeDetail);
            if (runtimeUnityTerrainMaterial) Destroy(runtimeUnityTerrainMaterial);
            DestroyTerrainLayers();
        }

        void OnValidate()
        {
            chunkSize = Mathf.Max(WorldGrid.DefaultChunkSize, Mathf.Round(chunkSize / WorldGrid.DefaultChunkSize) * WorldGrid.DefaultChunkSize);
            NormalizeLodSettings();
            if (Application.isPlaying && isActiveAndEnabled) requestRebuild = true;
        }

        /// <summary>
        /// Считает рабочие радиусы LOD. Поля инспектора не перезаписываются, поэтому пресеты детализации
        /// сохраняются при смене дальности. Радиус за пределом viewRadius значит, что более грубого кольца нет.
        /// </summary>
        void NormalizeLodSettings()
        {
            viewRadius = Mathf.Clamp(viewRadius, 2, 24);
            lod0Radius = Mathf.Clamp(lodRadius0, 1.5f, EffectiveViewRadius);
            lod1Radius = Mathf.Max(lodRadius1, lod0Radius + 1f);
            lod2Radius = Mathf.Max(lodRadius2, lod1Radius + 1f);
            lod3Radius = Mathf.Max(lodRadius3, lod2Radius + 1f);
        }

        void LateUpdate()
        {
            if (target == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                target = cam.transform;
            }

            if (requestRebuild)
            {
                requestRebuild = false;
                ClearAll();
                Setup();
                first = true;
            }

            if (first && liftTargetAboveGround) LiftTarget();

            int2 c = WorldToChunk(target.position);
            if (first || !c.Equals(lastCenter))
            {
                lastCenter = c;
                RefreshWanted(c);
                if (first) { first = false; BuildImmediate(); }
            }

            if (!useUnityTerrain) CheckStitch();
            meshApplicationsThisFrame = 0;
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
            pumpRotation = (pumpRotation + 1) % 2;
            jobBudgetRotation = (jobBudgetRotation + 1) % 2;
            UpdateWater();
        }

        // ---------- setup ----------

        int ResForLod(int lod) { return Mathf.Max(1, lod0Res >> lod); }

        void Setup()
        {
            NormalizeLodSettings();
            noiseParams = shape.ToParams(seed);
            paletteParams = palette.ToParams();

            // Keep chunk bounds integral even when Setup is triggered outside the Inspector.
            chunkSize = Mathf.Max(WorldGrid.DefaultChunkSize,
                Mathf.Round(chunkSize / WorldGrid.DefaultChunkSize) * WorldGrid.DefaultChunkSize);
            chunkSizeUnits = Mathf.RoundToInt(chunkSize);
            lod0Res = WorldGrid.ResolveSurfaceResolution(chunkSizeUnits, quadSize, out lod0SampleStep);
            terrainCap = 6 * lod0Res * lod0Res;
            if (useUnityTerrain) SetupUnityTerrain();

            ringOffsets.Clear();
            int r = EffectiveViewRadius;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                    if (dx * dx + dz * dz <= r * r) ringOffsets.Add(new int2(dx, dz));
            ringOffsets.Sort((a, b) => (a.x * a.x + a.y * a.y).CompareTo(b.x * b.x + b.y * b.y));

            if (shader == null) shader = Shader.Find("LowPoly/Surface");
            if (waterShader == null) waterShader = Shader.Find("LowPoly/Water");

            if (runtimeDetail == null && detailTexture == null) runtimeDetail = ProceduralDetail.Create();
            Texture2D detail = detailTexture != null ? detailTexture : runtimeDetail;

            if (terrainMaterial != null) activeTerrainMat = terrainMaterial;
            else
            {
                if (runtimeTerrainMat == null) runtimeTerrainMat = MakeMaterial("LowPoly Terrain", shader);
                runtimeTerrainMat.SetFloat("_Sway", treeSway);
                activeTerrainMat = runtimeTerrainMat;
            }
            if (activeTerrainMat.HasProperty("_DetailTex") && activeTerrainMat.GetTexture("_DetailTex") == null)
                activeTerrainMat.SetTexture("_DetailTex", detail);

            if (waterMaterial != null) activeWaterMat = waterMaterial;
            else
            {
                if (runtimeWaterMat == null) runtimeWaterMat = MakeMaterial("LowPoly Water", waterShader);
                runtimeWaterMat.SetColor("_BaseColor", waterColor);
                runtimeWaterMat.SetColor("_FresnelColor", fogColor);
                activeWaterMat = runtimeWaterMat;
            }

            ConfigureWaterFeatures();
            DestroyWater();
            if (water) CreateWater();
            ConfigureFog();
        }

        void SetupUnityTerrain()
        {
            float oceanDepth = Mathf.Max(2f, shape.oceanDepth);
            float landLow = Mathf.Min(shape.plainsHeight * 0.3f, shape.plainsHeight * 1.15f);
            float landHigh = Mathf.Max(shape.plainsHeight * 0.3f, shape.plainsHeight * 1.15f);
            float baseMin = Mathf.Min(-oceanDepth, landLow);
            float baseMax = Mathf.Max(-1.2f, landHigh);
            float roll = Mathf.Max(Mathf.Abs(shape.plainsRoll), Mathf.Abs(shape.hillHeight));
            float mountainMin = Mathf.Min(0f, shape.mountainHeight);
            float mountainMax = Mathf.Max(0f, shape.mountainHeight);
            float bump = Mathf.Abs(shape.bumpHeight);
            float terraceDrop = Mathf.Max(0f, shape.terraceStep) * Mathf.Clamp01(shape.terraceStrength);

            // One shared vertical range is mandatory: per-chunk normalization would create edge cliffs.
            terrainMinHeight = baseMin - roll + mountainMin - bump - terraceDrop - 1f;
            float terrainMaxHeight = baseMax + roll + mountainMax + bump + 1f;
            terrainHeightRange = Mathf.Max(1f, terrainMaxHeight - terrainMinHeight);

            // Восемь слоёв палитры, каждый однотонный. Веса по тексельно задаёт BuildTerrainAlphamapJob.
            // paletteParams уже переведена в рабочее цветовое пространство, поэтому текстуры линейные (без sRGB).
            if (runtimeTerrainLayers == null)
            {
                runtimeTerrainLayers = new TerrainLayer[TerrainColor.LayerCount];
                runtimeTerrainLayerTextures = new Texture2D[TerrainColor.LayerCount];
            }
            for (int i = 0; i < TerrainColor.LayerCount; i++)
            {
                if (runtimeTerrainLayerTextures[i] == null)
                {
                    runtimeTerrainLayerTextures[i] = new Texture2D(1, 1, TextureFormat.RGBA32, false, true)
                    {
                        name = "KAVS Terrain Layer " + i,
                        wrapMode = TextureWrapMode.Repeat,
                        filterMode = FilterMode.Bilinear
                    };
                }
                float3 lc = TerrainColor.LayerColor(i, paletteParams);
                runtimeTerrainLayerTextures[i].SetPixel(0, 0, new Color(lc.x, lc.y, lc.z, 1f));
                runtimeTerrainLayerTextures[i].Apply(false, false);

                if (runtimeTerrainLayers[i] == null)
                    runtimeTerrainLayers[i] = new TerrainLayer { name = "KAVS Terrain Layer " + i };
                runtimeTerrainLayers[i].diffuseTexture = runtimeTerrainLayerTextures[i];
                runtimeTerrainLayers[i].tileSize = new Vector2(chunkSize, chunkSize);
            }

            if (runtimeUnityTerrainMaterial == null)
            {
                Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
                if (terrainShader != null)
                    runtimeUnityTerrainMaterial = new Material(terrainShader) { name = "KAVS Unity Terrain" };
            }
        }

        /// <summary>Обновляет связи Terrain у чанка и четырёх соседей.</summary>
        void RefreshTerrainNeighborsAround(int2 c)
        {
            RefreshTerrainNeighbors(c);
            RefreshTerrainNeighbors(new int2(c.x - 1, c.y));
            RefreshTerrainNeighbors(new int2(c.x + 1, c.y));
            RefreshTerrainNeighbors(new int2(c.x, c.y - 1));
            RefreshTerrainNeighbors(new int2(c.x, c.y + 1));
        }

        void RefreshTerrainNeighbors(int2 c)
        {
            if (!active.TryGetValue(c, out var ch) || ch.terrain == null) return;
            ch.terrain.SetNeighbors(
                GetTerrainAt(new int2(c.x - 1, c.y)),
                GetTerrainAt(new int2(c.x, c.y + 1)),
                GetTerrainAt(new int2(c.x + 1, c.y)),
                GetTerrainAt(new int2(c.x, c.y - 1)));
        }

        Terrain GetTerrainAt(int2 c)
        {
            return active.TryGetValue(c, out var ch) ? ch.terrain : null;
        }

        /// <summary>Вода берёт глубину и цвет дна из текстур URP — включаем их (в URP Asset: Depth Texture, Opaque Texture).</summary>
        void ConfigureWaterFeatures()
        {
            bool depthOk = SetUrpTextureSupport("supportsCameraDepthTexture", true);
            // Opaque color requires a full-screen scene copy. Keep it for PC refraction,
            // but use depth-only water on mobile to preserve shoreline foam without the copy.
            bool wantsOpaque = !Application.isMobilePlatform;
            bool opaqueOk = SetUrpTextureSupport("supportsCameraOpaqueTexture", wantsOpaque);

            if (activeWaterMat == null) return;
            if (activeWaterMat.HasProperty("_UseDepth")) activeWaterMat.SetFloat("_UseDepth", depthOk ? 1f : 0f);
            if (activeWaterMat.HasProperty("_UseOpaque")) activeWaterMat.SetFloat("_UseOpaque", depthOk && wantsOpaque && opaqueOk ? 1f : 0f);
        }

        static bool SetUrpTextureSupport(string propertyName, bool enabled)
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) return false;

            var pi = rp.GetType().GetProperty(propertyName);
            if (pi == null || pi.PropertyType != typeof(bool)) return false;

            try
            {
                bool current = (bool)pi.GetValue(rp);
                if (current != enabled)
                {
                    if (!pi.CanWrite) return false;
                    pi.SetValue(rp, enabled);
                }
                return (bool)pi.GetValue(rp) == enabled;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool EnableUrpTextures()
        {
            bool depth = SetUrpTextureSupport("supportsCameraDepthTexture", true);
            bool opaque = SetUrpTextureSupport("supportsCameraOpaqueTexture", true);
            return depth && opaque;
        }

        Material MakeMaterial(string name, Shader sh)
        {
            if (sh == null)
            {
                Debug.LogError("[LowPoly] Не найден шейдер для " + name + ". Назначь шейдеры в полях Shader / Water Shader.");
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

        static int D2(int2 a, int2 b)
        {
            int2 d = a - b;
            return d.x * d.x + d.y * d.y;
        }

        int2 WorldToChunk(Vector3 world)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            return new int2(Mathf.FloorToInt(l.x / chunkSize), Mathf.FloorToInt(l.z / chunkSize));
        }

        /// <summary>Какой уровень детализации нужен чанку на этом расстоянии (с гистерезисом, чтобы не мигал).</summary>
        int DesiredLod(int2 c, int2 center, int current)
        {
            int distanceSq = D2(c, center);
            float r0 = lod0Radius + (current == 0 ? 0.35f : 0f);
            float r1 = lod1Radius + (current >= 0 && current <= 1 ? 0.35f : 0f);
            float r2 = lod2Radius + (current >= 0 && current <= 2 ? 0.35f : 0f);
            float r3 = lod3Radius + (current >= 0 && current <= 3 ? 0.35f : 0f);
            if (distanceSq <= r0 * r0) return 0;
            if (distanceSq <= r1 * r1) return 1;
            if (distanceSq <= r2 * r2) return 2;
            if (distanceSq <= r3 * r3) return 3;
            return 4;
        }

        /// <summary>
        /// Сшивка LOD: на сколько уровней сосед грубее этого чанка (3 бита на сторону: -x, +x, -z, +z; значения 0–4).
        /// Более подробный чанк подгоняет узлы своей границы под рёбра грубого соседа, и щелей нет.
        /// </summary>
        int StitchFor(int2 c, int lod)
        {
            int m = 0;
            m |= StitchSide(new int2(c.x - 1, c.y), lod) << 0;
            m |= StitchSide(new int2(c.x + 1, c.y), lod) << 3;
            m |= StitchSide(new int2(c.x, c.y - 1), lod) << 6;
            m |= StitchSide(new int2(c.x, c.y + 1), lod) << 9;
            return m;
        }

        int StitchSide(int2 n, int lod)
        {
            int neighbourLod;
            if (active.TryGetValue(n, out var nb)) neighbourLod = nb.lod;
            // Соседа ещё нет, но он в зоне прорисовки: сшиваем сразу под его будущий LOD,
            // чтобы не строить этот чанк второй раз после появления соседа.
            else if (D2(n, lastCenter) <= EffectiveViewRadius * EffectiveViewRadius) neighbourLod = DesiredLod(n, lastCenter, -1);
            else return 0;
            return Mathf.Clamp(neighbourLod - lod, 0, 4);
        }

        bool NeedsRelod(Chunk ch, int2 center)
        {
            int want = DesiredLod(ch.coord, center, ch.lod);
            return want != ch.lod || StitchFor(ch.coord, want) != ch.stitch;
        }

        /// <summary>Чанк (и его соседей) надо перепроверить: у них мог измениться набор соседей с другим LOD.</summary>
        void MarkStitch(int2 c)
        {
            stitchCheck.Add(c);
            stitchCheck.Add(new int2(c.x - 1, c.y));
            stitchCheck.Add(new int2(c.x + 1, c.y));
            stitchCheck.Add(new int2(c.x, c.y - 1));
            stitchCheck.Add(new int2(c.x, c.y + 1));
        }

        // Requeue work that became stale while a previous asynchronous mesh job was running.
        // Search only the unconsumed queue tail so consumed entries do not block a needed rebuild.
        void EnqueueChunk(int2 c)
        {
            if (active.ContainsKey(c) || pendingSet.Contains(c)) return;
            for (int i = queueHead; i < queue.Count; i++)
                if (queue[i].Equals(c)) return;
            // Повторная постройка идёт в начало: иначе на месте чанка останется дыра до конца очереди.
            queue.Insert(queueHead, c);
        }

        void EnqueueRelod(int2 c)
        {
            if (!active.TryGetValue(c, out var ch) || relodSet.Contains(c) || !NeedsRelod(ch, lastCenter)) return;
            for (int i = relodHead; i < relodQueue.Count; i++)
                if (relodQueue[i].Equals(c)) return;
            relodQueue.Add(c);
            relodUnsorted = true;
        }

        void SortRelodQueue()
        {
            if (!relodUnsorted) return;
            relodUnsorted = false;
            if (relodOrder == null)
                relodOrder = Comparer<int2>.Create((a, b) => D2(a, lastCenter).CompareTo(D2(b, lastCenter)));
            relodQueue.Sort(relodHead, relodQueue.Count - relodHead, relodOrder);
        }

        void CheckStitch()
        {
            if (stitchCheck.Count == 0) return;
            stitchTmp.Clear();
            foreach (var c in stitchCheck)
                if (active.TryGetValue(c, out var ch) && !relodSet.Contains(c) && NeedsRelod(ch, lastCenter)) stitchTmp.Add(c);
            stitchCheck.Clear();
            for (int i = 0; i < stitchTmp.Count; i++) EnqueueRelod(stitchTmp[i]);
        }

        int EffectiveColliderRadius() { return Mathf.Min(colliderRadius, Mathf.CeilToInt(lod0Radius)); }

        void RefreshWanted(int2 center)
        {
            float unload = EffectiveViewRadius + unloadMargin;
            float unload2 = unload * unload;

            tmpKeys.Clear();
            foreach (var kv in active)
                if (D2(kv.Key, center) > unload2) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) Recycle(tmpKeys[i]);

            queue.Clear();
            queueHead = 0;
            for (int i = 0; i < ringOffsets.Count; i++)
            {
                int2 c = center + ringOffsets[i];
                if (!active.ContainsKey(c) && !pendingSet.Contains(c)) queue.Add(c);
            }

            relodQueue.Clear();
            relodHead = 0;
            if (!useUnityTerrain)
            {
                foreach (var kv in active)
                {
                    if (relodSet.Contains(kv.Key)) continue;
                    if (NeedsRelod(kv.Value, center)) relodQueue.Add(kv.Key);
                }
                relodQueue.Sort((a, b) => D2(a, lastCenter).CompareTo(D2(b, lastCenter)));
            }
            relodUnsorted = false;

            if (colliders)
                foreach (var kv in active) UpdateCollider(kv.Value, center);

            propQueue.Clear();
            propQueueHead = 0;
            if (trees || rocks)
            {
                int tr2 = treeRadius * treeRadius;
                int drop2 = (treeRadius + 1) * (treeRadius + 1);
                foreach (var kv in active)
                {
                    int dd = D2(kv.Key, center);
                    Chunk ch = kv.Value;
                    if (dd <= tr2)
                    {
                        if (!ch.hasProps && !propPendingSet.Contains(kv.Key)) propQueue.Add(kv.Key);
                    }
                    else if (dd > drop2 && ch.hasProps) ClearProps(ch);
                }
                propQueue.Sort((a, b) => D2(a, lastCenter).CompareTo(D2(b, lastCenter)));
            }
        }

        void BuildImmediate()
        {
            int radius = Mathf.Max(0, immediateRadius);
            // The queue is sorted by Euclidean distance. Every chunk inside a Chebyshev
            // square of radius r has D2 <= 2*r*r, so this bound cannot skip a core chunk.
            int maxDistanceSq = 2 * radius * radius;
            while (queueHead < queue.Count)
            {
                int2 c = queue[queueHead];
                if (D2(c, lastCenter) > maxDistanceSq) break;
                queueHead++;

                int dx = Mathf.Abs(c.x - lastCenter.x);
                int dz = Mathf.Abs(c.y - lastCenter.y);
                if (Mathf.Max(dx, dz) > radius) continue;

                int lod = useUnityTerrain ? 0 : DesiredLod(c, lastCenter, -1);
                int stitch = useUnityTerrain ? 0 : StitchFor(c, lod);
                var job = Schedule(c, lod, stitch, false, 0);
                job.handle.Complete();
                Finish(job);
            }
        }

        int TotalPendingJobs => pending.Count + propPending.Count;

        bool HasSurfaceQueueWork()
        {
            return queueHead < queue.Count || relodHead < relodQueue.Count;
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

        void PumpJobs()
        {
            int scheduleQuota = GetJobQuota(0);
            SortRelodQueue();
            while (pending.Count < scheduleQuota && TotalPendingJobs < maxTotalJobsInFlight)
            {
                bool hasNew = queueHead < queue.Count;
                bool hasRelod = relodHead < relodQueue.Count;
                if (!hasNew && !hasRelod) break;

                // Берём то, что ближе к игроку. При равенстве первым идёт отсутствующий чанк.
                if (hasRelod && (!hasNew || D2(relodQueue[relodHead], lastCenter) < D2(queue[queueHead], lastCenter)))
                {
                    int2 c = relodQueue[relodHead++];
                    if (!active.TryGetValue(c, out var ch) || relodSet.Contains(c)) continue;
                    int want = useUnityTerrain ? 0 : DesiredLod(c, lastCenter, ch.lod);
                    int stitch = useUnityTerrain ? 0 : StitchFor(c, want);
                    if (want == ch.lod && stitch == ch.stitch) continue;
                    pending.Add(Schedule(c, want, stitch, true, ch.version));
                    relodSet.Add(c);
                }
                else
                {
                    int2 c = queue[queueHead++];
                    if (active.ContainsKey(c) || pendingSet.Contains(c)) continue;
                    int lod = useUnityTerrain ? 0 : DesiredLod(c, lastCenter, -1);
                    int stitch = useUnityTerrain ? 0 : StitchFor(c, lod);
                    pending.Add(Schedule(c, lod, stitch, false, 0));
                    pendingSet.Add(c);
                }
            }
            JobHandle.ScheduleBatchedJobs();

            int applied = 0;
            for (int i = 0; i < pending.Count &&
                            applied < maxMeshesPerFrame &&
                            meshApplicationsThisFrame < maxMeshApplicationsPerFrame;)
            {
                var j = pending[i];
                if (j.handle.IsCompleted)
                {
                    j.handle.Complete();
                    pending.RemoveAt(i);
                    if (j.relod) relodSet.Remove(j.coord); else pendingSet.Remove(j.coord);
                    Finish(j);
                    applied++;
                    meshApplicationsThisFrame++;
                }
                else i++;
            }
        }

        PendingJob Schedule(int2 c, int lod, int stitch, bool relod, int version)
        {
            if (useUnityTerrain)
            {
                int resolution = UnityTerrainHeightmapResolution;
                int terrainStep = chunkSizeUnits / (resolution - 1);
                var heights = new NativeArray<float>(resolution * resolution, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                var heightJob = new BuildTerrainHeightmapJob
                {
                    coord = c,
                    chunkSize = chunkSizeUnits,
                    sampleStep = terrainStep,
                    resolution = resolution,
                    minHeight = terrainMinHeight,
                    heightRange = terrainHeightRange,
                    noiseP = noiseParams,
                    heights = heights
                };
                int alphaRes = UnityTerrainAlphamapResolution;
                var alpha0 = new NativeArray<float4>(alphaRes * alphaRes, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                var alpha1 = new NativeArray<float4>(alphaRes * alphaRes, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                var alphaJob = new BuildTerrainAlphamapJob
                {
                    coord = c,
                    chunkSize = chunkSizeUnits,
                    resolution = alphaRes,
                    noiseP = noiseParams,
                    pal = paletteParams,
                    alpha0 = alpha0,
                    alpha1 = alpha1
                };
                JobHandle heightHandle = heightJob.Schedule(heights.Length, 64);
                JobHandle alphaHandle = alphaJob.Schedule(alpha0.Length, 64);
                return new PendingJob
                {
                    coord = c, lod = 0, stitch = 0, relod = false, version = version,
                    terrainHeights = heights, terrainAlpha0 = alpha0, terrainAlpha1 = alpha1, isTerrain = true,
                    handle = JobHandle.CombineDependencies(heightHandle, alphaHandle)
                };
            }

            int res = ResForLod(lod);
            int sampleStep = lod0SampleStep << Mathf.Clamp(lod, 0, 4);
            var buf = RentBuffers();
            var job = new BuildChunkJob
            {
                coord = c,
                chunkSize = chunkSizeUnits,
                sampleStep = sampleStep,
                res = res,
                stitch = stitch,
                noiseP = noiseParams,
                pal = paletteParams,
                vertices = buf.vertices,
                normals = buf.normals,
                colors = buf.colors,
                uvs = buf.uvs,
                indices = buf.indices,
                minMax = buf.minMax,
                counts = buf.counts
            };
            return new PendingJob { coord = c, lod = lod, stitch = stitch, relod = relod, version = version, buffers = buf, handle = job.Schedule() };
        }

        void Finish(PendingJob j)
        {
            if (j.isTerrain)
            {
                FinishTerrain(j);
                return;
            }

            if (j.relod)
            {
                if (!active.TryGetValue(j.coord, out var ex) || ex.version != j.version)
                {
                    ReturnBuffers(j.buffers);
                    return;
                }

                // The player or a neighbour may have moved/changed LOD while this job was running.
                // Never let an old LOD or stitch result overwrite the current chunk mesh.
                int wantedLod = DesiredLod(j.coord, lastCenter, ex.lod);
                int wantedStitch = StitchFor(j.coord, wantedLod);
                if (j.lod != wantedLod || j.stitch != wantedStitch)
                {
                    ReturnBuffers(j.buffers);
                    EnqueueRelod(j.coord);
                    return;
                }

                if (ex.collider != null) ex.collider.sharedMesh = null;
                ApplyMesh(ex, j.buffers);
                ReturnBuffers(j.buffers);
                ex.lod = j.lod;
                ex.stitch = j.stitch;
                if (colliders) UpdateCollider(ex, lastCenter);
                MarkStitch(j.coord);
                return;
            }

            // New chunks are only admitted inside the current view radius. The unload margin
            // is for retaining already-active chunks, not for admitting obsolete pending work.
            float view = EffectiveViewRadius;
            if (D2(j.coord, lastCenter) > view * view || active.ContainsKey(j.coord))
            {
                ReturnBuffers(j.buffers);
                return;
            }

            int desiredLod = DesiredLod(j.coord, lastCenter, -1);
            int desiredStitch = StitchFor(j.coord, desiredLod);
            if (j.lod != desiredLod || j.stitch != desiredStitch)
            {
                ReturnBuffers(j.buffers);
                EnqueueChunk(j.coord);
                return;
            }

            Chunk ch = RentChunk(j.coord);
            ApplyMesh(ch, j.buffers);
            ReturnBuffers(j.buffers);
            ch.lod = j.lod;
            ch.stitch = j.stitch;
            active[j.coord] = ch;
            if (colliders) UpdateCollider(ch, lastCenter);
            MarkStitch(j.coord);
            if ((trees || rocks) && D2(j.coord, lastCenter) <= treeRadius * treeRadius) propQueue.Add(j.coord);
        }

        void FinishTerrain(PendingJob j)
        {
            bool valid = !j.relod &&
                         D2(j.coord, lastCenter) <= EffectiveViewRadius * EffectiveViewRadius &&
                         !active.ContainsKey(j.coord);
            if (!valid)
            {
                DisposeTerrainJobData(j);
                return;
            }

            Chunk ch = RentChunk(j.coord);
            if (ch.terrainData == null || ch.terrain == null)
            {
                DisposeTerrainJobData(j);
                DestroyChunk(ch);
                Debug.LogError("[LowPoly] Unity Terrain chunk was not initialized.");
                return;
            }

            var heights = new float[UnityTerrainHeightmapResolution, UnityTerrainHeightmapResolution];
            for (int z = 0; z < UnityTerrainHeightmapResolution; z++)
                for (int x = 0; x < UnityTerrainHeightmapResolution; x++)
                    heights[z, x] = j.terrainHeights[z * UnityTerrainHeightmapResolution + x];

            ch.terrainData.SetHeights(0, 0, heights);
            ApplyTerrainAlphamap(ch.terrainData, j);
            DisposeTerrainJobData(j);

            ch.lod = 0;
            ch.stitch = 0;
            active[j.coord] = ch;
            UpdateCollider(ch, lastCenter);
            RefreshTerrainNeighborsAround(j.coord);
            if ((trees || rocks) && D2(j.coord, lastCenter) <= treeRadius * treeRadius)
                propQueue.Add(j.coord);
        }

        void ApplyTerrainAlphamap(TerrainData data, PendingJob j)
        {
            int res = UnityTerrainAlphamapResolution;
            int layers = TerrainColor.LayerCount;
            if (!j.terrainAlpha0.IsCreated || !j.terrainAlpha1.IsCreated) return;
            if (alphamapScratch == null) alphamapScratch = new float[res, res, layers];

            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    int k = z * res + x;
                    float4 a = j.terrainAlpha0[k];
                    float4 b = j.terrainAlpha1[k];
                    alphamapScratch[z, x, 0] = a.x; alphamapScratch[z, x, 1] = a.y;
                    alphamapScratch[z, x, 2] = a.z; alphamapScratch[z, x, 3] = a.w;
                    alphamapScratch[z, x, 4] = b.x; alphamapScratch[z, x, 5] = b.y;
                    alphamapScratch[z, x, 6] = b.z; alphamapScratch[z, x, 7] = b.w;
                }
            }
            data.SetAlphamaps(0, 0, alphamapScratch);
        }

        static void DisposeTerrainJobData(PendingJob j)
        {
            if (j.terrainHeights.IsCreated) j.terrainHeights.Dispose();
            if (j.terrainAlpha0.IsCreated) j.terrainAlpha0.Dispose();
            if (j.terrainAlpha1.IsCreated) j.terrainAlpha1.Dispose();
        }

        void DestroyTerrainLayers()
        {
            if (runtimeTerrainLayers != null)
                for (int i = 0; i < runtimeTerrainLayers.Length; i++)
                    if (runtimeTerrainLayers[i]) Destroy(runtimeTerrainLayers[i]);
            if (runtimeTerrainLayerTextures != null)
                for (int i = 0; i < runtimeTerrainLayerTextures.Length; i++)
                    if (runtimeTerrainLayerTextures[i]) Destroy(runtimeTerrainLayerTextures[i]);
            runtimeTerrainLayers = null;
            runtimeTerrainLayerTextures = null;
        }

        // ---------- деревья, кусты, камни ----------

        void PumpProps()
        {
            int maxProps = GetJobQuota(1);
            while (propPending.Count < maxProps &&
                   TotalPendingJobs < maxTotalJobsInFlight &&
                   propQueueHead < propQueue.Count)
            {
                int2 c = propQueue[propQueueHead++];
                if (!active.TryGetValue(c, out var ch) || ch.hasProps || propPendingSet.Contains(c)) continue;
                propPending.Add(ScheduleProps(ch));
                propPendingSet.Add(c);
            }

            int applied = 0;
            for (int i = 0; i < propPending.Count &&
                            applied < maxMeshesPerFrame &&
                            meshApplicationsThisFrame < maxMeshApplicationsPerFrame;)
            {
                var j = propPending[i];
                if (j.handle.IsCompleted)
                {
                    j.handle.Complete();
                    propPending.RemoveAt(i);
                    propPendingSet.Remove(j.coord);
                    FinishProps(j);
                    applied++;
                    meshApplicationsThisFrame++;
                }
                else i++;
            }
        }

        PendingProps ScheduleProps(Chunk ch)
        {
            int cells = Mathf.Max(1, Mathf.RoundToInt(chunkSize / treeSpacing));
            int cap = Mathf.Min(cells * cells * BuildPropsJob.MaxPerCell, 64000);
            var buf = RentPropBuffers(cap);
            var job = new BuildPropsJob
            {
                coord = ch.coord,
                chunkSize = chunkSize,
                cells = cells,
                treeDensity = treeDensity,
                rockDensity = rockDensity,
                makeTrees = trees,
                makeRocks = rocks,
                noiseP = noiseParams,
                pal = paletteParams,
                vertices = buf.vertices,
                normals = buf.normals,
                colors = buf.colors,
                uvs = buf.uvs,
                indices = buf.indices,
                info = buf.info
            };
            return new PendingProps { coord = ch.coord, version = ch.version, buffers = buf, handle = job.Schedule() };
        }

        void FinishProps(PendingProps j)
        {
            float lim = treeRadius + 1;
            if (!active.TryGetValue(j.coord, out var ch) || ch.version != j.version || D2(j.coord, lastCenter) > lim * lim)
            {
                ReturnPropBuffers(j.buffers);
                return;
            }
            float3 info = j.buffers.info[0];
            int count = (int)info.x;
            if (count > 0)
            {
                EnsurePropObject(ch);
                var m = ch.propMesh;
                m.Clear(false);
                m.SetVertices(j.buffers.vertices, 0, count);
                m.SetNormals(j.buffers.normals, 0, count);
                m.SetColors(j.buffers.colors, 0, count);
                m.SetUVs(0, j.buffers.uvs, 0, count);
                m.SetIndices(j.buffers.indices, 0, count, MeshTopology.Triangles, 0, false);
                var b = new Bounds();
                b.SetMinMax(new Vector3(-5f, info.y - 1f, -5f), new Vector3(chunkSize + 5f, info.z + 1f, chunkSize + 5f));
                m.bounds = b;
                ch.propGO.SetActive(true);
            }
            else if (ch.propGO != null) ch.propGO.SetActive(false);

            ch.hasProps = true;
            ReturnPropBuffers(j.buffers);
        }

        void EnsurePropObject(Chunk ch)
        {
            if (ch.propGO != null) return;
            var go = new GameObject("Props");
            go.transform.SetParent(ch.go.transform, false);
            if (hideChunksInHierarchy) go.hideFlags = HideFlags.HideInHierarchy;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = activeTerrainMat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            var mesh = new Mesh { name = "LowPolyProps", indexFormat = IndexFormat.UInt16 };
            mesh.MarkDynamic();
            mf.sharedMesh = mesh;
            ch.propGO = go;
            ch.propMesh = mesh;
        }

        void ClearProps(Chunk ch)
        {
            ch.hasProps = false;
            if (ch.propMesh != null) ch.propMesh.Clear();
            if (ch.propGO != null) ch.propGO.SetActive(false);
        }

        PropBuffers RentPropBuffers(int cap)
        {
            if (propBufferPool.Count > 0)
            {
                var b = propBufferPool.Pop();
                if (b.capacity == cap) return b;
                b.Dispose();
            }
            return new PropBuffers(cap);
        }

        void ReturnPropBuffers(PropBuffers b)
        {
            if (propBufferPool.Count >= 8) b.Dispose();
            else propBufferPool.Push(b);
        }

        // ---------- chunks & meshes ----------

        ChunkBuffers RentBuffers()
        {
            if (bufferPool.Count > 0) return bufferPool.Pop();
            return new ChunkBuffers(terrainCap);
        }

        void ReturnBuffers(ChunkBuffers b)
        {
            if (bufferPool.Count >= 12) b.Dispose();
            else bufferPool.Push(b);
        }

        Chunk RentChunk(int2 c)
        {
            Chunk ch;
            if (chunkPool.Count > 0)
            {
                ch = chunkPool.Pop();
                ch.go.SetActive(true);
            }
            else
            {
                var go = new GameObject("Chunk");
                go.transform.SetParent(transform, false);
                if (hideChunksInHierarchy) go.hideFlags = HideFlags.HideInHierarchy;
                ch = new Chunk { go = go };
            }

            if (useUnityTerrain)
            {
                if (ch.terrain == null)
                    CreateUnityTerrainSurface(ch);
                else
                {
                    ch.terrainGO.SetActive(true);
                    ch.terrainGO.transform.localPosition = new Vector3(0f, terrainMinHeight, 0f);
                    ch.terrain.heightmapPixelError = terrainHeightmapPixelError;
                    ch.terrain.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }
            }
            else if (ch.mesh == null)
            {
                var mf = ch.go.AddComponent<MeshFilter>();
                var mr = ch.go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = activeTerrainMat;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var mesh = new Mesh { name = "LowPolyChunk", indexFormat = IndexFormat.UInt16 };
                mesh.MarkDynamic();
                mf.sharedMesh = mesh;
                ch.mesh = mesh;
                ch.renderer = mr;
            }

            ch.coord = c;
            ch.version++;
            ch.hasProps = false;
            ch.stitch = 0;
            if (ch.renderer != null) ch.renderer.enabled = !useUnityTerrain;
            ch.go.name = "Chunk " + c.x + "," + c.y;
            ch.go.transform.localPosition = new Vector3(c.x * chunkSize, 0f, c.y * chunkSize);
            return ch;
        }

        void CreateUnityTerrainSurface(Chunk ch)
        {
            var data = new TerrainData();
            data.heightmapResolution = UnityTerrainHeightmapResolution;
            data.alphamapResolution = UnityTerrainAlphamapResolution;
            data.baseMapResolution = 32;
            data.size = new Vector3(chunkSize, terrainHeightRange, chunkSize);
            data.terrainLayers = runtimeTerrainLayers;

            GameObject surface = Terrain.CreateTerrainGameObject(data);
            surface.name = "Terrain";
            surface.transform.SetParent(ch.go.transform, false);
            surface.transform.localPosition = new Vector3(0f, terrainMinHeight, 0f);

            var terrain = surface.GetComponent<Terrain>();
            terrain.heightmapPixelError = terrainHeightmapPixelError;
            terrain.basemapDistance = chunkSize * 4f;
            terrain.drawInstanced = true;
            terrain.drawTreesAndFoliage = false;
            terrain.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (runtimeUnityTerrainMaterial != null)
                terrain.materialTemplate = runtimeUnityTerrainMaterial;

            var terrainCollider = surface.GetComponent<TerrainCollider>();
            terrainCollider.terrainData = data;

            ch.terrainGO = surface;
            ch.terrain = terrain;
            ch.terrainCollider = terrainCollider;
            ch.terrainData = data;
        }

        void ApplyMesh(Chunk ch, ChunkBuffers b)
        {
            int vc = b.counts[0];
            var m = ch.mesh;
            m.Clear(false);
            m.SetVertices(b.vertices, 0, vc);
            m.SetNormals(b.normals, 0, vc);
            m.SetColors(b.colors, 0, vc);
            m.SetUVs(0, b.uvs, 0, vc);
            m.SetIndices(b.indices, 0, vc, MeshTopology.Triangles, 0, false);
            float2 mm = b.minMax[0];
            ch.minY = mm.x;
            ch.maxY = mm.y;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(0f, mm.x - 14f, 0f), new Vector3(chunkSize, mm.y, chunkSize));
            m.bounds = bounds;
        }

        void Recycle(int2 c)
        {
            if (!active.TryGetValue(c, out var ch)) return;
            active.Remove(c);
            ch.version++;
            if (!useUnityTerrain) MarkStitch(c);
            else if (ch.terrain != null) ch.terrain.SetNeighbors(null, null, null, null);
            ClearProps(ch);
            if (ch.collider != null) { ch.collider.sharedMesh = null; ch.collider.enabled = false; }
            if (ch.terrainCollider != null) ch.terrainCollider.enabled = false;
            ch.go.SetActive(false);
            chunkPool.Push(ch);
            if (useUnityTerrain) RefreshTerrainNeighborsAround(c);
        }

        void UpdateCollider(Chunk ch, int2 center)
        {
            if (useUnityTerrain)
            {
                if (ch.terrainCollider == null) return;
                bool terrainWanted = colliders && D2(ch.coord, center) <= colliderRadius * colliderRadius;
                ch.terrainCollider.enabled = terrainWanted;
                return;
            }

            int cr = EffectiveColliderRadius();
            bool want = colliders && ch.lod == 0 && D2(ch.coord, center) <= cr * cr;
            if (want)
            {
                if (ch.collider == null) ch.collider = ch.go.AddComponent<MeshCollider>();
                if (ch.collider.sharedMesh != ch.mesh) ch.collider.sharedMesh = ch.mesh;
                ch.collider.enabled = true;
            }
            else if (ch.collider != null && ch.collider.sharedMesh != null)
            {
                ch.collider.sharedMesh = null;
                ch.collider.enabled = false;
            }
        }

        void ClearAll()
        {
            for (int i = 0; i < pending.Count; i++)
            {
                pending[i].handle.Complete();
                DisposeTerrainJobData(pending[i]);
                if (pending[i].buffers != null) pending[i].buffers.Dispose();
            }
            pending.Clear();
            pendingSet.Clear();
            relodSet.Clear();

            for (int i = 0; i < propPending.Count; i++)
            {
                propPending[i].handle.Complete();
                propPending[i].buffers.Dispose();
            }
            propPending.Clear();
            propPendingSet.Clear();

            foreach (var kv in active) DestroyChunk(kv.Value);
            active.Clear();
            while (chunkPool.Count > 0) DestroyChunk(chunkPool.Pop());
            while (bufferPool.Count > 0) bufferPool.Pop().Dispose();
            while (propBufferPool.Count > 0) propBufferPool.Pop().Dispose();

            queue.Clear(); queueHead = 0;
            relodQueue.Clear(); relodHead = 0;
            propQueue.Clear(); propQueueHead = 0;
            stitchCheck.Clear();
        }

        void DestroyChunk(Chunk c)
        {
            if (c.propMesh) Destroy(c.propMesh);
            if (c.mesh) Destroy(c.mesh);
            if (c.terrainData) Destroy(c.terrainData);
            if (c.go) Destroy(c.go);
        }

        // ---------- море ----------

        void CreateWater()
        {
            waterGO = new GameObject("Sea");
            waterGO.transform.SetParent(transform, false);
            if (hideChunksInHierarchy) waterGO.hideFlags = HideFlags.HideInHierarchy;

            var mesh = new Mesh { name = "SeaQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f)
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 0.1f, 1f));

            waterGO.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = waterGO.AddComponent<MeshRenderer>();
            mr.sharedMaterial = activeWaterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void UpdateWater()
        {
            if (waterGO == null || target == null) return;
            float size = 2f * (EffectiveViewRadius + unloadMargin) * chunkSize;
            Vector3 t = target.position;
            waterGO.transform.position = new Vector3(t.x, palette.waterLevel, t.z);
            waterGO.transform.localScale = new Vector3(size, 1f, size);
        }

        void DestroyWater()
        {
            if (waterGO == null) return;
            var mf = waterGO.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(waterGO);
            waterGO = null;
        }
    }
}
