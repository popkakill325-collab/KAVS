using HardArtcore.ShoreLine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KAVS.Water
{
    /// <summary>
    /// One controller per player camera. Selects the nearest active ShoreLine surface and drives
    /// underwater fog, color grading, world-projected caustics and suspended particles.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("KAVS/Water/Подводная среда")]
    public sealed class KAVSUnderwaterController : MonoBehaviour
    {
        static readonly int UnderwaterBlendId = Shader.PropertyToID("_UnderwaterBlend");
        static readonly int WaterHeightId = Shader.PropertyToID("_WaterHeight");
        static readonly int MaxDepthId = Shader.PropertyToID("_MaxDepth");
        static readonly int UnderwaterFogColorId = Shader.PropertyToID("_UnderwaterFogColor");
        static readonly int UnderwaterFogDensityId = Shader.PropertyToID("_UnderwaterFogDensity");
        static readonly int CausticsIntensityId = Shader.PropertyToID("_CausticsIntensity");
        static readonly int CausticsTilingId = Shader.PropertyToID("_CausticsTiling");
        static readonly int CausticsSpeedId = Shader.PropertyToID("_CausticsSpeed");
        static readonly int CausticsTintId = Shader.PropertyToID("_CausticsTint");

        [SerializeField] Camera targetCamera;

        [Header("Определение погружения")]
        [Min(0f)] public float enterDepth = 0.025f;
        [Min(0f)] public float exitDepth = 0.10f;
        [Min(0.01f)] public float transitionSpeed = 6f;

        [Header("Подводная атмосфера")]
        public Color underwaterFogColor = new Color(0.035f, 0.30f, 0.38f, 1f);
        public Color underwaterBackground = new Color(0.012f, 0.085f, 0.13f, 1f);
        [Min(0f)] public float shallowFogDensity = 0.026f;
        [Min(0f)] public float deepFogDensity = 0.075f;
        [Min(1f)] public float fullFogDepth = 24f;
        [Range(-100f, 0f)] public float saturation = -22f;
        [Range(-2f, 0f)] public float exposure = -0.32f;
        [Range(0f, 1f)] public float vignette = 0.18f;
        [Range(0f, 0.2f)] public float underwaterChromaticAberration = 0.045f;
        [Range(-0.1f, 0.1f)] public float underwaterLensDistortion = -0.025f;

        [Header("Каустики под водой")]
        [Range(0f, 1f)] public float causticsIntensity = 0.56f;
        [Min(0.01f)] public float causticsTiling = 0.31f;
        [Min(0f)] public float causticsSpeed = 0.055f;
        [Min(0.1f)] public float causticsMaxDepth = 22f;
        public Color causticsTint = new Color(0.42f, 0.86f, 0.88f, 1f);

        [Header("Частицы в толще воды")]
        [Range(0f, 60f)] public float suspendedParticleRate = 30f;
        [Min(1f)] public float particleRadius = 9.5f;

        Volume underwaterVolume;
        VolumeProfile runtimeProfile;
        ColorAdjustments colorAdjustments;
        Vignette vignetteEffect;
        ChromaticAberration chromaticAberration;
        LensDistortion lensDistortion;

        GameObject causticsOverlay;
        Mesh causticsOverlayMesh;
        Material causticsMaterial;
        float effectiveCausticsIntensity;

        GameObject particlesObject;
        ParticleSystem suspendedParticles;
        Material particlesMaterial;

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
        DepthTextureMode originalDepthTextureMode;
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

            KavsGraphicsSettings.PresetChanged += OnGraphicsPresetChanged;
            OnGraphicsPresetChanged(KavsGraphicsSettings.CurrentPreset);

            CaptureCameraState();
            CreateUnderwaterVolume();
            CreateCausticsOverlay();
            CreateSuspendedParticles();
        }

        public void Configure(Camera camera)
        {
            if (camera == null) return;
            if (targetCamera != camera)
            {
                // Restore every camera/global property before transferring ownership. Restoring only
                // depthTextureMode leaves the previous camera with the underwater clear/background.
                if (cameraStateCaptured)
                {
                    RestoreEnvironment();
                    if (targetCamera != null)
                        targetCamera.depthTextureMode = originalDepthTextureMode;
                }

                cameraStateCaptured = false;
                submerged = false;
                blend = 0f;
                if (underwaterVolume != null)
                    underwaterVolume.weight = 0f;
                if (causticsOverlay != null)
                    causticsOverlay.SetActive(false);
                if (suspendedParticles != null)
                    suspendedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            targetCamera = camera;
            CaptureCameraState();
            ReparentCameraEffects();
        }

        /// <summary>
        /// Updates the dry-world baseline after the world renderer has applied its fog and camera background.
        /// Keeps the underwater controller from restoring the pre-world scene defaults on leaving the water.
        /// </summary>
        public void CaptureEnvironmentBaseline()
        {
            if (blend > 0.001f)
                return;

            originalFog = RenderSettings.fog;
            originalFogMode = RenderSettings.fogMode;
            originalFogDensity = RenderSettings.fogDensity;
            originalLinearFogStart = RenderSettings.fogStartDistance;
            originalLinearFogEnd = RenderSettings.fogEndDistance;
            originalFogColor = RenderSettings.fogColor;

            if (targetCamera != null)
            {
                originalClearFlags = targetCamera.clearFlags;
                originalBackground = targetCamera.backgroundColor;
            }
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
                ApplyUnderwaterEnvironment();
                UpdateUnderwaterVisuals(null, 0f);
                return;
            }

            float signedDepth = water.SampleHeight(targetCamera.transform.position) - targetCamera.transform.position.y;
            if (!submerged && signedDepth > enterDepth)
                submerged = true;
            else if (submerged && signedDepth < -exitDepth)
                submerged = false;

            blend = Mathf.MoveTowards(blend, submerged ? 1f : 0f, transitionSpeed * Time.unscaledDeltaTime);
            float underwaterDepth = Mathf.Max(0f, signedDepth);
            ApplyUnderwaterEnvironment();
            UpdateUnderwaterVisuals(water, underwaterDepth);
        }

        void CaptureCameraState()
        {
            if (targetCamera == null || cameraStateCaptured)
                return;

            originalClearFlags = targetCamera.clearFlags;
            originalBackground = targetCamera.backgroundColor;
            originalDepthTextureMode = targetCamera.depthTextureMode;
            targetCamera.depthTextureMode |= DepthTextureMode.Depth;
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

            chromaticAberration = runtimeProfile.Add<ChromaticAberration>(true);
            chromaticAberration.intensity.overrideState = true;

            lensDistortion = runtimeProfile.Add<LensDistortion>(true);
            lensDistortion.intensity.overrideState = true;
        }

        void OnGraphicsPresetChanged(int preset)
        {
            // Match the surface-water profiles: Low and Medium omit caustics.
            // Keep underwater haze active; only skip the three extra caustic texture reads per pixel.
            effectiveCausticsIntensity = preset <= 1
                ? 0f
                : causticsIntensity;

            if (causticsMaterial != null)
                causticsMaterial.SetFloat(CausticsIntensityId, effectiveCausticsIntensity);
        }

        void CreateCausticsOverlay()
        {
            Material source = Resources.Load<Material>("KAVS_UnderwaterCaustics");
            Shader shader = Shader.Find("KAVS/UnderwaterCaustics");
            if (source == null || shader == null)
            {
                Debug.LogWarning("[KAVS Water] Не найден материал или шейдер подводных каустик.");
                return;
            }

            causticsMaterial = new Material(source)
            {
                name = "KAVS Underwater Caustics (Runtime)",
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = 3100
            };

            causticsOverlay = new GameObject("KAVS Underwater Caustics Overlay")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            causticsOverlay.transform.SetParent(targetCamera != null ? targetCamera.transform : transform, false);
            causticsOverlay.layer = ResolveEffectsLayer(targetCamera);

            var filter = causticsOverlay.AddComponent<MeshFilter>();
            causticsOverlayMesh = new Mesh { name = "KAVS Underwater Fullscreen Quad" };
            causticsOverlayMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            causticsOverlayMesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f)
            };
            causticsOverlayMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            causticsOverlayMesh.RecalculateBounds();
            // Keep culling bounds wider than the exact screen quad. The shader reconstructs
            // depth UVs from clip-space, so overscan must never change the actual vertex positions.
            causticsOverlayMesh.bounds = new Bounds(Vector3.zero, new Vector3(1.35f, 1.35f, 0.25f));
            filter.sharedMesh = causticsOverlayMesh;

            var renderer = causticsOverlay.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = causticsMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            // The screen-space caustics overlay must not be hidden by dynamic occlusion.
