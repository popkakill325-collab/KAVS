using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class KavsGraphicsSettings
{
    public const string PresetKey = "kavs.graphicsPreset";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void RegisterSceneSettings()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(
        UnityEngine.SceneManagement.Scene scene,
        UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        Apply(CurrentPreset);
    }
    public const int DefaultPreset = 2;
    public static event Action<int> PresetChanged;
    public static int CurrentPreset => Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, DefaultPreset), 0, 3);

    public static void Apply(int presetIndex)
    {
        int index = Mathf.Clamp(presetIndex, 0, 3);
        PlayerPrefs.SetInt(PresetKey, index);
        float renderScale, shadowDistance;
        int shadowCascades, shadowMapResolution;
        SoftShadowQuality softShadowQuality;
        switch (index)
        {
            case 0:
                renderScale = 0.75f; shadowDistance = 60f; shadowCascades = 2; shadowMapResolution = 1024;
                softShadowQuality = SoftShadowQuality.Low;
                break;
            case 1:
                renderScale = 0.88f; shadowDistance = 90f; shadowCascades = 2; shadowMapResolution = 1024;
                softShadowQuality = SoftShadowQuality.Medium;
                break;
            case 3:
                renderScale = 1.10f; shadowDistance = 150f; shadowCascades = 4; shadowMapResolution = 4096;
                softShadowQuality = SoftShadowQuality.High;
                break;
            default:
                renderScale = 1f; shadowDistance = 120f; shadowCascades = 4; shadowMapResolution = 2048;
                softShadowQuality = SoftShadowQuality.High;
                break;
        }
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline != null)
        {
#if UNITY_EDITOR
            RememberEditorValues(pipeline);
#endif
            pipeline.renderScale = renderScale;
            pipeline.shadowDistance = shadowDistance;
            pipeline.shadowCascadeCount = shadowCascades;
            pipeline.mainLightShadowmapResolution = shadowMapResolution;
        }
        ApplyDirectionalLightShadowQuality(softShadowQuality);
        PresetChanged?.Invoke(index);
    }

#if UNITY_EDITOR
    // In the Editor these setters change the project asset itself, so put it back after Play Mode.
    static void RememberEditorValues(UniversalRenderPipelineAsset asset)
    {
        if (!Application.isPlaying || rememberedAssets.Contains(asset)) return;
        rememberedAssets.Add(asset);

        float scale = asset.renderScale, distance = asset.shadowDistance;
        int cascades = asset.shadowCascadeCount, resolution = asset.mainLightShadowmapResolution;

        void Restore(UnityEditor.PlayModeStateChange state)
        {
            if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            UnityEditor.EditorApplication.playModeStateChanged -= Restore;
            rememberedAssets.Remove(asset);
            if (asset == null) return;
            asset.renderScale = scale;
            asset.shadowDistance = distance;
            asset.shadowCascadeCount = cascades;
            asset.mainLightShadowmapResolution = resolution;
        }

        UnityEditor.EditorApplication.playModeStateChanged += Restore;
    }

    static readonly System.Collections.Generic.HashSet<UniversalRenderPipelineAsset> rememberedAssets = new();
#endif

    static void ApplyDirectionalLightShadowQuality(SoftShadowQuality quality)
    {
        Light[] lights = UnityEngine.Object.FindObjectsByType<Light>();
        foreach (Light light in lights)
        {
            if (light == null || light.type != LightType.Directional) continue;
            UniversalAdditionalLightData data = light.GetComponent<UniversalAdditionalLightData>();
            if (data == null) continue;
            // Keep the Light's shadow-bias mode intact; this property controls filtering quality only.
            data.softShadowQuality = quality;
        }
    }

    public static string GetDesktopWaterResourceName() => CurrentPreset switch
    {
        0 => "KAVS_Water_Desktop_Low",
        1 => "KAVS_Water_Desktop_Medium",
        _ => null
    };

    public static string GetStillWaterResourceName() => CurrentPreset switch
    {
        0 => "KAVS_Water_Still_Low",
        1 => "KAVS_Water_Still_Medium",
        _ => null
    };
}
