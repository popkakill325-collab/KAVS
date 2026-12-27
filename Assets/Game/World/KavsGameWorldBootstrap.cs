using UnityEngine;
using KAVS.World;
using KAVS.Water;

/// <summary>
/// Applies selected world settings and anchors terrain/ocean systems to the scene camera.
/// This bootstrap owns no player, input, locomotion or collision recovery.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class KavsGameWorldBootstrap : MonoBehaviour
{
    [SerializeField] private InfiniteTerrain terrain;

    private void Start()
    {
        if (terrain == null)
            terrain = FindAnyObjectByType<InfiniteTerrain>();

        if (terrain == null)
        {
            Debug.LogError("[KAVS World Bootstrap] Terrain reference is missing.");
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

        Camera worldCamera = Camera.main;
        terrain.enabled = false;
        terrain.seed = settings.seed != 0 ? settings.seed : 1337;
        ApplyGraphicsSettings(terrain);
        terrain.liftTargetAboveGround = true;
        terrain.target = worldCamera != null ? worldCamera.transform : null;

        if (worldCamera != null)
        {
            KAVSUnderwaterController underwater =
                worldCamera.GetComponent<KAVSUnderwaterController>();
            if (underwater == null)
                underwater = worldCamera.gameObject.AddComponent<KAVSUnderwaterController>();
            underwater.Configure(worldCamera);
        }

        terrain.treeDensity = Mathf.Clamp01(settings.trees / 100f);
        terrain.rockDensity = Mathf.Clamp01(settings.resources / 100f);

        terrain.enabled = true;
        terrain.Rebuild();

        Debug.Log($"[KAVS World Bootstrap] Loaded seed {terrain.seed}.");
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
