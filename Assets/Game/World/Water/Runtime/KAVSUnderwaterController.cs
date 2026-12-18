using HardArtcore.ShoreLine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KAVS.Water
{
    /// <summary>One controller per player camera. Selects the nearest active ShoreLine surface.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("KAVS/Water/Подводная среда")]
    public sealed class KAVSUnderwaterController : MonoBehaviour
    {
        [SerializeField] Camera targetCamera;

        [Header("Определение погружения")]
        [Min(0f)] public float enterDepth = 0.08f;
        [Min(0f)] public float exitDepth = 0.16f;
        [Min(0.01f)] public float transitionSpeed = 4f;

        [Header("Подводная атмосфера")]
        public Color underwaterFogColor = new Color(0.035f, 0.30f, 0.38f, 1f);
        public Color underwaterBackground = new Color(0.012f, 0.085f, 0.13f, 1f);
        [Min(0f)] public float shallowFogDensity = 0.018f;
        [Min(0f)] public float deepFogDensity = 0.065f;
        [Min(1f)] public float fullFogDepth = 24f;
        [Range(-100f, 0f)] public float saturation = -22f;
        [Range(-2f, 0f)] public float exposure = -0.32f;
        [Range(0f, 1f)] public float vignette = 0.18f;

        Volume underwaterVolume;
        VolumeProfile runtimeProfile;
        ColorAdjustments colorAdjustments;
        Vignette vignetteEffect;

        bool submerged;
        float blend;
        bool originalFog;
        FogMode originalFogMode;
        float originalFogDensity;
        float originalLinearFogStart;
        float originalLinearFogEnd;
        Color originalFogColor;
        CameraClearFlags originalClearFlags;
        Color originalBackground;
        bool cameraStateCaptured;

        public bool IsSubmerged => submerged;
        public float Blend => blend;

        void Awake()
        {
            if (targetCamera == null)
                targetCamera = GetComponent<Camera>();
            if (targetCamera == null)
                targetCamera = Camera.main;

            originalFog = RenderSettings.fog;
            originalFogMode = RenderSettings.fogMode;
            originalFogDensity = RenderSettings.fogDensity;
            originalLinearFogStart = RenderSettings.fogStartDistance;
            originalLinearFogEnd = RenderSettings.fogEndDistance;
            originalFogColor = RenderSettings.fogColor;

            CaptureCameraState();
            CreateUnderwaterVolume();
        }

        public void Configure(Camera camera)
        {
            if (camera == null) return;
            targetCamera = camera;
            CaptureCameraState();
        }

        void LateUpdate()
        {
            if (targetCamera == null)
                targetCamera = Camera.main;
            if (targetCamera == null)
                return;

            CaptureCameraState();

            // Resolve every frame: a player can move from the ocean into a separately elevated pond.
            WaterSurface water = WaterSurface.Find(targetCamera.transform.position);
            if (water == null || !water.isActiveAndEnabled)
            {
                submerged = false;
                blend = Mathf.MoveTowards(blend, 0f, transitionSpeed * Time.unscaledDeltaTime);
                ApplyUnderwaterEnvironment(0f);
                return;
            }

            float signedDepth = water.SampleHeight(targetCamera.transform.position) - targetCamera.transform.position.y;
            if (!submerged && signedDepth > enterDepth)
                submerged = true;
            else if (submerged && signedDepth < -exitDepth)
                submerged = false;

            blend = Mathf.MoveTowards(blend, submerged ? 1f : 0f, transitionSpeed * Time.unscaledDeltaTime);
            ApplyUnderwaterEnvironment(Mathf.Max(0f, signedDepth));
        }

        void CaptureCameraState()
        {
            if (targetCamera == null || cameraStateCaptured)
                return;

            originalClearFlags = targetCamera.clearFlags;
            originalBackground = targetCamera.backgroundColor;
            cameraStateCaptured = true;
        }

        void CreateUnderwaterVolume()
        {
            GameObject volumeObject = new GameObject("KAVS Underwater Volume");
            volumeObject.hideFlags = HideFlags.HideAndDontSave;

            underwaterVolume = volumeObject.AddComponent<Volume>();
            underwaterVolume.isGlobal = true;
            underwaterVolume.priority = 1000f;
            underwaterVolume.weight = 0f;

            runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            runtimeProfile.name = "KAVS Underwater Runtime";
            runtimeProfile.hideFlags = HideFlags.HideAndDontSave;
            underwaterVolume.sharedProfile = runtimeProfile;

            colorAdjustments = runtimeProfile.Add<ColorAdjustments>(true);
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.postExposure.overrideState = true;

            vignetteEffect = runtimeProfile.Add<Vignette>(true);
            vignetteEffect.color.overrideState = true;
            vignetteEffect.intensity.overrideState = true;
            vignetteEffect.smoothness.overrideState = true;
            vignetteEffect.smoothness.value = 0.72f;
            vignetteEffect.color.value = new Color(0.01f, 0.12f, 0.18f, 1f);
        }

        void ApplyUnderwaterEnvironment(float depth)
        {
            if (blend <= 0.001f)
            {
                RestoreEnvironment();
                if (underwaterVolume != null)
                    underwaterVolume.weight = 0f;
                return;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            float depthFactor = Mathf.Clamp01(depth / Mathf.Max(fullFogDepth, 1f));
            float targetDensity = Mathf.Lerp(shallowFogDensity, deepFogDensity, depthFactor);
            RenderSettings.fogDensity = Mathf.Lerp(originalFogDensity, targetDensity, blend);
            RenderSettings.fogColor = Color.Lerp(originalFogColor, underwaterFogColor, blend);

            if (targetCamera != null)
            {
                targetCamera.clearFlags = CameraClearFlags.SolidColor;
                targetCamera.backgroundColor = Color.Lerp(originalBackground, underwaterBackground, blend);
            }

            if (underwaterVolume != null)
                underwaterVolume.weight = blend;

            if (colorAdjustments != null)
            {
                colorAdjustments.colorFilter.value = Color.Lerp(Color.white, new Color(0.56f, 0.86f, 0.91f, 1f), blend);
                colorAdjustments.saturation.value = saturation * blend;
                colorAdjustments.postExposure.value = exposure * blend;
            }

            if (vignetteEffect != null)
                vignetteEffect.intensity.value = vignette * blend;
        }

        void RestoreEnvironment()
        {
            RenderSettings.fog = originalFog;
            RenderSettings.fogMode = originalFogMode;
            RenderSettings.fogDensity = originalFogDensity;
            RenderSettings.fogStartDistance = originalLinearFogStart;
            RenderSettings.fogEndDistance = originalLinearFogEnd;
            RenderSettings.fogColor = originalFogColor;

            if (targetCamera != null && cameraStateCaptured)
            {
                targetCamera.clearFlags = originalClearFlags;
                targetCamera.backgroundColor = originalBackground;
            }
        }

        void OnDisable()
        {
            RestoreEnvironment();

            if (underwaterVolume != null)
            {
                if (Application.isPlaying) Destroy(underwaterVolume.gameObject);
                else DestroyImmediate(underwaterVolume.gameObject);
            }
            if (runtimeProfile != null)
            {
                if (Application.isPlaying) Destroy(runtimeProfile);
                else DestroyImmediate(runtimeProfile);
            }
        }

        void OnValidate()
        {
            enterDepth = Mathf.Max(0f, enterDepth);
            exitDepth = Mathf.Max(0f, exitDepth);
            transitionSpeed = Mathf.Max(0.01f, transitionSpeed);
            shallowFogDensity = Mathf.Max(0f, shallowFogDensity);
            deepFogDensity = Mathf.Max(0f, deepFogDensity);
            fullFogDepth = Mathf.Max(1f, fullFogDepth);
        }
    }
}