#pragma warning disable CS0618
            renderer.allowOcclusionWhenDynamic = false;
#pragma warning restore CS0618
            renderer.sortingOrder = 30000;

            UpdateCausticsOverlayGeometry();
            causticsOverlay.SetActive(false);
        }

        void CreateSuspendedParticles()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return;

            particlesMaterial = new Material(shader)
            {
                name = "KAVS Underwater Particles (Runtime)",
                hideFlags = HideFlags.HideAndDontSave
            };
            if (particlesMaterial.HasProperty("_BaseColor"))
                particlesMaterial.SetColor("_BaseColor", Color.white);
            if (particlesMaterial.HasProperty("_Color"))
                particlesMaterial.SetColor("_Color", Color.white);

            particlesObject = new GameObject("KAVS Suspended Water Particles")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            particlesObject.SetActive(false);
            particlesObject.transform.SetParent(targetCamera != null ? targetCamera.transform : transform, false);
            particlesObject.layer = ResolveEffectsLayer(targetCamera);

            suspendedParticles = particlesObject.AddComponent<ParticleSystem>();
            suspendedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = suspendedParticles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 8f;
            main.maxParticles = 320;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.008f, 0.045f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.034f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.42f, 0.78f, 0.90f, 0.10f),
                new Color(0.74f, 0.91f, 0.96f, 0.26f));
            main.gravityModifier = -0.004f;

            var emission = suspendedParticles.emission;
            emission.rateOverTime = 0f;

            var shape = suspendedParticles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = particleRadius;
            shape.radiusThickness = 0.8f;

            var velocity = suspendedParticles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.018f, 0.018f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.006f, 0.045f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.018f, 0.018f);

            var turbulence = suspendedParticles.noise;
            turbulence.enabled = true;
            turbulence.strength = 0.075f;
            turbulence.frequency = 0.14f;
            turbulence.scrollSpeed = 0.08f;
            turbulence.octaveCount = 2;
            turbulence.damping = true;
            turbulence.quality = ParticleSystemNoiseQuality.Medium;

            var particleRenderer = suspendedParticles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.material = particlesMaterial;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;

            suspendedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particlesObject.SetActive(true);
        }

        void ReparentCameraEffects()
        {
            if (targetCamera == null) return;
            if (causticsOverlay != null)
            {
                causticsOverlay.transform.SetParent(targetCamera.transform, false);
                causticsOverlay.layer = ResolveEffectsLayer(targetCamera);
            }
            if (particlesObject != null)
            {
                particlesObject.transform.SetParent(targetCamera.transform, false);
                particlesObject.layer = ResolveEffectsLayer(targetCamera);
            }
            UpdateCausticsOverlayGeometry();
        }

        void UpdateUnderwaterVisuals(WaterSurface water, float depth)
        {
            if (causticsMaterial != null)
            {
                float depthFactor = Mathf.Clamp01(depth / Mathf.Max(fullFogDepth, 1f));
                float fogDensity = Mathf.Lerp(shallowFogDensity, deepFogDensity, depthFactor);
                causticsMaterial.SetFloat(UnderwaterBlendId, blend);
                causticsMaterial.SetFloat(WaterHeightId, water != null ? water.transform.position.y : 0f);
                causticsMaterial.SetFloat(MaxDepthId, causticsMaxDepth);
                causticsMaterial.SetColor(UnderwaterFogColorId, underwaterFogColor);
                causticsMaterial.SetFloat(UnderwaterFogDensityId, fogDensity);
                causticsMaterial.SetFloat(CausticsIntensityId, effectiveCausticsIntensity);
                causticsMaterial.SetFloat(CausticsTilingId, causticsTiling);
                causticsMaterial.SetFloat(CausticsSpeedId, causticsSpeed);
                causticsMaterial.SetColor(CausticsTintId, causticsTint);
            }

            if (suspendedParticles != null)
            {
                var emission = suspendedParticles.emission;
                emission.rateOverTime = Mathf.Lerp(0f, suspendedParticleRate, blend);
                if (blend > 0.035f && !suspendedParticles.isPlaying)
                    suspendedParticles.Play(true);
                else if (blend <= 0.01f && suspendedParticles.isPlaying)
                    suspendedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            if (causticsOverlay != null)
            {
                bool shouldRender = blend > 0.01f;
                if (causticsOverlay.activeSelf != shouldRender)
                    causticsOverlay.SetActive(shouldRender);
                if (shouldRender && targetCamera != null)
                    UpdateCausticsOverlayGeometry();
            }
        }

        static int ResolveEffectsLayer(Camera camera)
        {
            if (camera == null) return 0;
            int mask = camera.cullingMask;
            if ((mask & 1) != 0) return 0; // Default remains visible when the player layer is excluded.
            for (int layer = 0; layer < 32; layer++)
                if ((mask & (1 << layer)) != 0) return layer;
            return camera.gameObject.layer;
        }

        void UpdateCausticsOverlayGeometry()
        {
            if (causticsOverlay == null || targetCamera == null)
                return;

            // Keep the overlay safely behind the near plane; camera jitter must not make it clip.
            float distance = Mathf.Max(targetCamera.nearClipPlane + 0.08f, 0.15f);
            float height = targetCamera.orthographic
                ? targetCamera.orthographicSize * 2f
                : distance * 2f * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float width = height * targetCamera.aspect;

            causticsOverlay.transform.localPosition = new Vector3(0f, 0f, distance);
            causticsOverlay.transform.localRotation = Quaternion.identity;
            causticsOverlay.transform.localScale = new Vector3(width, height, 1f);
        }

        void ApplyUnderwaterEnvironment()
        {
            if (blend <= 0.001f)
            {
                RestoreEnvironment();
                if (underwaterVolume != null)
                    underwaterVolume.weight = 0f;
                return;
            }

            // The camera-facing underwater pass performs depth-based Beer-Lambert attenuation after
            // transparent water has rendered. Disable global scene fog here to avoid applying it twice.
            RenderSettings.fog = false;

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
            if (chromaticAberration != null)
                chromaticAberration.intensity.value = underwaterChromaticAberration * blend;
            if (lensDistortion != null)
                lensDistortion.intensity.value = underwaterLensDistortion * blend;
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
            // Disabling this component must not permanently destroy its runtime effects:
            // Unity can re-enable the camera/controller without invoking Awake again.
            RestoreEnvironment();
            submerged = false;
            blend = 0f;

            if (underwaterVolume != null)
                underwaterVolume.weight = 0f;
            if (causticsOverlay != null)
                causticsOverlay.SetActive(false);
            if (suspendedParticles != null)
                suspendedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (targetCamera != null && cameraStateCaptured)
                targetCamera.depthTextureMode = originalDepthTextureMode;
            cameraStateCaptured = false;
        }

        void OnDestroy()
        {
            KavsGraphicsSettings.PresetChanged -= OnGraphicsPresetChanged;

            if (underwaterVolume != null)
                DestroyRuntimeObject(underwaterVolume.gameObject);
            if (runtimeProfile != null)
                DestroyRuntimeObject(runtimeProfile);
            if (causticsOverlay != null)
                DestroyRuntimeObject(causticsOverlay);
            if (causticsOverlayMesh != null)
                DestroyRuntimeObject(causticsOverlayMesh);
            if (causticsMaterial != null)
                DestroyRuntimeObject(causticsMaterial);
            if (particlesObject != null)
                DestroyRuntimeObject(particlesObject);
            if (particlesMaterial != null)
                DestroyRuntimeObject(particlesMaterial);
        }

        static void DestroyRuntimeObject(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        void OnValidate()
        {
            enterDepth = Mathf.Max(0f, enterDepth);
            exitDepth = Mathf.Max(0f, exitDepth);
            transitionSpeed = Mathf.Max(0.01f, transitionSpeed);
            shallowFogDensity = Mathf.Max(0f, shallowFogDensity);
            deepFogDensity = Mathf.Max(0f, deepFogDensity);
            fullFogDepth = Mathf.Max(1f, fullFogDepth);
            causticsIntensity = Mathf.Clamp01(causticsIntensity);
            causticsTiling = Mathf.Max(0.01f, causticsTiling);
            causticsSpeed = Mathf.Max(0f, causticsSpeed);
            causticsMaxDepth = Mathf.Max(0.1f, causticsMaxDepth);
            underwaterChromaticAberration = Mathf.Clamp(underwaterChromaticAberration, 0f, 0.2f);
            underwaterLensDistortion = Mathf.Clamp(underwaterLensDistortion, -0.1f, 0.1f);
            suspendedParticleRate = Mathf.Clamp(suspendedParticleRate, 0f, 60f);
            particleRadius = Mathf.Max(1f, particleRadius);
        }
    }
}
