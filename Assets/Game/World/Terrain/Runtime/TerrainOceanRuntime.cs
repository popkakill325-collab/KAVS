using Unity.Mathematics;
using UnityEngine;
using HardArtcore.ShoreLine;

namespace KAVS.World
{
    /// <summary>
    /// Owns the world-scoped ShoreLine ocean surface, its material instance,
    /// deterministic wave profile and graphics-preset refresh lifecycle.
    /// </summary>
    internal sealed class TerrainOceanRuntime
    {
        Material runtimeMaterial;
        GameObject waterGameObject;
        WaterSurface waterSurface;

        Material desktopWaterMaterial;
        Transform worldTransform;
        float waterLevel;
        int worldSeed;
        bool hideInHierarchy;
        int effectiveViewRadius;
        Transform target;

        /// <summary>The deterministic wind direction shared with the grass runtime.</summary>
        public Vector2 WindDirection { get; private set; } = new Vector2(0.86f, 0.5f);

        /// <summary>Creates or refreshes the world ocean with the current terrain settings.</summary>
        public void Setup(
            Material desktopWaterMaterial,
            Transform worldTransform,
            float waterLevel,
            int worldSeed,
            bool hideInHierarchy,
            int effectiveViewRadius,
            Transform target)
        {
            this.desktopWaterMaterial = desktopWaterMaterial;
            this.worldTransform = worldTransform;
            this.waterLevel = waterLevel;
            this.worldSeed = worldSeed;
            this.hideInHierarchy = hideInHierarchy;
            this.effectiveViewRadius = effectiveViewRadius;
            this.target = target;

            SetupCore();
        }

        /// <summary>Re-applies the selected graphics preset without rebuilding the terrain world.</summary>
        public void ApplyGraphicsPreset(int presetIndex)
        {
            if (waterGameObject == null)
                return;

            SetupCore();
        }

        void SetupCore()
        {
            Material desktopDefault = desktopWaterMaterial != null
                ? desktopWaterMaterial
                : Resources.Load<Material>("KAVS_Water_Desktop");
            string presetName = KavsGraphicsSettings.GetDesktopWaterResourceName();
            Material desktopPreset = string.IsNullOrEmpty(presetName)
                ? null
                : Resources.Load<Material>(presetName);
            Material sourceMaterial = desktopPreset != null ? desktopPreset : desktopDefault;

            if (sourceMaterial == null)
            {
                Debug.LogError("[KAVS Water] Не найден материал воды. Проверь Assets/Game/World/Water/Resources.");
                return;
            }

            // Reuse the per-world instance across terrain rebuilds. Recreate it only when
            // the selected preset uses a different shader; otherwise refresh its source
            // properties before applying this world's deterministic wave profile.
            if (runtimeMaterial == null || runtimeMaterial.shader != sourceMaterial.shader)
            {
                DestroyRuntimeObject(runtimeMaterial);
                runtimeMaterial = new Material(sourceMaterial);
            }
            else
            {
                runtimeMaterial.CopyPropertiesFromMaterial(sourceMaterial);
            }

            runtimeMaterial.name = "KAVS Ocean (" + worldSeed + ")";
            // Never mutate the shared preset: each world gets a deterministic wave spectrum from its own seed.
            ConfigureOceanWaveProfile(runtimeMaterial, worldSeed);

            if (waterGameObject == null)
            {
                waterGameObject = new GameObject("KAVS Ocean");
                if (hideInHierarchy)
                    waterGameObject.hideFlags = HideFlags.HideInHierarchy;

                waterGameObject.AddComponent<MeshFilter>();
                var renderer = waterGameObject.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                renderer.sharedMaterial = runtimeMaterial;

                waterSurface = waterGameObject.AddComponent<WaterSurface>();
            }
            else
            {
                var renderer = waterGameObject.GetComponent<MeshRenderer>();
                if (renderer != null)
                    renderer.sharedMaterial = runtimeMaterial;
            }

            // Mean sea level is shared with terrain coast generation; the wave profile is evaluated around this datum.
            Vector3 seaOrigin = worldTransform.TransformPoint(new Vector3(0f, waterLevel, 0f));
            waterGameObject.transform.position = seaOrigin;
            waterGameObject.transform.rotation = Quaternion.identity;
            waterGameObject.transform.localScale = Vector3.one;

            if (waterSurface == null)
                waterSurface = waterGameObject.GetComponent<WaterSurface>();
            if (waterSurface == null)
                waterSurface = waterGameObject.AddComponent<WaterSurface>();

            Camera followCamera = target != null ? target.GetComponent<Camera>() : null;
            if (followCamera == null)
                followCamera = Camera.main;

            waterSurface.OceanMode = true;
            waterSurface.FollowCamera = followCamera;
            // Match the ocean clipmap to the streamed terrain radius instead of always drawing the desktop 678 m layout.
            // Medium covers up to 3 chunks; LongCompact keeps the same wave spacing through the full 6-chunk view.
            var waveDistance = WaveDistance.Auto;
            if (effectiveViewRadius <= 3) waveDistance = WaveDistance.Medium;
            else if (effectiveViewRadius <= 6) waveDistance = WaveDistance.LongCompact;
            waterSurface.WaveDistance = waveDistance;
            waterSurface.MeshSource = MeshSource.Generated;
            waterSurface.RefreshWaveCache();
        }

