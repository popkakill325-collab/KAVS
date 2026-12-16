#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace LowPolyLand.EditorTools
{
    public static class LowPolySetup
    {
        const string MatDir = "Assets/LowPolyLand/Materials";

        [MenuItem("GameObject/LowPoly/Infinite Terrain", false, 10)]
        static void Create()
        {
            var go = new GameObject("Infinite LowPoly Terrain");
            Undo.RegisterCreatedObjectUndo(go, "Create Infinite LowPoly Terrain");
            var gen = go.AddComponent<InfiniteLowPolyTerrain>();
            go.AddComponent<LowPolyRuntimePanel>();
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
            if (cam.GetComponent<PlayerDigger>() == null)
            {
                var dg = Undo.AddComponent<PlayerDigger>(cam.gameObject);
                dg.terrain = gen;
            }

            Selection.activeGameObject = go;
        }

        [MenuItem("Tools/LowPoly Terrain/Create Materials")]
        static void CreateMaterialsMenu()
        {
            var gen = Object.FindFirstObjectByType<InfiniteLowPolyTerrain>();
            if (gen == null) { Debug.LogWarning("[LowPoly] На сцене нет генератора."); return; }
            AssignShadersAndMaterials(gen);
            EditorUtility.SetDirty(gen);
        }

        static void AssignShadersAndMaterials(InfiniteLowPolyTerrain gen)
        {
            gen.shader = Shader.Find("LowPoly/Surface");
            gen.riverShader = Shader.Find("LowPoly/River");
            gen.waterShader = Shader.Find("LowPoly/Water");

            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/LowPolyLand", "Materials");
            gen.terrainMaterial = GetOrCreate("LowPoly_Terrain.mat", gen.shader);
            gen.riverMaterial = GetOrCreate("LowPoly_River.mat", gen.riverShader);
            gen.waterMaterial = GetOrCreate("LowPoly_Sea.mat", gen.waterShader);
            InfiniteLowPolyTerrain.EnableUrpTextures();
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
