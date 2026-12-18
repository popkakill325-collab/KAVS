using UnityEngine;
using LowPolyLand;
using StarterAssets;

/// <summary>
/// Applies the selected menu world to the dedicated gameplay scene before terrain streaming starts.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class KavsGameWorldBootstrap : MonoBehaviour
{
    [SerializeField] private InfiniteLowPolyTerrain terrain;
    [SerializeField] private Transform playerRoot;
    [SerializeField, Min(10f)] private float fallRecoveryDepth = 30f;

    private CharacterController characterController;
    private ThirdPersonController movementController;
    private Vector3 lastSafePosition;
    private Quaternion lastSafeRotation = Quaternion.identity;
    private bool hasSafePosition;
    private float recoveryCooldownUntil;

    private void Start()
    {
        if (terrain == null)
            terrain = FindFirstObjectByType<InfiniteLowPolyTerrain>();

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

        Vector3 spawn = settings.hasSpawnPoint
            ? new Vector3(settings.spawnX, settings.spawnY + 0.15f, settings.spawnZ)
            : new Vector3(0f, 12f, 0f);

        playerRoot.SetPositionAndRotation(
            spawn,
            Quaternion.Euler(0f, settings.spawnYaw, 0f));

        characterController = playerRoot.GetComponent<CharacterController>();
        movementController = playerRoot.GetComponent<ThirdPersonController>();
        lastSafePosition = playerRoot.position;
        lastSafeRotation = playerRoot.rotation;
        hasSafePosition = true;

        Transform cameraTarget = FindChild(playerRoot, "CinemachineCameraTarget");
        if (cameraTarget != null)
            cameraTarget.rotation = Quaternion.Euler(8f, settings.spawnYaw, 0f);

        terrain.treeDensity = Mathf.Clamp01(settings.trees / 100f);
        terrain.rockDensity = Mathf.Clamp01(settings.resources / 100f);
        terrain.enabled = true;
        terrain.Rebuild();

        Debug.Log($"[KAVS World Bootstrap] Loaded seed {terrain.seed} at {spawn}.");
    }

    private void Update()
    {
        if (terrain == null || playerRoot == null || !terrain.enabled ||
            Time.unscaledTime < recoveryCooldownUntil)
            return;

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

    private static void ApplyGraphicsSettings(InfiniteLowPolyTerrain terrain)
    {
        int distancePreset = Mathf.Clamp(PlayerPrefs.GetInt("kavs.viewDistance", 1), 0, 5);
        int[] viewDistances = { 2, 4, 6, 8, 12, 16 };
        terrain.viewRadius = viewDistances[distancePreset];

        // Detail controls LOD transition distances independently from view distance.
        int detailPreset = Mathf.Clamp(PlayerPrefs.GetInt("kavs.terrainDetail", 2), 0, 3);
        switch (detailPreset)
        {
            case 0: // Low
                terrain.lodRadius0 = 1f;
                terrain.lodRadius1 = 2.5f;
                terrain.lodRadius2 = 4.5f;
                break;
            case 1: // Medium
                terrain.lodRadius0 = 1.5f;
                terrain.lodRadius1 = 3.5f;
                terrain.lodRadius2 = 6.5f;
                break;
            case 2: // High
                terrain.lodRadius0 = 2.2f;
                terrain.lodRadius1 = 5.5f;
                terrain.lodRadius2 = 9.5f;
                break;
            default: // Ultra
                terrain.lodRadius0 = 3f;
                terrain.lodRadius1 = 7f;
                terrain.lodRadius2 = 11f;
                break;
        }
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