        void ConfigureOceanWaveProfile(Material material, int worldSeed)
        {
            if (material == null || !material.HasProperty("_WaveA"))
                return;

            uint randomSeed = unchecked((uint)worldSeed * 747796405u + 2891336453u);
            if (randomSeed == 0u) randomSeed = 1u;
            var random = new Unity.Mathematics.Random(randomSeed);

            // The KAVS ocean is a time-evolving, domain-warped noise field, not a directional sine-wave train.
            // Layer layout: random domain offset X/Z, vertical amplitude, characteristic feature size (metres).
            float[] amplitudes = { 0.43f, 0.25f, 0.13f, 0.06f };
            float[] featureSizes = { 18f, 9f, 4.5f, 2.25f };
            var layers = new Vector4[4];
            for (int i = 0; i < layers.Length; i++)
            {
                layers[i] = new Vector4(
                    random.NextFloat(-80f, 80f),
                    random.NextFloat(-80f, 80f),
                    amplitudes[i] * random.NextFloat(0.92f, 1.08f),
                    featureSizes[i] * random.NextFloat(0.92f, 1.08f));
            }

            material.EnableKeyword("_HAW_WAVES");
            material.EnableKeyword("_KAVS_NOISE_WAVES");
            material.SetFloat("_KavsNoiseWaves", 1f);
            material.SetVector("_WaveA", layers[0]);
            material.SetVector("_WaveB", layers[1]);
            material.SetVector("_WaveC", layers[2]);
            material.SetVector("_WaveD", layers[3]);
            const float waveCountLimit = 4f;
            float authoredWaveCount = material.HasProperty("_WaveCount")
                ? material.GetFloat("_WaveCount")
                : waveCountLimit;
            material.SetFloat("_WaveCount", Mathf.Clamp(authoredWaveCount, 1f, waveCountLimit));
            material.SetFloat("_WaveSpeed", 1.4f);
            material.SetVector("_WavePhase", new Vector4(
                random.NextFloat(-100f, 100f),
                random.NextFloat(-100f, 100f),
                random.NextFloat(-100f, 100f),
                random.NextFloat(-100f, 100f)));

            // Drawn last, so existing seeds keep their wave layers and phases exactly.
            float windAngle = random.NextFloat(0f, 2f * Mathf.PI);
            WindDirection = new Vector2(Mathf.Cos(windAngle), Mathf.Sin(windAngle));
            if (material.HasProperty("_KavsWind"))
                material.SetVector("_KavsWind", new Vector4(Mathf.Cos(windAngle), Mathf.Sin(windAngle), 0f, 0f));
        }

        /// <summary>Releases only the ocean objects and material instance owned by this runtime.</summary>
        public void Dispose()
        {
            if (waterGameObject != null)
            {
                // WaterSurface unregisters in OnDisable; remove it from CPU queries immediately.
                waterGameObject.SetActive(false);
                DestroyRuntimeObject(waterGameObject);
            }

            waterGameObject = null;
            waterSurface = null;
            DestroyRuntimeObject(runtimeMaterial);
            runtimeMaterial = null;

            desktopWaterMaterial = null;
            worldTransform = null;
            target = null;
        }

        static void DestroyRuntimeObject(UnityEngine.Object instance)
        {
            if (instance == null)
                return;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(instance);
            else
                UnityEngine.Object.DestroyImmediate(instance);
        }
    }
}
