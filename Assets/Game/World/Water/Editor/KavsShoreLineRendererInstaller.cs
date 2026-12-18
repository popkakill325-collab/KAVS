#if UNITY_EDITOR
using HardArtcore.ShoreLine;
using HardArtcore.ShoreLine.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace KAVS.Water.Editor
{
    /// <summary>Installs the ShoreLine RenderGraph feature into every URP renderer used by KAVS.</summary>
    [InitializeOnLoad]
    internal static class KavsShoreLineRendererInstaller
    {
        static KavsShoreLineRendererInstaller()
        {
            EditorApplication.delayCall += InstallActiveRenderers;
        }

        [MenuItem("KAVS/Water/Install ShoreLine Renderer Features")]
        static void InstallFromMenu()
        {
            InstallActiveRenderers();
        }

        static void InstallActiveRenderers()
        {
            if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            if (ShoreLineSetup.CompatibilityModeOn)
            {
                Debug.LogError("[KAVS Water] ShoreLine requires URP Render Graph. Disable URP Compatibility Mode in Project Settings > Graphics.");
                return;
            }

            int installed = 0;
            foreach (UniversalRendererData renderer in ShoreLineSetup.ActiveRenderers())
            {
                if (renderer == null) continue;

                ShoreLineSetup.Install(renderer);

                for (int i = 0; i < renderer.rendererFeatures.Count; i++)
                {
                    if (!(renderer.rendererFeatures[i] is ShoreLineFeature feature))
                        continue;

                    bool mobile = renderer.name.IndexOf("Mobile", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    int resolution = mobile ? 256 : 512;
                    float worldSize = mobile ? 96f : 128f;
                    if (feature.settings.bufferResolution != resolution ||
                        !Mathf.Approximately(feature.settings.bufferWorldSize, worldSize) ||
                        !feature.settings.requestOpaqueTexture)
                    {
                        feature.settings.bufferResolution = resolution;
                        feature.settings.bufferWorldSize = worldSize;
                        feature.settings.requestOpaqueTexture = true;
                        EditorUtility.SetDirty(feature);
                        renderer.SetDirty();
                    }
                    installed++;
                }
            }

            AssetDatabase.SaveAssets();
            if (installed == 0)
                Debug.LogWarning("[KAVS Water] No active URP RendererData found. Check the PC and Mobile Render Pipeline Assets.");
            else
                Debug.Log($"[KAVS Water] ShoreLine is installed on {installed} active URP renderer(s).");
        }
    }
}
#endif
