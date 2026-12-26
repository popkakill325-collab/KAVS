using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using KAVS.World;

/// <summary>
/// Selects a random, camera-friendly coastal location for the main-menu world.
/// Uses the same terrain height function and scoring rules as the editor Menu Location Scout,
/// but searches in small batches at runtime.
/// </summary>
[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
[RequireComponent(typeof(InfiniteTerrain))]
public sealed class KavsMenuWorldPreview : MonoBehaviour
{
    private const string GameplayScenePath = "Assets/Game/Scenes/GameWorld.unity";
    private const string GameplaySceneName = "GameWorld";

    [Header("Menu preview")]
    [SerializeField] private bool previewOnStart = true;
    [SerializeField, Range(4, 24)] private int seedPasses = 12;
    [SerializeField, Min(512f)] private float searchRadius = 2048f;
    [SerializeField, Range(48f, 192f)] private float gridSpacing = 96f;
    [SerializeField, Range(32, 512)] private int samplesPerFrame = 192;
    [SerializeField, Range(1f, 8f)] private float searchBudgetMilliseconds = 3f;
    [SerializeField, Range(8, 32)] private int candidateLimit = 24;

    private static readonly Vector2[] Directions =
    {
        new Vector2(0f, 1f),
        new Vector2(0.7071068f, 0.7071068f),
        new Vector2(1f, 0f),
        new Vector2(0.7071068f, -0.7071068f),
        new Vector2(0f, -1f),
        new Vector2(-0.7071068f, -0.7071068f),
        new Vector2(-1f, 0f),
        new Vector2(-0.7071068f, 0.7071068f)
    };

    private static readonly float[] CoastProbeDistances = { 24f, 40f, 64f, 96f, 144f, 192f };
    private static readonly float[] ViewProbeOffsets = { 0f, 48f, 96f };

    private const float MaxSlope = 0.24f;
    private const float MinLandHeight = 2f;
    private const float MaxLandHeight = 22f;

    private sealed class Candidate
    {
        public int seed;
        public float x;
        public float z;
        public float height;
        public float cameraGroundHeight;
        public float yaw;
        public float slope;
        public float coastDistance;
        public float oceanCoverage;
        public float score;

        public Vector3 Anchor => new Vector3(x, height, z);

        public Vector3 CameraPosition
        {
            get
            {
                Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Vector3 flat = Anchor - forward * 22f;
                return new Vector3(flat.x, cameraGroundHeight + 6f, flat.z);
            }
        }

        public Vector3 LookAt
        {
            get
            {
                Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                return Anchor + forward * 38f + Vector3.up * 2f;
            }
        }
    }

    private readonly List<Candidate> candidates = new List<Candidate>();

    private InfiniteTerrain terrain;
    private Camera previewCamera;
    private Behaviour cameraBrain;
    private bool cameraBrainWasEnabled;
    private float originalCameraFov;

    private Transform gameplayTarget;
    private GameObject gameplayRoot;
    private bool ready;
    private bool hasStarted;
    private bool inMenuPreview;
    private bool beginGameplayWhenReady;

    private int selectedSeed;
    private float selectedYaw;
    private Vector3 selectedAnchor;

    private GameObject seedOverlayObject;
    private GameObject mainMenuObject;
    private PanelSettings seedPanelSettings;
    private PanelSettings menuPanelSettings;
    private KavsMenu mainMenu;
    private WorldSettings pendingWorldSettings;
    private UIDocument seedDocument;
    private Label seedValueLabel;
    private Coroutine searchRoutine;
    private Candidate fallbackCandidate;

    public int SelectedSeed => selectedSeed;
    public Vector3 SelectedSpawnPoint => selectedAnchor;
    public bool IsShowingMenuPreview => inMenuPreview;

    private void OnEnable()
    {
        KavsMenu.StartWorld += HandleStartWorld;

        // Start runs only once per component lifetime. If the preview was disabled mid-search,
        // resume selection when it is enabled again.
        if (hasStarted && ready && inMenuPreview &&
            selectedSeed == 0 && searchRoutine == null)
        {
            // Preserve a pending "create world" request and its explicit seed across disable/enable.
            int resumeSeed = beginGameplayWhenReady && pendingWorldSettings != null
                ? pendingWorldSettings.seed
                : 0;
            searchRoutine = StartCoroutine(ChooseRandomWorld(resumeSeed));
        }
    }

    private void OnDisable()
    {
        KavsMenu.StartWorld -= HandleStartWorld;

        if (searchRoutine != null)
        {
            StopCoroutine(searchRoutine);
            searchRoutine = null;
        }

    }

    private void OnDestroy()
    {
        if (seedPanelSettings != null)
            Destroy(seedPanelSettings);
        if (menuPanelSettings != null)
            Destroy(menuPanelSettings);
    }

    private void Awake()
    {
        terrain = GetComponent<InfiniteTerrain>();
        previewCamera = Camera.main;

        if (terrain == null || previewCamera == null)
        {
            Debug.LogError("[KAVS Menu Preview] World Generator or Main Camera was not found. Menu preview was not started.");
            return;
        }

        gameplayTarget = terrain.target;
        gameplayRoot = gameplayTarget != null ? gameplayTarget.gameObject : null;

        cameraBrain = FindCameraBrain(previewCamera);
        cameraBrainWasEnabled = cameraBrain != null && cameraBrain.enabled;
        originalCameraFov = previewCamera.fieldOfView;

        if (cameraBrain != null)
            cameraBrain.enabled = false;

        // Stop the normal player-centred world build until the menu location is selected.
        terrain.enabled = false;
        terrain.liftTargetAboveGround = false;
        terrain.target = previewCamera.transform;

        if (gameplayRoot != null)
            gameplayRoot.SetActive(false);

        CreateSeedOverlay();
        ready = true;
        inMenuPreview = true;
        CreateMainMenu();
    }

    private IEnumerator Start()
    {
        hasStarted = true;
        if (!previewOnStart || !ready)
            yield break;

        SetSeedLabel("ПОИСК МИРА");
        yield return null;

        searchRoutine = StartCoroutine(ChooseRandomWorld());
    }

    /// <summary>
    /// Called by the main-menu Play/Start button.
    /// The selected preview seed and its location become the actual new world.
    /// </summary>
    public void BeginGameplay()
    {
        BeginGameplay(0);
    }

    public void BeginGameplay(int requestedSeed)
    {
        if (!ready || gameplayTarget == null || gameplayRoot == null)
        {
            Debug.LogWarning("[KAVS Menu Preview] No gameplay target is available.");
            return;
        }

        if (requestedSeed != 0 && requestedSeed != selectedSeed)
        {
            if (searchRoutine != null)
                StopCoroutine(searchRoutine);

            searchRoutine = null;
            selectedSeed = 0;
            beginGameplayWhenReady = true;
            SetSeedLabel("ПОИСК МИРА");
            searchRoutine = StartCoroutine(ChooseRandomWorld(requestedSeed));
            return;
        }

        if (selectedSeed == 0)
        {
            beginGameplayWhenReady = true;
            if (searchRoutine == null)
                searchRoutine = StartCoroutine(ChooseRandomWorld(requestedSeed));
            return;
        }

        beginGameplayWhenReady = false;
        LoadGameplayScene();
    }

    /// <summary>
    /// Called when returning to the main menu. A fresh random world is selected.
    /// </summary>
    public void ReturnToMenu()
    {
        if (!ready)
            return;

        if (searchRoutine != null)
        {
            StopCoroutine(searchRoutine);
            searchRoutine = null;
        }

        terrain.enabled = false;
        selectedSeed = 0;
        beginGameplayWhenReady = false;

        if (gameplayRoot != null)
            gameplayRoot.SetActive(false);

        if (cameraBrain != null)
            cameraBrain.enabled = false;

        previewCamera.fieldOfView = 56f;
        terrain.liftTargetAboveGround = false;
        terrain.target = previewCamera.transform;

        if (seedOverlayObject != null)
            seedOverlayObject.SetActive(true);
        if (mainMenu != null && !mainMenu.gameObject.activeSelf)
            mainMenu.gameObject.SetActive(true);

        inMenuPreview = true;
        SetSeedLabel("ПОИСК МИРА");
        searchRoutine = StartCoroutine(ChooseRandomWorld());
    }

    private void HandleStartWorld(WorldSettings settings, bool isNew)
    {
        if (settings == null)
        {
            Debug.LogError("[KAVS Menu Preview] The menu returned empty world settings.");
            return;
        }

        pendingWorldSettings = settings;

        // Continue restores the exact seed and spawn point from the previous session.
        if (!isNew && settings.seed != 0 && settings.hasSpawnPoint)
        {
            selectedSeed = settings.seed;
            selectedAnchor = new Vector3(settings.spawnX, settings.spawnY, settings.spawnZ);
            selectedYaw = settings.spawnYaw;
            beginGameplayWhenReady = false;
            LoadGameplayScene();
            return;
        }

        // A new world with an empty seed reuses the already visible preview.
        // An explicitly entered seed triggers a fresh location search for that seed.
        BeginGameplay(settings.seed);
    }

    private void PersistPendingWorldSettings()
    {
        if (pendingWorldSettings == null)
            return;

        pendingWorldSettings.seed = selectedSeed;
        pendingWorldSettings.hasSpawnPoint = true;
        pendingWorldSettings.spawnX = selectedAnchor.x;
        pendingWorldSettings.spawnY = selectedAnchor.y;
        pendingWorldSettings.spawnZ = selectedAnchor.z;
        pendingWorldSettings.spawnYaw = selectedYaw;

        PlayerPrefs.SetString(KavsMenu.SaveKey, JsonUtility.ToJson(pendingWorldSettings));
        PlayerPrefs.Save();
        pendingWorldSettings = null;
    }

    private void LoadGameplayScene()
    {
        if (selectedSeed == 0)
        {
            Debug.LogWarning("[KAVS Menu Preview] Cannot enter the game before a world has been selected.");
            RestoreMenuAfterStartFailure("МИР НЕ ВЫБРАН");
            return;
        }

        PersistPendingWorldSettings();

        if (searchRoutine != null)
        {
            StopCoroutine(searchRoutine);
            searchRoutine = null;
        }

        if (!Application.CanStreamedLevelBeLoaded(GameplaySceneName))
        {
            Debug.LogError($"[KAVS Menu Preview] Gameplay scene is not enabled in Build Settings: {GameplayScenePath}");
            RestoreMenuAfterStartFailure("СЦЕНА ИГРЫ НЕ НАЙДЕНА");
            return;
        }

        SceneManager.LoadScene(GameplayScenePath, LoadSceneMode.Single);
    }

    private void RestoreMenuAfterStartFailure(string status)
    {
        beginGameplayWhenReady = false;
        SetSeedLabel(status);

        if (seedOverlayObject != null && !seedOverlayObject.activeSelf)
            seedOverlayObject.SetActive(true);

        // KavsMenu hides its own GameObject after dispatching StartWorld.
        // Re-enable it on every failed transition so the player is never trapped on the loading screen.
        if (mainMenuObject != null)
        {
            if (!mainMenuObject.activeSelf)
            {
                mainMenuObject.SetActive(true);
            }
            else
            {
                // Synchronous Continue can fail inside KavsMenu.Load's StartWorld callback.
                // KavsMenu disables itself immediately after the callback returns, so retry next frame.
                StartCoroutine(RestoreMenuNextFrame());
            }
        }
    }

    private IEnumerator RestoreMenuNextFrame()
    {
        yield return null;
        if (mainMenuObject != null && !mainMenuObject.activeSelf)
            mainMenuObject.SetActive(true);
    }

    private IEnumerator ChooseRandomWorld(int forcedSeed = 0)
    {
        candidates.Clear();
        fallbackCandidate = null;

        System.Random random = CreateRandom();
        TerrainNoise noiseShape = terrain.shape ?? new TerrainNoise();
        PaletteParams paletteParams = terrain.palette != null
            ? terrain.palette.ToParams()
            : new TerrainPalette().ToParams();
        int gridCount = Mathf.FloorToInt((searchRadius * 2f) / gridSpacing) + 1;
        int processedSamples = 0;
        float frameStartedAt = Time.realtimeSinceStartup;

        int passCount = forcedSeed == 0 ? seedPasses : 1;
        for (int seedIndex = 0; seedIndex < passCount; seedIndex++)
        {
            int seed = forcedSeed == 0 ? random.Next(1, 1000000) : forcedSeed;
            NoiseParams noise = noiseShape.ToParams(seed);

            for (int gridZ = 0; gridZ < gridCount; gridZ++)
            {
                float z = -searchRadius + gridZ * gridSpacing;

                for (int gridX = 0; gridX < gridCount; gridX++)
                {
                    float x = -searchRadius + gridX * gridSpacing;
                    EvaluateSample(x, z, seed, noise, paletteParams);

                    processedSamples++;
                    if (processedSamples % samplesPerFrame == 0 ||
                        Time.realtimeSinceStartup - frameStartedAt >= searchBudgetMilliseconds * 0.001f)
                    {
                        SetSeedLabel("ПОИСК МИРА");
                        yield return null;
                        frameStartedAt = Time.realtimeSinceStartup;
                    }
                }
            }

            // Do not keep scanning once there is a useful pool of strong options.
            if (forcedSeed == 0 && seedIndex >= 3 && candidates.Count >= candidateLimit)
                break;
        }

        Candidate chosen = null;
        if (candidates.Count > 0)
        {
            // Randomise among the strongest candidates, rather than choosing a poor location.
            int randomPool = Mathf.Min(8, candidates.Count);
            chosen = candidates[random.Next(randomPool)];
        }
        else
        {
            yield return FindFallbackWorld(random, forcedSeed, noiseShape);
            chosen = fallbackCandidate;
        }

        if (chosen == null)
        {
            Debug.LogError("[KAVS Menu Preview] No land location could be found. The menu world was not changed.");
            searchRoutine = null;
            RestoreMenuAfterStartFailure("МИР НЕ НАЙДЕН");
            yield break;
        }

        ApplyPreview(chosen);
        searchRoutine = null;

        if (beginGameplayWhenReady)
        {
            beginGameplayWhenReady = false;
            BeginGameplay();
        }
    }

    private IEnumerator FindFallbackWorld(System.Random random, int forcedSeed, TerrainNoise noiseShape)
    {
        int seed = forcedSeed == 0 ? random.Next(1, 1000000) : forcedSeed;
        NoiseParams noise = noiseShape.ToParams(seed);
        PaletteParams paletteParams = terrain.palette != null
            ? terrain.palette.ToParams()
            : new TerrainPalette().ToParams();
        Candidate best = null;
        float bestScore = float.NegativeInfinity;
        float waterLevel = paletteParams.waterLevel;
        float frameStartedAt = Time.realtimeSinceStartup;

        // Relaxed fallback: prefer low, flat land even when no coastline was found nearby.
        for (int attempt = 0; attempt < 8192; attempt++)
        {
            if (Time.realtimeSinceStartup - frameStartedAt >= searchBudgetMilliseconds * 0.001f)
            {
                yield return null;
                frameStartedAt = Time.realtimeSinceStartup;
            }

            float x = Mathf.Lerp(-searchRadius, searchRadius, (float)random.NextDouble());
            float z = Mathf.Lerp(-searchRadius, searchRadius, (float)random.NextDouble());
            float height = WorldNoise.Height(x, z, noise);
            float aboveSea = height - waterLevel;

            if (aboveSea < 0.5f || aboveSea > 42f)
                continue;

            const float gradientSample = 12f;
            float dx = (WorldNoise.Height(x + gradientSample, z, noise) -
                        WorldNoise.Height(x - gradientSample, z, noise)) / (gradientSample * 2f);
            float dz = (WorldNoise.Height(x, z + gradientSample, noise) -
                        WorldNoise.Height(x, z - gradientSample, noise)) / (gradientSample * 2f);
            float slope = Mathf.Sqrt(dx * dx + dz * dz);
            if (slope > 0.45f)
                continue;

            float score = 30f * (1f - Mathf.Clamp01(slope / 0.45f)) +
                          15f * Mathf.Exp(-Mathf.Abs(aboveSea - 5f) / 10f);
            if (score <= bestScore)
                continue;

            float yaw = (float)(random.NextDouble() * 360.0);
            float coastDistance = 0f;
            float bestCoastDelta = float.PositiveInfinity;

            for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
            {
                Vector2 direction = Directions[directionIndex];
                float distance = FindCoastDistance(x, z, direction, noise, waterLevel);
                if (distance <= 0f)
                    continue;

                float delta = Mathf.Abs(distance - 72f);
                if (delta >= bestCoastDelta)
                    continue;

                bestCoastDelta = delta;
                coastDistance = distance;
                yaw = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
            }

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float cameraGround = WorldNoise.Height(
                x - forward.x * 22f,
                z - forward.z * 22f,
                noise);

            bestScore = score;
            best = new Candidate
            {
                seed = seed,
                x = x,
                z = z,
                height = height,
                cameraGroundHeight = cameraGround,
                yaw = yaw,
                slope = slope,
                coastDistance = coastDistance,
                oceanCoverage = 0f,
                score = score
            };
        }

        fallbackCandidate = best;
    }

    private void EvaluateSample(
        float x, float z, int seed, in NoiseParams noise, in PaletteParams paletteParams)
    {
        float waterLevel = paletteParams.waterLevel;
        float height = WorldNoise.Height(x, z, noise);
        float aboveSea = height - waterLevel;

        if (aboveSea < MinLandHeight || aboveSea > MaxLandHeight)
            return;

        const float gradientSample = 12f;
        float dx = (WorldNoise.Height(x + gradientSample, z, noise) -
                    WorldNoise.Height(x - gradientSample, z, noise)) / (gradientSample * 2f);
        float dz = (WorldNoise.Height(x, z + gradientSample, noise) -
                    WorldNoise.Height(x, z - gradientSample, noise)) / (gradientSample * 2f);
        float slope = Mathf.Sqrt(dx * dx + dz * dz);
        if (slope > MaxSlope)
            return;

        float flatScore = 30f * (1f - Mathf.Clamp01(slope / MaxSlope));
        float heightScore = 15f * Mathf.Exp(-Mathf.Abs(aboveSea - 5f) / 8f);
        float bestScore = -1f;
        float bestYaw = 0f;
        float bestCoastDistance = 0f;
        float bestCoverage = 0f;
        float moisture = 0f;
        bool moistureEvaluated = false;

        for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
        {
            Vector2 direction = Directions[directionIndex];
            float coastDistance = FindCoastDistance(x, z, direction, noise, waterLevel);
            if (coastDistance <= 0f)
                continue;

            // Moisture depends on the sample position and height, not on viewing direction.
            // Evaluate it once, lazily, only when this sample has a valid coastal candidate.
            if (!moistureEvaluated)
            {
                moisture = WorldNoise.Moisture(x, z, height, noise, paletteParams);
                moistureEvaluated = true;
            }

            float coverage = EstimateOceanCoverage(x, z, direction, coastDistance, noise, waterLevel);
            float coastScore = 25f * (1f - Mathf.Clamp01(Mathf.Abs(coastDistance - 72f) / 144f));
            float coverageScore = 25f * (1f - Mathf.Clamp01(Mathf.Abs(coverage - 0.58f) / 0.58f));
            float vegetationScore = 5f * Mathf.Clamp01((moisture + 0.2f) / 1.1f);

            float total = flatScore + heightScore + coastScore + coverageScore + vegetationScore;
            if (total <= bestScore)
                continue;

            bestScore = total;
            bestYaw = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
            bestCoastDistance = coastDistance;
            bestCoverage = coverage;
        }

        if (bestScore < 0f)
            return;

        Vector3 forwardDirection = Quaternion.Euler(0f, bestYaw, 0f) * Vector3.forward;
        float cameraGroundHeight = WorldNoise.Height(
            x - forwardDirection.x * 22f,
            z - forwardDirection.z * 22f,
            noise);

        AddCandidate(new Candidate
        {
            seed = seed,
            x = x,
            z = z,
            height = height,
            cameraGroundHeight = cameraGroundHeight,
            slope = slope,
            coastDistance = bestCoastDistance,
            oceanCoverage = bestCoverage,
            yaw = bestYaw,
            score = bestScore
        });
    }

    private void AddCandidate(Candidate candidate)
    {
        const float duplicateDistance = 180f;

        for (int i = 0; i < candidates.Count; i++)
        {
            Candidate existing = candidates[i];
            if (existing.seed != candidate.seed)
                continue;

            float dx = existing.x - candidate.x;
            float dz = existing.z - candidate.z;
            if (dx * dx + dz * dz > duplicateDistance * duplicateDistance)
                continue;

            if (candidate.score > existing.score)
                candidates[i] = candidate;

            SortAndTrim();
            return;
        }

        candidates.Add(candidate);
        SortAndTrim();
    }

    private void SortAndTrim()
    {
        candidates.Sort((a, b) => b.score.CompareTo(a.score));
        if (candidates.Count > candidateLimit)
            candidates.RemoveRange(candidateLimit, candidates.Count - candidateLimit);
    }

    private static float FindCoastDistance(
        float x, float z, Vector2 direction, in NoiseParams noise, float waterLevel)
    {
        for (int i = 0; i < CoastProbeDistances.Length; i++)
        {
            float distance = CoastProbeDistances[i];
            float height = WorldNoise.Height(
                x + direction.x * distance,
                z + direction.y * distance,
                noise);

            if (height <= waterLevel + 0.25f)
                return distance;
        }

        return 0f;
    }

    private static float EstimateOceanCoverage(
        float x, float z, Vector2 forward, float coastDistance,
        in NoiseParams noise, float waterLevel)
    {
        int waterSamples = 0;
        int total = 0;

        for (int side = -1; side <= 1; side++)
        {
            float angle = side * 24f * Mathf.Deg2Rad;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            Vector2 ray = new Vector2(
                forward.x * cos + forward.y * sin,
                -forward.x * sin + forward.y * cos);

            for (int i = 0; i < ViewProbeOffsets.Length; i++)
            {
                float distance = coastDistance + ViewProbeOffsets[i];
                float height = WorldNoise.Height(
                    x + ray.x * distance,
                    z + ray.y * distance,
                    noise);

                if (height <= waterLevel + 0.25f)
                    waterSamples++;

                total++;
            }
        }

        return total > 0 ? (float)waterSamples / total : 0f;
    }

    private void ApplyPreview(Candidate candidate)
    {
        selectedSeed = candidate.seed;
        selectedYaw = candidate.yaw;
        selectedAnchor = candidate.Anchor;

        previewCamera.transform.SetPositionAndRotation(
            candidate.CameraPosition,
            Quaternion.LookRotation(candidate.LookAt - candidate.CameraPosition, Vector3.up));
        previewCamera.fieldOfView = 56f;

        terrain.seed = candidate.seed;
        // Show the same densities a new world starts with.
        var defaults = new WorldSettings();
        terrain.treeDensity = defaults.trees / 100f;
        terrain.rockDensity = defaults.resources / 100f;
        terrain.liftTargetAboveGround = false;
        terrain.target = previewCamera.transform;
        terrain.enabled = true;
        terrain.Rebuild();

        SetSeedLabel(candidate.seed.ToString("D7"));
        inMenuPreview = true;

        Debug.Log(
            $"[KAVS Menu Preview] Random menu world selected. Seed {candidate.seed}, " +
            $"anchor {candidate.Anchor}, score {candidate.score:0.0}/100, " +
            $"coast {candidate.coastDistance:0} m, water view {candidate.oceanCoverage:P0}.");
    }

    private void CreateMainMenu()
    {
        mainMenu = FindAnyObjectByType<KavsMenu>();
        if (mainMenu != null)
        {
            mainMenuObject = mainMenu.gameObject;
            UIDocument existingDocument = mainMenu.GetComponent<UIDocument>();
            if (existingDocument != null)
                existingDocument.sortingOrder = 800;
            return;
        }

        mainMenuObject = new GameObject("KAVS Main Menu");
        UIDocument document = mainMenuObject.AddComponent<UIDocument>();

        menuPanelSettings = KavsMenu.CreateRuntimePanelSettings(800f);

        document.panelSettings = menuPanelSettings;
        document.sortingOrder = 800;
        mainMenu = mainMenuObject.AddComponent<KavsMenu>();
    }

    private void CreateSeedOverlay()
    {
        seedOverlayObject = new GameObject("KAVS Menu Seed Overlay");
        seedOverlayObject.SetActive(false);

        seedPanelSettings = KavsMenu.CreateRuntimePanelSettings(900f);

        seedDocument = seedOverlayObject.AddComponent<UIDocument>();
        seedDocument.panelSettings = seedPanelSettings;
        seedDocument.sortingOrder = 900;

        seedOverlayObject.SetActive(true);

        VisualElement root = seedDocument.rootVisualElement;
        root.pickingMode = PickingMode.Ignore;

        VisualElement plate = new VisualElement();
        plate.name = "kavs-menu-seed-plate";
        plate.pickingMode = PickingMode.Ignore;
        plate.style.position = Position.Absolute;
        plate.style.left = 28f;
        plate.style.bottom = 24f;
        plate.style.flexDirection = FlexDirection.Column;
        plate.style.paddingLeft = 14f;
        plate.style.paddingRight = 18f;
        plate.style.paddingTop = 9f;
        plate.style.paddingBottom = 10f;
        plate.style.backgroundColor = new Color(0.035f, 0.047f, 0.041f, 0.82f);
        plate.style.borderLeftWidth = 2f;
        plate.style.borderLeftColor = new Color(0.82f, 0.66f, 0.36f, 1f);

        Label caption = new Label("СИД МИРА");
        caption.pickingMode = PickingMode.Ignore;
        caption.style.fontSize = 9f;
        caption.style.unityFontStyleAndWeight = FontStyle.Bold;
        caption.style.color = new Color(0.67f, 0.67f, 0.61f, 1f);
        caption.style.marginBottom = 2f;

        seedValueLabel = new Label("--------");
        seedValueLabel.pickingMode = PickingMode.Ignore;
        seedValueLabel.style.fontSize = 16f;
        seedValueLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
        seedValueLabel.style.color = new Color(0.91f, 0.75f, 0.46f, 1f);

        plate.Add(caption);
        plate.Add(seedValueLabel);
        root.Add(plate);
    }

    private void SetSeedLabel(string value)
    {
        if (seedValueLabel != null)
            seedValueLabel.text = value;
    }

    private static Behaviour FindCameraBrain(Camera camera)
    {
        Behaviour[] components = camera.GetComponents<Behaviour>();
        for (int i = 0; i < components.Length; i++)
        {
            Behaviour component = components[i];
            if (component != null && component.GetType().Name == "CinemachineBrain")
                return component;
        }

        return null;
    }

    private static Transform FindChild(Transform root, string childName)
    {
        if (root == null)
            return null;

        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name == childName)
                return children[i];
        }

        return null;
    }

    private static System.Random CreateRandom()
    {
        unchecked
        {
            int seed = (int)DateTime.UtcNow.Ticks ^ Environment.TickCount;
            return new System.Random(seed);
        }
    }
}
