using UnityEngine;
using LowPolyLand;

/// <summary>
/// Applies the selected menu world to the dedicated gameplay scene before terrain streaming starts.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class KavsGameWorldBootstrap : MonoBehaviour
{
    [SerializeField] private InfiniteLowPolyTerrain terrain;
    [SerializeField] private Transform playerRoot;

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
        terrain.liftTargetAboveGround = false;
        terrain.target = playerRoot;

        Vector3 spawn = settings.hasSpawnPoint
            ? new Vector3(settings.spawnX, settings.spawnY + 0.15f, settings.spawnZ)
            : new Vector3(0f, 12f, 0f);

        playerRoot.SetPositionAndRotation(
            spawn,
            Quaternion.Euler(0f, settings.spawnYaw, 0f));

        Transform cameraTarget = FindChild(playerRoot, "CinemachineCameraTarget");
        if (cameraTarget != null)
            cameraTarget.rotation = Quaternion.Euler(8f, settings.spawnYaw, 0f);

        terrain.treeDensity = Mathf.Clamp01(settings.trees / 100f);
        terrain.rockDensity = Mathf.Clamp01(settings.resources / 100f);
        terrain.enabled = true;
        terrain.Rebuild();

        Debug.Log($"[KAVS World Bootstrap] Loaded seed {terrain.seed} at {spawn}.");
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
