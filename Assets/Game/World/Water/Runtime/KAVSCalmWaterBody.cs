using HardArtcore.ShoreLine;
using UnityEngine;

namespace KAVS.Water
{
    /// <summary>
    /// Calm inland water with its own height. The assigned mesh defines the shoreline;
    /// this object's Y position defines the water level independently of the global sea datum.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("KAVS/Water/Спокойный водоём")]
    public sealed class KAVSCalmWaterBody : MonoBehaviour
    {
        [Tooltip("Материал спокойной воды. Если пусто, загружается KAVS_Water_Still из Resources.")]
        public Material stillMaterial;

        WaterSurface waterSurface;
        bool initialized;
        bool missingMeshWarningLogged;

        bool usesGraphicsPreset;

        void OnEnable()
        {
            usesGraphicsPreset = stillMaterial == null;
            KavsGraphicsSettings.PresetChanged += ApplyGraphicsPreset;
            initialized = false;
            TryInitializeSurface();
        }

        void OnDisable()
        {
            KavsGraphicsSettings.PresetChanged -= ApplyGraphicsPreset;
        }

        void ApplyGraphicsPreset(int presetIndex)
        {
            if (!usesGraphicsPreset || Application.isMobilePlatform)
                return;
            string resourceName = KavsGraphicsSettings.GetStillWaterResourceName();
            if (string.IsNullOrEmpty(resourceName))
                resourceName = "KAVS_Water_Still";
            Material preset = Resources.Load<Material>(resourceName);
            if (preset == null)
                return;
            var meshRenderer = GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                meshRenderer.sharedMaterial = preset;
                if (waterSurface != null)
                    waterSurface.RefreshWaveCache();
            }
        }

        void Update()
        {
            // The mesh is often assigned after adding this component in the Inspector.
            // OnEnable is not called again for that edit, so retry only until setup succeeds.
            if (!initialized)
                TryInitializeSurface();
        }

        void TryInitializeSurface()
        {
            var meshFilter = GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null)
            {
                if (!missingMeshWarningLogged)
                {
                    Debug.LogWarning("[KAVS Water] Спокойному водоёму нужна собственная сетка берега. Назначь Mesh в MeshFilter.", this);
                    missingMeshWarningLogged = true;
                }
                return;
            }

            Material selectedMaterial = stillMaterial;
            if (selectedMaterial == null)
            {
                string resourceName = Application.isMobilePlatform
                    ? "KAVS_Water_Still_Mobile"
                    : KavsGraphicsSettings.GetStillWaterResourceName();
                if (!string.IsNullOrEmpty(resourceName))
                    selectedMaterial = Resources.Load<Material>(resourceName);
                if (selectedMaterial == null)
                    selectedMaterial = Resources.Load<Material>(
                        Application.isMobilePlatform ? "KAVS_Water_Still_Mobile" : "KAVS_Water_Still");
            }
            var meshRenderer = GetComponent<MeshRenderer>();
            if (selectedMaterial != null)
                meshRenderer.sharedMaterial = selectedMaterial;

            waterSurface = GetComponent<WaterSurface>();
            if (waterSurface == null)
                waterSurface = gameObject.AddComponent<WaterSurface>();

            // No Ocean Mode and no generated clipmap: the mesh itself is the lake/pond boundary.
            waterSurface.OceanMode = false;
            waterSurface.MeshSource = MeshSource.Asset;
            waterSurface.RefreshWaveCache();
            initialized = true;
        }

        void OnValidate()
        {
            var renderer = GetComponent<MeshRenderer>();
            if (renderer != null && stillMaterial != null)
                renderer.sharedMaterial = stillMaterial;
        }
    }
}
