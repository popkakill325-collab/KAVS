using UnityEngine;
using KAVS.World;
using StarterAssets;
using KAVS.Water;
using UnityEngine.SceneManagement;

/// <summary>
/// Applies the selected menu world to the dedicated gameplay scene before terrain streaming starts.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class KavsGameWorldBootstrap : MonoBehaviour
{
    [SerializeField] private InfiniteTerrain terrain;
    [SerializeField] private Transform playerRoot;
    [SerializeField, Min(10f)] private float fallRecoveryDepth = 30f;

    private CharacterController characterController;
    private FirstPersonController movementController;
    private Vector3 lastSafePosition;
    private Quaternion lastSafeRotation = Quaternion.identity;
    private bool hasSafePosition;
    private bool spawnTerrainReady;
    private bool characterControllerWasEnabled;
    private bool movementControllerWasEnabled;
    private Vector3 requestedSpawnPosition;
    private Quaternion requestedSpawnRotation = Quaternion.identity;
    private float recoveryCooldownUntil;

    private void Start()
    {
        if (SceneManager.GetActiveScene().name == KAVSGeneratorLab.SceneName)
        {
            InitializeGeneratorLab();
            return;
        }

        if (terrain == null)
            terrain = FindAnyObjectByType<InfiniteTerrain>();

        if (terrain == null || playerRoot == null)
        {
            Debug.LogError("[KAVS World Bootstrap] Terrain or Player reference is missing.");
            return;
        }

        if (!PlayerPrefs.HasKey(KavsMenu.SaveKey))
        {
            Debug.LogError("[KAVS World Bootstrap] No selected world was saved by the main menu.");
            return;
        }

        WorldSettings settings = JsonUtility.FromJson<WorldSettings>(
            PlayerPrefs.GetString(KavsMenu.SaveKey));

        if (settings == null)
        {
            Debug.LogError("[KAVS World Bootstrap] Saved world settings could not be read.");
            return;
        }

        terrain.enabled = false;
        terrain.seed = settings.seed != 0 ? settings.seed : 1337;
        ApplyGraphicsSettings(terrain);
        terrain.liftTargetAboveGround = false;
        terrain.target = playerRoot;

        characterController = playerRoot.GetComponent<CharacterController>();
        KAVSWaterInteractor.Ensure(playerRoot.gameObject);
        movementController = playerRoot.GetComponent<FirstPersonController>();

        Camera playerCamera = playerRoot.GetComponentInChildren<Camera>(true);
        if (playerCamera == null)
            playerCamera = Camera.main;
        if (playerCamera != null)
        {
            var underwater = playerCamera.GetComponent<KAVS.Water.KAVSUnderwaterController>();
            if (underwater == null)
                underwater = playerCamera.gameObject.AddComponent<KAVS.Water.KAVSUnderwaterController>();
            underwater.Configure(playerCamera);
        }

        characterControllerWasEnabled = characterController != null && characterController.enabled;
        movementControllerWasEnabled = movementController != null && movementController.enabled;

        // Freeze player physics/input while the first streamed Terrain collider is being created.
        if (movementController != null)
            movementController.enabled = false;
        if (characterController != null)
            characterController.enabled = false;

        requestedSpawnPosition = settings.hasSpawnPoint
            ? new Vector3(settings.spawnX, settings.spawnY, settings.spawnZ)
            : new Vector3(0f, 12f, 0f);
        requestedSpawnRotation = Quaternion.Euler(0f, settings.spawnYaw, 0f);
        playerRoot.SetPositionAndRotation(requestedSpawnPosition, requestedSpawnRotation);
        spawnTerrainReady = false;
        hasSafePosition = false;

        Transform cameraTarget = FindChild(playerRoot, "PlayerCameraRoot");
        if (cameraTarget == null)
            cameraTarget = FindChild(playerRoot, "CinemachineCameraTarget");
        if (cameraTarget != null)
            cameraTarget.localRotation = Quaternion.Euler(8f, 0f, 0f);

        terrain.treeDensity = Mathf.Clamp01(settings.trees / 100f);
        terrain.rockDensity = Mathf.Clamp01(settings.resources / 100f);
        terrain.enabled = true;
        terrain.Rebuild();

        Debug.Log($"[KAVS World Bootstrap] Loaded seed {terrain.seed} at {requestedSpawnPosition}.");
    }

    private void InitializeGeneratorLab()
    {
        if (terrain == null)
            terrain = FindAnyObjectByType<InfiniteTerrain>();

        if (terrain == null || playerRoot == null)
        {
            Debug.LogError("[KAVS Generator Lab] Terrain or Player reference is missing.");
            return;
        }

        terrain.enabled = false;
        TerrainRuntimePanel runtimePanel = terrain.GetComponent<TerrainRuntimePanel>();
        if (runtimePanel != null)
            runtimePanel.enabled = false;

        characterController = playerRoot.GetComponent<CharacterController>();
        movementController = playerRoot.GetComponent<FirstPersonController>();
        if (characterController == null || movementController == null)
        {
            Debug.LogError("[KAVS Generator Lab] Player requires CharacterController and FirstPersonController.");
            return;
        }

        KAVSGeneratorLab lab = terrain.GetComponent<KAVSGeneratorLab>();
        if (lab == null)
            lab = terrain.gameObject.AddComponent<KAVSGeneratorLab>();
        lab.Initialize(playerRoot, characterController, movementController);
        Debug.Log("[KAVS Generator Lab] Dedicated test world initialized.");
    }

    private void Update()
    {
        if (terrain == null || playerRoot == null || !terrain.enabled ||
            Time.unscaledTime < recoveryCooldownUntil)
            return;

        if (!spawnTerrainReady)
        {
            if (!terrain.IsColliderReadyAt(requestedSpawnPosition.x, requestedSpawnPosition.z))
                return;

            float groundHeight = terrain.SampleHeight(requestedSpawnPosition.x, requestedSpawnPosition.z);
            Vector3 stableSpawn = new Vector3(
                requestedSpawnPosition.x,
                groundHeight + 0.35f,
                requestedSpawnPosition.z);

            playerRoot.SetPositionAndRotation(stableSpawn, requestedSpawnRotation);
            Physics.SyncTransforms();

            if (characterController != null)
                characterController.enabled = characterControllerWasEnabled;
            if (movementController != null)
                movementController.enabled = movementControllerWasEnabled;
            if (movementControllerWasEnabled)
                movementController.ResetAfterTeleport();

            spawnTerrainReady = true;
            lastSafePosition = playerRoot.position;
            lastSafeRotation = playerRoot.rotation;
            hasSafePosition = true;
            recoveryCooldownUntil = Time.unscaledTime + 1f;
            return;
        }

        Vector3 position = playerRoot.position;
        float surfaceHeight = terrain.SampleHeight(position.x, position.z);
        if (!float.IsNaN(surfaceHeight) && !float.IsInfinity(surfaceHeight) &&
            position.y < surfaceHeight - fallRecoveryDepth)
        {
            RecoverPlayer();
            return;
        }

        if (characterController != null && characterController.enabled &&
            characterController.isGrounded &&
            (float.IsNaN(surfaceHeight) || position.y >= surfaceHeight - 2f))
        {
            lastSafePosition = position;
            lastSafeRotation = playerRoot.rotation;
            hasSafePosition = true;
        }
    }

    private void RecoverPlayer()
    {
        Vector3 destination = hasSafePosition ? lastSafePosition : playerRoot.position;
        if (!hasSafePosition)
            destination.y = terrain.SampleHeight(destination.x, destination.z) + 2f;

        Quaternion rotation = hasSafePosition ? lastSafeRotation : playerRoot.rotation;
        bool controllerWasEnabled = characterController != null && characterController.enabled;
        if (controllerWasEnabled) characterController.enabled = false;

        playerRoot.SetPositionAndRotation(destination + Vector3.up * 0.25f, rotation);

        if (controllerWasEnabled) characterController.enabled = true;
        if (movementController != null) movementController.ResetAfterTeleport();

        lastSafePosition = playerRoot.position;
        lastSafeRotation = playerRoot.rotation;
        hasSafePosition = true;
        recoveryCooldownUntil = Time.unscaledTime + 1.5f;

        Debug.LogWarning("[KAVS World Bootstrap] Player fell below the terrain and was returned to the last safe position.");
    }

    private static void ApplyGraphicsSettings(InfiniteTerrain terrain)
    {
        int distancePreset = Mathf.Clamp(PlayerPrefs.GetInt("kavs.viewDistance", 1), 0, 4);
        int[] viewDistances = { 2, 4, 6, 8, 10 };
        terrain.viewRadius = viewDistances[distancePreset];

        // Unity Terrain controls its internal tessellation through screen-space heightmap error.
        // Lower error means more detail and more rendering cost.
        int detailPreset = Mathf.Clamp(PlayerPrefs.GetInt("kavs.terrainDetail", 2), 0, 3);
        // Screen-space error: Low 28 px, Medium 20 px, High 12 px, Ultra 8 px.
        float[] pixelErrors = { 28f, 20f, 12f, 8f };
        terrain.terrainHeightmapPixelError = pixelErrors[detailPreset];

        // High and lower tiers cap render geometry at half heightmap resolution (one quarter of max triangles).
        // Ultra is the only tier that allows the full 65x65 heightmap LOD.
        int[] maximumLods = { 1, 1, 1, 0 };
        terrain.terrainHeightmapMaximumLOD = maximumLods[detailPreset];
    }

    private static Transform FindChild(Transform root, string childName)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name == childName)
                return children[i];
        }

        return null;
    }
}
