using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class KavsGraphicsSettings
{
    public const string PresetKey = "kavs.graphicsPreset";
    public const int DefaultPreset = 2;
    public static event Action<int> PresetChanged;
    public static int CurrentPreset => Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, DefaultPreset), 0, 3);

    public static void Apply(int presetIndex)
    {
        int index = Mathf.Clamp(presetIndex, 0, 3);
        PlayerPrefs.SetInt(PresetKey, index);
        float renderScale, shadowDistance;
        int shadowCascades;
        SoftShadowQuality softShadowQuality;
        switch (index)
        {
            case 0:
                renderScale = 0.75f; shadowDistance = 22f; shadowCascades = 1;
                softShadowQuality = SoftShadowQuality.Low;
                break;
            case 1:
                renderScale = 0.88f; shadowDistance = 35f; shadowCascades = 2;
                softShadowQuality = SoftShadowQuality.Medium;
                break;
            case 3:
                renderScale = 1.10f; shadowDistance = 60f; shadowCascades = 4;
                softShadowQuality = SoftShadowQuality.High;
                break;
            default:
                renderScale = 1f; shadowDistance = 50f; shadowCascades = 4;
                softShadowQuality = SoftShadowQuality.High;
                break;
        }
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline != null)
        {
            pipeline.renderScale = renderScale;
            pipeline.shadowDistance = shadowDistance;
            pipeline.shadowCascadeCount = shadowCascades;
        }
        ApplyDirectionalLightShadowQuality(softShadowQuality);
        PresetChanged?.Invoke(index);
    }

    static void ApplyDirectionalLightShadowQuality(SoftShadowQuality quality)
    {
        Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (Light light in lights)
        {
            if (light == null || light.type != LightType.Directional) continue;
            UniversalAdditionalLightData data = light.GetComponent<UniversalAdditionalLightData>();
            if (data == null) continue;
            data.usePipelineSettings = false;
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
