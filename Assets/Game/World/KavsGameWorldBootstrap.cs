using System;
using System.Collections;
using KinematicCharacterController;
using KinematicCharacterController.Examples;
using KAVS.Audio;
using KAVS.Character;
using KAVS.Water;
using KAVS.World;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Loads the selected world and creates the local first-person KCC player.
/// The spawn comes from KavsMenuWorldPreview and is never re-rolled in gameplay.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class KavsGameWorldBootstrap : MonoBehaviour
{
    private const float FirstPersonEyeHeight = 1.65f;
    private const float SpawnColliderTimeoutSeconds = 30f;
    private const float SpawnGroundOffset = 0.02f;

    [SerializeField] private InfiniteTerrain terrain;
    [SerializeField] private InputActionAsset playerInputActions;

    private IEnumerator Start()
    {
        if (terrain == null)
            terrain = FindAnyObjectByType<InfiniteTerrain>();

        if (terrain == null)
        {
            Debug.LogError("[KAVS World Bootstrap] Terrain reference is missing.", this);
            yield break;
        }

        if (!PlayerPrefs.HasKey(KavsMenu.SaveKey))
        {
            Debug.LogError("[KAVS World Bootstrap] No selected world was saved by the main menu.", this);
            yield break;
        }

        WorldSettings settings = null;
        Exception settingsParseException = null;
        try
        {
            settings = JsonUtility.FromJson<WorldSettings>(
                PlayerPrefs.GetString(KavsMenu.SaveKey));
        }
        catch (Exception exception)
        {
            settingsParseException = exception;
        }

        if (settingsParseException != null)
        {
            Debug.LogError("[KAVS World Bootstrap] Saved world settings could not be parsed.", this);
            Debug.LogException(settingsParseException, this);
            yield break;
        }

        if (settings == null)
        {
            Debug.LogError("[KAVS World Bootstrap] Saved world settings are empty or invalid.", this);
            yield break;
        }

        if (settings.felledTreeIds == null)
            settings.felledTreeIds = new System.Collections.Generic.List<string>();

        terrain.ConfigureTreePersistence(settings.felledTreeIds, id =>
        {
            if (settings.felledTreeIds.Contains(id))
                return;

            settings.felledTreeIds.Add(id);
            PlayerPrefs.SetString(KavsMenu.SaveKey, JsonUtility.ToJson(settings));
            PlayerPrefs.Save();
        });

        if (settings.seed == 0 || !settings.hasSpawnPoint ||
            !IsFinite(settings.spawnX) || !IsFinite(settings.spawnY) ||
            !IsFinite(settings.spawnZ) || !IsFinite(settings.spawnYaw))
        {
            Debug.LogError(
                "[KAVS World Bootstrap] The save has no valid seed-based spawn point. " +
                "Return to the main menu so it can select and persist the spawn for this seed.",
                this);
            yield break;
        }

        Camera worldCamera = Camera.main;
        if (worldCamera == null)
        {
            Debug.LogError("[KAVS World Bootstrap] Main Camera is missing.", this);
            yield break;
        }

        if (playerInputActions == null)
        {
            Debug.LogError(
                "[KAVS World Bootstrap] InputSystem_Actions InputActionAsset reference is missing.",
                this);
            yield break;
        }

        Vector3 savedSpawn = new Vector3(settings.spawnX, settings.spawnY, settings.spawnZ);
        Quaternion spawnRotation = Quaternion.Euler(0f, settings.spawnYaw, 0f);

        // Keep the camera live during world streaming, positioned at the persisted FPS spawn.
        // The Terrain target follows it until the collision tile is fully published.
        worldCamera.transform.SetPositionAndRotation(
            savedSpawn + Vector3.up * FirstPersonEyeHeight,
            spawnRotation);

        KAVSUnderwaterController underwater =
            worldCamera.GetComponent<KAVSUnderwaterController>();
        if (underwater == null)
            underwater = worldCamera.gameObject.AddComponent<KAVSUnderwaterController>();
        underwater.Configure(worldCamera);

        terrain.enabled = false;
        terrain.seed = settings.seed;
        ApplyGraphicsSettings(terrain);
        terrain.liftTargetAboveGround = false;
        terrain.treeDensity = Mathf.Clamp01(settings.trees / 100f);
        terrain.rockDensity = Mathf.Clamp01(settings.resources / 100f);
        terrain.target = worldCamera.transform;
        terrain.enabled = true;
        terrain.Rebuild();

        float colliderDeadline = Time.realtimeSinceStartup + SpawnColliderTimeoutSeconds;
        while (Time.realtimeSinceStartup < colliderDeadline &&
               !terrain.IsColliderReadyAt(savedSpawn.x, savedSpawn.z))
        {
            yield return null;
        }

        if (!terrain.IsColliderReadyAt(savedSpawn.x, savedSpawn.z))
        {
            Debug.LogError(
                $"[KAVS World Bootstrap] TerrainCollider did not become ready at the saved " +
                $"spawn ({savedSpawn.x:0.0}, {savedSpawn.z:0.0}) within " +
                $"{SpawnColliderTimeoutSeconds:0} seconds. The player was not enabled.",
                this);
            yield break;
        }

        float groundHeight = terrain.SampleHeight(savedSpawn.x, savedSpawn.z);
        if (!IsFinite(groundHeight))
        {
            Debug.LogError("[KAVS World Bootstrap] Terrain returned a non-finite spawn height.", this);
            yield break;
        }

        GameObject playerRoot = null;
        Exception playerCreationException = null;
        try
        {
            // The player has a collision capsule only. No visible third-person body,
            // Unity CharacterController or Rigidbody is created for the local FPS player.
            playerRoot = new GameObject("Player (KCC FPS)");
            playerRoot.SetActive(false);
            playerRoot.transform.SetPositionAndRotation(
                new Vector3(savedSpawn.x, groundHeight + SpawnGroundOffset, savedSpawn.z),
                spawnRotation);

            CapsuleCollider capsule = playerRoot.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = 0.5f;
            capsule.height = 2f;
            capsule.center = Vector3.up;
            capsule.isTrigger = false;

            KinematicCharacterMotor motor =
                playerRoot.AddComponent<KinematicCharacterMotor>();
            ExampleCharacterController character =
                playerRoot.AddComponent<ExampleCharacterController>();
            character.Motor = motor;

            Transform view = new GameObject("First Person View").transform;
            view.SetParent(playerRoot.transform, false);
            view.localPosition = Vector3.up * FirstPersonEyeHeight;
            view.localRotation = Quaternion.identity;

            // Reparent only after Terrain collision is ready, so loading never disables
            // the only active game camera.
            worldCamera.transform.SetParent(view, false);
            worldCamera.transform.localPosition = Vector3.zero;
            worldCamera.transform.localRotation = Quaternion.identity;

            KAVSKCCFirstPersonInput input =
                playerRoot.AddComponent<KAVSKCCFirstPersonInput>();
            input.Configure(character, worldCamera.transform, playerInputActions);
            KAVSWaterInteractor.Ensure(playerRoot);
            KAVSPlayerAudio.Ensure(playerRoot);

            terrain.target = playerRoot.transform;
            playerRoot.SetActive(true);
            Physics.SyncTransforms();
        }
        catch (Exception exception)
        {
            if (worldCamera != null)
            {
                worldCamera.transform.SetParent(null, true);
                terrain.target = worldCamera.transform;
            }

            if (playerRoot != null)
                Destroy(playerRoot);

            playerCreationException = exception;
        }

        if (playerCreationException != null)
        {
            Debug.LogError("[KAVS World Bootstrap] Failed to create the first-person KCC player.", this);
            Debug.LogException(playerCreationException, this);
            yield break;
        }

        Debug.Log(
            $"[KAVS World Bootstrap] Spawned first-person KCC player for seed {terrain.seed} " +
            $"at {playerRoot.transform.position}. Spawn restored from world settings.",
            this);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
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

        // Low and Medium cap render geometry at half heightmap resolution. High and Ultra keep the full
        // 65x65 LOD, so the rendered ground matches the 1 m collider and prop heights near the camera.
        int[] maximumLods = { 1, 1, 0, 0 };
        terrain.terrainHeightmapMaximumLOD = maximumLods[detailPreset];
    }
}
