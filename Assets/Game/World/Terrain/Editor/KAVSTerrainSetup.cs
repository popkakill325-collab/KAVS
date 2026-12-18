#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace KAVS.World.EditorTools
{
    public static class KAVSTerrainSetup
    {
        const string MatDir = "Assets/Game/World/Terrain/Materials";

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
            var gen = Object.FindFirstObjectByType<InfiniteTerrain>();
            if (gen == null) { Debug.LogWarning("[KAVS] На сцене нет генератора мира."); return; }
            AssignShadersAndMaterials(gen);
            EditorUtility.SetDirty(gen);
        }

        static void AssignShadersAndMaterials(InfiniteTerrain gen)
        {
            gen.propsShader = Shader.Find("KAVS/Props");

            gen.dryGrassAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Art/Terrain/Island/Grass/T_YFGM_Dry01_d.tga");
            gen.grassAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Art/Terrain/Island/Grass/T_YFGM_Grass01_d.tga");
            gen.forestGrassAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Art/Terrain/Island/Grass/T_YFGM_GrassLeafs01_d.tga");
            gen.sandAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Art/Terrain/Island/Sand/T_YFSM_03_d.tga");

            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Game/World/Terrain", "Materials");
            gen.propsMaterial = GetOrCreate("KAVS_Props.mat", gen.propsShader);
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
