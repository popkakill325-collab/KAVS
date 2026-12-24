#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace KAVS.World.EditorTools
{
    public static class KAVSTerrainSetup
    {
        const string MatDir = "Assets/Game/World/Terrain/Materials";
        const string TerrainMatDir = MatDir + "/KAVS";

        [MenuItem("GameObject/KAVS/Мир/Генератор Terrain", false, 10)]
        static void Create()
        {
            var go = new GameObject("KAVS Terrain Streamer");
            Undo.RegisterCreatedObjectUndo(go, "Create KAVS Terrain");
            var gen = go.AddComponent<InfiniteTerrain>();
            go.AddComponent<TerrainRuntimePanel>();
            AssignShadersAndMaterials(gen);

            var cam = Camera.main;
            if (cam == null)
            {
                var cgo = new GameObject("Main Camera");
                cgo.tag = "MainCamera";
                cam = cgo.AddComponent<Camera>();
                cgo.AddComponent<AudioListener>();
                Undo.RegisterCreatedObjectUndo(cgo, "Create Camera");
            }
            if (cam.GetComponent<FlyCamera>() == null) Undo.AddComponent<FlyCamera>(cam.gameObject);
            cam.transform.position = new Vector3(0f, 80f, 0f);
            cam.transform.rotation = Quaternion.Euler(18f, 30f, 0f);
            gen.target = cam.transform;
            Selection.activeGameObject = go;
        }

        [MenuItem("KAVS/Мир/Создать материалы")]
        static void CreateMaterialsMenu()
        {
            var gen = Object.FindAnyObjectByType<InfiniteTerrain>();
            if (gen == null) { Debug.LogWarning("[KAVS] На сцене нет генератора мира."); return; }
            AssignShadersAndMaterials(gen);
            EditorUtility.SetDirty(gen);
        }

        static void AssignShadersAndMaterials(InfiniteTerrain gen)
        {
            gen.propsShader = Shader.Find("KAVS/Props");
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Game/World/Terrain", "Materials");
            gen.propsMaterial = GetOrCreate("KAVS_Props.mat", gen.propsShader);
            gen.terrainGrassMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMatDir + "/GRAS/GRAS.mat");
            gen.terrainSoilMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMatDir + "/SOIL/SOIL.mat");
            gen.terrainLimestoneMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMatDir + "/LIMESTONE/LIMESTONE.mat");
            gen.terrainSandMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMatDir + "/SAND/SAND.mat");
            gen.terrainSnowMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMatDir + "/SNOW/SNOW.mat");
            AssetDatabase.SaveAssets();
        }

        static Material GetOrCreate(string file, Shader sh)
        {
            string path = MatDir + "/" + file;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            if (sh == null) return null;
            mat = new Material(sh) { name = file.Replace(".mat", "") };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
#endif
