using System.IO;
using KAVS.World.Trees.Chopping;
using UnityEditor;
using UnityEngine;

namespace KAVS.World.Trees.Chopping.Editor
{
    /// <summary>
    /// Saves 512 px PBR maps as PNG files and builds standard URP Lit materials from them, then puts
    /// the materials into the profiles. Slots that already hold a material are left alone.
    /// </summary>
    internal static class ChopMaterialBaker
    {
        private const string Folder = "Assets/Game/World/Trees/Chopping/Resources/KAVSTreeProfiles";
        private const int Size = 512;

        [MenuItem("Tools/KAVS/Trees/Chopping/4. Bake PBR Materials")]
        private static void Bake()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("URP Lit shader not found. Is the Universal Render Pipeline installed?"); return; }
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                Debug.LogError("Create KAVS tree profiles before baking their PBR materials.");
                return;
            }

            int done = 0;
            try
            {
                foreach (var species in TreeProfile.BuiltInNames)
                {
                    var profile = AssetDatabase.LoadAssetAtPath<TreeProfile>(Folder + "/" + species + ".asset");
                    if (profile == null) continue;
                    EditorUtility.DisplayProgressBar("PBR materials", species, done / (float)TreeProfile.BuiltInNames.Length);
                    if (profile.barkMaterial == null)
                        profile.barkMaterial = Create(lit, ChopSurfaces.Bark(profile, Size), species + "_Bark", TextureWrapMode.Repeat);
                    if (profile.endGrainMaterial == null)
                        profile.endGrainMaterial = Create(lit, ChopSurfaces.EndGrain(profile, Size), species + "_EndGrain", TextureWrapMode.Clamp);
                    if (profile.splitMaterial == null)
                        profile.splitMaterial = Create(lit, ChopSurfaces.SplitGrain(profile, Size), species + "_Split", TextureWrapMode.Repeat);
                    EditorUtility.SetDirty(profile);
                    done++;
                }
                AssetDatabase.SaveAssets();
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (done == 0) Debug.LogWarning("No profiles found. Run '1. Create Profile Assets' first.");
        }

        private static Material Create(Shader lit, PbrMaps maps, string name, TextureWrapMode wrap)
        {
            var albedo = Save(maps.albedo, maps.size, name + "_Albedo", TextureImporterType.Default, true, wrap);
            var normal = Save(maps.normal, maps.size, name + "_Normal", TextureImporterType.NormalMap, false, wrap);
            var mask = Save(maps.mask, maps.size, name + "_Mask", TextureImporterType.Default, false, wrap);

            var m = new Material(lit) { enableInstancing = true };
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_BumpMap", normal);
            m.SetTexture("_MetallicGlossMap", mask);   // R metallic (0), A smoothness
            m.SetTexture("_OcclusionMap", mask);       // G
            m.SetFloat("_Smoothness", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.EnableKeyword("_OCCLUSIONMAP");
            string path = Folder + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(m, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(m);
                return existing;
            }

            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Texture2D Save(Color32[] pixels, int size, string name, TextureImporterType type, bool srgb, TextureWrapMode wrap)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, !srgb);
            texture.SetPixels32(pixels);
            string path = Folder + "/" + name + ".png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.wrapMode = wrap;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
