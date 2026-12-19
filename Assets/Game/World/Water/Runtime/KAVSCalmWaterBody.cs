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

        void OnEnable()
        {
            initialized = false;
            TryInitializeSurface();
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

            if (stillMaterial == null)
                stillMaterial = Resources.Load<Material>(
                    Application.isMobilePlatform ? "KAVS_Water_Still_Mobile" : "KAVS_Water_Still");

            var meshRenderer = GetComponent<MeshRenderer>();
            if (stillMaterial != null)
                meshRenderer.sharedMaterial = stillMaterial;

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
