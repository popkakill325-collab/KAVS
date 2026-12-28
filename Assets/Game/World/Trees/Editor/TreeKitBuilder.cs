using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace KAVS.World.Trees.Editor
{
    /// <summary>
    /// Bakes meshes, the leaf atlas, impostors, materials and LODGroup prefabs. All trees of a kit share
    /// two materials: cards and impostor.
    /// </summary>
    public static class TreeKitBuilder
    {
        public const string DefaultFolder = "Assets/Game/World/Trees/Resources/KAVSTreeKit";
        // LOD group order: Hero, then four card LODs, then the baked impostor.
        public static readonly string[] LevelNames = { "LOD0.1", "LOD0", "LOD1", "LOD2", "LOD3", "LOD4" };
        // Screen-relative height at each handoff; the final value culls below the impostor.
        private static readonly float[] Transitions = { 0.55f, 0.35f, 0.22f, 0.13f, 0.065f, 0.012f };

        [MenuItem("Tools/KAVS/Trees/Build Tree Kit")]
        public static void BuildForestKit()
        {
            var kit = Build(ForestLayout.DefaultVariants(), DefaultFolder + "/ForestKit");
            if (kit != null) Selection.activeObject = kit;
        }

        [MenuItem("Tools/KAVS/Trees/Add Test Forest To Scene")]
        public static void AddDemoForest()
        {
            var kit = AssetDatabase.LoadAssetAtPath<TreeKit>(DefaultFolder + "/ForestKit/Kit.asset");
            if (kit == null) kit = Build(ForestLayout.DefaultVariants(), DefaultFolder + "/ForestKit");
            if (kit == null) return;
            var root = new GameObject("KAVS Test Forest");
            Undo.RegisterCreatedObjectUndo(root, "Add KAVS Test Forest");
            var forest = root.AddComponent<KAVSTreeForest>();
            forest.kit = kit;
            forest.Rebuild();
            var wind = new GameObject("KAVS Wind");
            wind.transform.SetParent(root.transform.parent, false);
            wind.AddComponent<KAVSTreeWind>();
            Undo.RegisterCreatedObjectUndo(wind, "Add KAVS Wind");
            Selection.activeGameObject = root;
        }

        public static TreeKit Build(IList<TreeSettings> variants, string folder)
        {
            var cardShader = Shader.Find("KAVS/World/Trees/Cards");
            var impostorShader = Shader.Find("KAVS/World/Trees/Impostor");
            if (cardShader == null || impostorShader == null)
            {
                Debug.LogError("KAVS Trees shaders not found. Import the whole package first.");
                return null;
            }
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            try
            {
                var mips = TreeMeshUtility.AtlasMips();
                var texture = TreeMeshUtility.ToTexture(mips, LeafAtlas.Width, LeafAtlas.Height, true, "LeafAtlas");
                Compress(texture);
                texture = GpuOnly(Save(texture, folder + "/LeafAtlas.asset"));
                var barkMaps = GpuOnly(Save(CompressedBark(), folder + "/BarkMaps.asset"));
                var card = new Material(cardShader) { name = "TreeCards", enableInstancing = true };
                card.SetTexture("_BaseMap", texture);
                card.SetTexture("_BarkMaps", barkMaps);
                // Keep foliage painted and shaded: no high PBR contribution or excessive backlight.
                card.SetFloat("_LeafPBR", 0.18f);
                card.SetFloat("_LeafSmoothness", 0.10f);
                card.SetFloat("_LeafWrap", 0.24f);
                card.SetFloat("_ShadowStrength", 0.72f);
                card.SetFloat("_Translucency", 0.12f);
                card.SetFloat("_VolumeShading", 0.98f);
                card.SetFloat("_CrownLight", 0.72f);
                card.SetFloat("_ClumpEdge", 0.78f);
                card = Save(card, folder + "/TreeCards.mat");

                int cell = ImpostorCellSize(), rows = variants.Count, width = cell * ImpostorBaker.Views, height = cell * rows;
                var albedo = new Color32[width * height];
                var normals = new Color32[width * height];
                var meshes = new Mesh[rows][];
                var bounds = new float[rows];
                var data = new KAVSTreeData[rows];
                for (int i = 0; i < rows; i++)
                {
                    var settings = variants[i];
                    EditorUtility.DisplayProgressBar("KAVS Trees", "Baking " + settings.species + " " + settings.seed, (float)i / rows);
                    var shape = ShapeBuilder.Build(settings);
                    var levels = new TreeMeshData[GameTreeGenerator.DetailCount];
                    for (int d = 0; d < levels.Length; d++) levels[d] = GameTreeGenerator.Build(shape, (TreeDetail)d);
                    var image = ImpostorBaker.Bake(levels[0], mips, cell);
                    Array.Copy(image.albedo, 0, albedo, i * cell * width, image.albedo.Length);
                    Array.Copy(image.normalAo, 0, normals, i * cell * width, image.normalAo.Length);
                    string id = i + "_" + settings.species + "_" + settings.seed;
                    meshes[i] = new Mesh[LevelNames.Length];
                    for (int d = 0; d < levels.Length; d++)
                        meshes[i][d] = GpuOnly(Save(TreeMeshUtility.ToMesh(levels[d], id + "_" + LevelNames[d]),
                            folder + "/" + id + "_" + LevelNames[d] + ".asset"));
                    meshes[i][levels.Length] = Save(TreeMeshUtility.ImpostorMesh(image.frame, i, rows, id + "_LOD4"),
                        folder + "/" + id + "_LOD4.asset");
                    bounds[i] = shape.height;
                    var facts = ScriptableObject.CreateInstance<KAVSTreeData>();
                    facts.name = id + "_Data";
                    facts.Fill(shape);
                    data[i] = Save(facts, folder + "/" + id + "_Data.asset");
                }

                // BC7 with mipmaps requires power-of-two dimensions. Preserve each view cell
                // without resampling; unused atlas rows are transparent padding.
                int paddedWidth = Mathf.NextPowerOfTwo(width);
                int paddedHeight = Mathf.NextPowerOfTwo(height);
                int atlasCellsX = paddedWidth / cell;
                int atlasCellsY = paddedHeight / cell;
                var paddedAlbedo = PadAtlas(albedo, width, height, paddedWidth, paddedHeight, default);
                var paddedNormals = PadAtlas(normals, width, height, paddedWidth, paddedHeight,
                    new Color32(128, 128, 255, 255));
                var albedoTexture = TreeMeshUtility.ToTexture(
                    AlphaMips.Build(paddedAlbedo, paddedWidth, paddedHeight, atlasCellsX, atlasCellsY),
                    paddedWidth, paddedHeight, false, "ImpostorAlbedo");
                var normalTexture = TreeMeshUtility.ToTexture(
                    AlphaMips.Build(paddedNormals, paddedWidth, paddedHeight, atlasCellsX, atlasCellsY, 0),
                    paddedWidth, paddedHeight, true, "ImpostorNormal");
                Compress(albedoTexture);
                Compress(normalTexture);
                albedoTexture = GpuOnly(Save(albedoTexture, folder + "/ImpostorAlbedo.asset"));
                normalTexture = GpuOnly(Save(normalTexture, folder + "/ImpostorNormal.asset"));
                var impostor = new Material(impostorShader) { name = "Impostor", enableInstancing = true };
                impostor.SetTexture("_AlbedoMap", albedoTexture);
                impostor.SetTexture("_NormalMap", normalTexture);
                impostor.SetVector("_AtlasScale", new Vector4(
                    (float)width / paddedWidth, (float)height / paddedHeight, 0f, 0f));
                impostor = Save(impostor, folder + "/Impostor.mat");

                var entries = new TreeKit.Entry[rows];
                for (int i = 0; i < rows; i++)
                {
                    var settings = variants[i];
                    var root = new GameObject(settings.species + "_" + settings.seed);
                    var lods = new LOD[LevelNames.Length];
                    for (int lod = 0; lod < lods.Length; lod++)
                    {
                        var child = new GameObject(LevelNames[lod]);
                        child.transform.SetParent(root.transform, false);
                        child.AddComponent<MeshFilter>().sharedMesh = meshes[i][lod];
                        var renderer = child.AddComponent<MeshRenderer>();
                        renderer.sharedMaterial = lod == lods.Length - 1 ? impostor : card;
                        // PBR takes ambient light and reflections from the scene, like the chopped logs
                        renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                        renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                        lods[lod] = new LOD(Transitions[lod], new Renderer[] { renderer });
                    }
                    var group = root.AddComponent<LODGroup>();
                    group.fadeMode = LODFadeMode.CrossFade;
                    group.animateCrossFading = true;
                    group.SetLODs(lods);
                    // switch on tree height, not on crown width
                    group.localReferencePoint = new Vector3(0f, bounds[i] * 0.5f, 0f);
                    group.size = bounds[i];
                    var info = root.AddComponent<KAVSTreeInfo>();
                    info.data = data[i];
                    var prefab = PrefabUtility.SaveAsPrefabAsset(root, folder + "/" + i + "_" + root.name + ".prefab");
                    UnityEngine.Object.DestroyImmediate(root);
                    entries[i] = new TreeKit.Entry { prefab = prefab, settings = settings.Clone() };
                }
                var kit = ScriptableObject.CreateInstance<TreeKit>();
                kit.name = "Kit";
                kit.entries = entries;
                kit = Save(kit, folder + "/Kit.asset");
                AssetDatabase.SaveAssets();
                UpgradePlacedTrees(kit);
                return kit;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static bool Mobile
        {
            get
            {
                var target = EditorUserBuildSettings.activeBuildTarget;
                return target == BuildTarget.Android || target == BuildTarget.iOS;
            }
        }

        // an impostor takes over below 12% of the screen height: about 130 px on a 1080p screen
        private static int ImpostorCellSize() => Mobile ? 128 : 256;

        private static Color32[] PadAtlas(
            Color32[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, Color32 fill)
        {
            if (source == null || source.Length != sourceWidth * sourceHeight ||
                targetWidth < sourceWidth || targetHeight < sourceHeight)
                throw new ArgumentException("Invalid KAVS impostor atlas padding dimensions.");

            var padded = new Color32[targetWidth * targetHeight];
            if (fill.r != 0 || fill.g != 0 || fill.b != 0 || fill.a != 0)
                for (int i = 0; i < padded.Length; i++) padded[i] = fill;

            for (int y = 0; y < sourceHeight; y++)
                Array.Copy(source, y * sourceWidth, padded, y * targetWidth, sourceWidth);

            return padded;
        }

        private static void Compress(Texture2D texture)
        {
            if (!Mobile && texture.mipmapCount > 1 &&
                (!Mathf.IsPowerOfTwo(texture.width) || !Mathf.IsPowerOfTwo(texture.height)))
                throw new InvalidOperationException(
                    texture.name + " must have power-of-two dimensions before BC7 compression. Actual: " +
                    texture.width + "x" + texture.height + ".");

            EditorUtility.CompressTexture(texture, Mobile ? TextureFormat.ASTC_5x5 : TextureFormat.BC7,
                TextureCompressionQuality.Normal);
        }

        /// <summary>The bark layers, block compressed (a quarter of the memory or less).</summary>
        private static Texture2DArray CompressedBark()
        {
            var layers = BarkSurfaces.Layers;
            var format = Mobile ? TextureFormat.ASTC_4x4 : TextureFormat.BC7;
            Texture2DArray array = null;
            for (int i = 0; i < layers.Length; i++)
            {
                var one = new Texture2D(BarkSurfaces.Size, BarkSurfaces.Size, TextureFormat.RGBA32, true, true);
                one.SetPixels32(layers[i]);
                one.Apply(true, false);
                EditorUtility.CompressTexture(one, format, TextureCompressionQuality.Normal);
                if (array == null)
                    array = new Texture2DArray(one.width, one.height, layers.Length, format, one.mipmapCount > 1, true)
                    {
                        name = "BarkMaps", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4
                    };
                for (int mip = 0; mip < one.mipmapCount; mip++) array.SetPixelData(one.GetPixelData<byte>(mip), mip, i);
                UnityEngine.Object.DestroyImmediate(one);
            }
            array.Apply(false, false);
            return array;
        }

        /// <summary>Drops the CPU copy of a saved texture or mesh at run time: it is only ever drawn.</summary>
        private static T GpuOnly<T>(T asset) where T : UnityEngine.Object
        {
            var serialized = new SerializedObject(asset);
            var readable = serialized.FindProperty("m_IsReadable");
            if (readable != null)
            {
                readable.boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            return asset;
        }

        /// <summary>Trees already standing in open scenes get data, colliders and probe settings.</summary>
        private static void UpgradePlacedTrees(TreeKit kit)
        {
            int count = 0;
            foreach (var group in Resources.FindObjectsOfTypeAll<LODGroup>())
            {
                var tree = group.gameObject;
                if (!tree.scene.IsValid() || EditorUtility.IsPersistent(tree)) continue;
                var info = tree.GetComponent<KAVSTreeInfo>();
                if (info != null && info.data != null) info.SetCollidersEnabled(true);
                else if (!KAVSTreeInfo.Adopt(tree, kit)) continue;
                EditorUtility.SetDirty(tree);
                if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(tree.scene);
                count++;
            }
            if (count > 0) Debug.Log("KAVS Trees: updated " + count + " trees in the open scenes.");
        }

        /// <summary>Creates the asset, or overwrites it in place so existing references survive a rebuild.</summary>
        private static T Save<T>(T asset, string path) where T : UnityEngine.Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(asset, path);
                return asset;
            }
            asset.name = existing.name;
            EditorUtility.CopySerialized(asset, existing);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(asset);
            return existing;
        }
    }
}
