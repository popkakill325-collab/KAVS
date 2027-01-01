using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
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
        public const string ActiveKitPath = DefaultFolder + "/ForestKit/Kit.asset";
        public const string GeneratedRoot = "Assets/Game/World/Trees/Generated/TreeKits";
        public const string LibraryModelRoot = "Assets/Game/World/Trees/LibraryModels";
        // Increment whenever baked geometry, LOD thresholds, materials or shader contracts change.
        // Tree Studio includes this token in the Active Set fingerprint to reject stale prefabs.
        // r13: rebuild all impostor atlases and LOD4 meshes with a level, upright billboard projection.
        // r14: serialize the zero per-prefab pivot required by TEXCOORD2 in KAVSTreeImpostor.shader.
        public const string BuildRevision = "2026-12-30-r15-watercolor-bark";
        // LOD group order: three generated mesh levels followed by the baked LOD4 impostor.
        public static readonly string[] LevelNames = { "LOD0", "LOD1", "LOD2", "LOD4" };
        private const int ImpostorLodIndex = 3;
        // Keep the accepted tree-height reference size. Runtime converts the island's world
        // distance bands to screen-relative LOD thresholds for the active camera and instance scale.
        private const float LodDistanceSizeMultiplier = 0.36f;
        private static readonly float[] LodDistances =
        {
            TreeLODPolicy.FullDetailEnd,
            TreeLODPolicy.MidDetailEnd,
            TreeLODPolicy.ReducedDetailEnd,
            TreeLODPolicy.ImpostorEnd
        };

        private static float GetBakedTransition(int lod, float treeHeight)
        {
            float referenceSize = Mathf.Max(0.01f, treeHeight) * LodDistanceSizeMultiplier;
            return TreeLODPolicy.ScreenRelativeHeight(
                referenceSize, LodDistances[lod], TreeLODPolicy.FallbackFieldOfView);
        }

        // Kept as a code entry point for older internal callers; Tree Studio is the only user-facing build surface.
        public static void BuildForestKit()
        {
            var variants = ForestLayout.DefaultVariants();
            var kit = BuildActiveSet(variants, TreeKit.FullSpeciesMask, "legacy-default");
            if (kit != null) Selection.activeObject = kit;
        }

        public static void AddDemoForest()
        {
            var kit = AssetDatabase.LoadAssetAtPath<TreeKit>(ActiveKitPath);
            if (kit == null)
                kit = BuildActiveSet(ForestLayout.DefaultVariants(), TreeKit.FullSpeciesMask, "test-forest");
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

        public static TreeKit Build(IList<TreeSettings> variants, string folder) =>
            BuildInternal(variants, folder);
 
        /// <summary>
        /// Bakes one catalogue preset into a standalone prefab with meshes, four LODs,
        /// data, atlases and materials. The temporary TreeKit wrapper is removed; the
        /// prefab and all of its dependencies remain as ordinary project assets.
        /// </summary>
        public static GameObject BuildLibraryVariant(
            TreeSettings variant, string variantId, out string prefabPath, out string error)
        {
            prefabPath = string.Empty;
            error = string.Empty;
            if (Application.isPlaying)
            {
                error = "Stop Play Mode before generating a Library model.";
                return null;
            }
            if (!ValidateSettings(variant, out error))
                return null;

            string sourceId = string.IsNullOrWhiteSpace(variantId) ? "tree" : variantId;
            int tokenLength = Math.Min(64, sourceId.Length);
            var tokenCharacters = new char[tokenLength];
            for (int i = 0; i < tokenLength; i++)
            {
                char character = sourceId[i];
                tokenCharacters[i] = char.IsLetterOrDigit(character) ||
                    character == '_' || character == '-' ? character : '_';
            }
            string token = tokenLength == 0 ? "tree" : new string(tokenCharacters);
            string outputFolder = LibraryModelRoot + "/Variant_" + token + "_" +
                DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" +
                Guid.NewGuid().ToString("N").Substring(0, 8);

            try
            {
                Directory.CreateDirectory(LibraryModelRoot);
                AssetDatabase.Refresh();

                TreeKit kit = BuildInternal(new List<TreeSettings> { variant.Clone() }, outputFolder);
                if (kit == null || kit.entries == null || kit.entries.Length != 1 ||
                    kit.entries[0].prefab == null)
                    throw new InvalidOperationException("The standalone Library model did not produce one valid prefab.");

                ValidateBakedKit(kit, 1);
                prefabPath = NormalizePath(AssetDatabase.GetAssetPath(kit.entries[0].prefab));
                if (string.IsNullOrEmpty(prefabPath) ||
                    !prefabPath.StartsWith(outputFolder + "/", StringComparison.Ordinal))
                    throw new InvalidOperationException("The generated Library prefab is outside its managed model folder.");

                string kitPath = NormalizePath(AssetDatabase.GetAssetPath(kit));
                if (string.IsNullOrEmpty(kitPath) || !AssetDatabase.DeleteAsset(kitPath))
                    throw new InvalidOperationException("Could not remove the temporary Library Kit wrapper.");

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                    throw new InvalidOperationException("The generated Library prefab could not be reloaded.");
                return prefab;
            }
            catch (Exception exception)
            {
                if (AssetDatabase.IsValidFolder(outputFolder))
                    AssetDatabase.DeleteAsset(outputFolder);
                prefabPath = string.Empty;
                error = exception.Message;
                Debug.LogError("[KAVS Trees] Standalone Library model generation failed: " + exception);
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.Refresh();
            }
        }

        /// <summary>
        /// Deletes only one managed Library model generation. The whole generation is
        /// preserved when any asset outside its folder depends on one of its assets.
        /// </summary>
        public static bool DeleteLibraryModelAsset(string prefabPath, out string message)
        {
            message = string.Empty;
            string normalizedPrefabPath = NormalizePath(prefabPath);
            if (string.IsNullOrEmpty(normalizedPrefabPath) ||
                !normalizedPrefabPath.StartsWith(LibraryModelRoot + "/Variant_", StringComparison.Ordinal))
            {
                message = "Refusing to delete an asset outside the managed Library model folder.";
                return false;
            }

            string folder = NormalizePath(Path.GetDirectoryName(normalizedPrefabPath));
            if (string.IsNullOrEmpty(folder) ||
                !string.Equals(NormalizePath(Path.GetDirectoryName(folder)), LibraryModelRoot, StringComparison.Ordinal))
            {
                message = "Refusing to delete a folder that is not a managed Library model generation.";
                return false;
            }
            if (!AssetDatabase.IsValidFolder(folder))
                return true;

            var candidatePaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { folder }))
            {
                string assetPath = NormalizePath(AssetDatabase.GUIDToAssetPath(guid));
                if (!string.IsNullOrEmpty(assetPath) && !AssetDatabase.IsValidFolder(assetPath))
                    candidatePaths.Add(assetPath);
            }

            var externalAssets = new List<string>();
            foreach (string assetPath in AssetDatabase.GetAllAssetPaths())
            {
                string normalized = NormalizePath(assetPath);
                if (string.IsNullOrEmpty(normalized) || AssetDatabase.IsValidFolder(normalized) ||
                    normalized.StartsWith(folder + "/", StringComparison.Ordinal))
                    continue;
                externalAssets.Add(normalized);
            }

            try
            {
                if (externalAssets.Count > 0 && candidatePaths.Count > 0)
                {
                    foreach (string dependency in AssetDatabase.GetDependencies(externalAssets.ToArray(), true))
                    {
                        string normalized = NormalizePath(dependency);
                        if (!candidatePaths.Contains(normalized))
                            continue;

                        message = "Model generation is still referenced by '" + normalized +
                                  "' or one of its dependants. The assets were kept.";
                        return false;
                    }
                }
            }
            catch (Exception exception)
            {
                message = "Dependency audit failed; the Library model was kept. " + exception.Message;
                return false;
            }

            if (!AssetDatabase.DeleteAsset(folder))
            {
                message = "Unity could not delete the Library model generation.";
                return false;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return true;
        }


        private static TreeKit BuildInternal(IList<TreeSettings> variants, string folder)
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
                BarkTextureData barkData = TreeBarkTextureLibrary.Load();
                var mips = TreeMeshUtility.AtlasMips();
                var texture = TreeMeshUtility.ToTexture(mips, LeafAtlas.Width, LeafAtlas.Height, true, "LeafAtlas");
                Compress(texture);
                texture = GpuOnly(Save(texture, folder + "/LeafAtlas.asset"));
                var barkAlbedo = GpuOnly(Save(
                    TreeBarkTextureLibrary.BuildAlbedoArray(barkData, true, Mobile), folder + "/BarkAlbedo.asset"));
                var barkSurface = GpuOnly(Save(
                    TreeBarkTextureLibrary.BuildSurfaceArray(barkData, true, Mobile), folder + "/BarkSurface.asset"));
                var card = new Material(cardShader) { name = "TreeCards", enableInstancing = true };
                card.SetTexture("_BaseMap", texture);
                card.SetTexture("_BarkAlbedo", barkAlbedo);
                card.SetTexture("_BarkSurface", barkSurface);
                card.SetFloat("_UseAuthoredBark", 1f);
                // Tree foliage uses one shared painted-toon lighting path in every LOD.
                card.SetFloat("_ShadowStrength", 0.72f);
                card.SetFloat("_Translucency", 0.12f);
                card.SetFloat("_VolumeShading", 0.98f);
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
                    var image = ImpostorBaker.Bake(levels[0], mips, barkData.albedo, barkData.size, cell);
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
                    facts.Fill(shape, levels[0]);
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
                impostor.SetFloat("_MaxViewDistance", TreeLODPolicy.ImpostorEnd);
                impostor.SetFloat("_ShadowStrength", 0.72f);
                impostor.SetFloat("_Translucency", 0.12f);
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
                    try
                    {
                        var lods = new LOD[LevelNames.Length];
                        for (int lod = 0; lod < lods.Length; lod++)
                        {
                            var child = new GameObject(LevelNames[lod]);
                            child.transform.SetParent(root.transform, false);
                            child.AddComponent<MeshFilter>().sharedMesh = meshes[i][lod];
                            var renderer = child.AddComponent<MeshRenderer>();
                            renderer.sharedMaterial = lod == ImpostorLodIndex ? impostor : card;
                            renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                            renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                            // The two-triangle camera-facing impostor should not cast a detached billboard shadow.
                            renderer.shadowCastingMode = lod == ImpostorLodIndex
                                ? ShadowCastingMode.Off
                                : ShadowCastingMode.On;
                            var lodData = new LOD(GetBakedTransition(lod, bounds[i]), new Renderer[] { renderer });
                            // Cross-fade uses the same camera-position band in colour, shadow and depth passes.
                            lodData.fadeTransitionWidth = TreeLODPolicy.CrossFadeWidth;
                            lods[lod] = lodData;
                        }
                        var group = root.AddComponent<LODGroup>();
                        group.fadeMode = LODFadeMode.CrossFade;
                        group.animateCrossFading = false;
                        group.SetLODs(lods);
                        // switch on tree height, not on crown width
                        group.localReferencePoint = new Vector3(0f, bounds[i] * 0.5f, 0f);
                        group.size = bounds[i] * LodDistanceSizeMultiplier;
                        var info = root.AddComponent<KAVSTreeInfo>();
                        info.data = data[i];
                        var prefab = PrefabUtility.SaveAsPrefabAsset(root,
                            folder + "/" + i + "_" + root.name + ".prefab");
                        if (prefab == null)
                            throw new InvalidOperationException("Failed to save tree prefab for Active Set slot " + i + ".");
                        entries[i] = new TreeKit.Entry { prefab = prefab, settings = settings.Clone() };
                    }
                    finally
                    {
                        if (root != null)
                            UnityEngine.Object.DestroyImmediate(root);
                    }
                }
                var kit = ScriptableObject.CreateInstance<TreeKit>();
                kit.name = "Kit";
                kit.entries = entries;
                kit = Save(kit, folder + "/Kit.asset");
                AssetDatabase.SaveAssets();
                return kit;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }


        /// <summary>
        /// Generates and validates a complete versioned Kit in GeneratedRoot.
        /// This method never reads, creates, or modifies the stable Resources import asset.
        /// </summary>
        public static TreeKit BuildActiveSet(IList<TreeSettings> variants, int activeSpeciesMask, string fingerprint)
        {
            int required = ForestLayout.VariantCount;
            if ((activeSpeciesMask & TreeKit.FullSpeciesMask) == 0)
            {
                Debug.LogError("[KAVS Trees] At least one tree species must remain enabled in the Active Set.");
                return null;
            }

            if (variants == null || variants.Count != required)
            {
                Debug.LogError("[KAVS Trees] Active Set must contain exactly " + required +
                               " ordered slots (one per regular species and two for Palm).");
                return null;
            }

            for (int i = 0; i < variants.Count; i++)
            {
                int expectedSpeciesIndex = ForestLayout.GetSpeciesIndexForVariant(i);
                if (variants[i] == null || (int)variants[i].species != expectedSpeciesIndex)
                {
                    Debug.LogError("[KAVS Trees] Active Set slot " + i +
                                   " must belong to species " + (TreeSpecies)expectedSpeciesIndex + ".");
                    return null;
                }

                if (!ValidateSettings(variants[i], out string validationError))
                {
                    Debug.LogError("[KAVS Trees] Active Set slot " + i + " is invalid: " + validationError);
                    return null;
                }
            }

            string buildId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" +
                             Guid.NewGuid().ToString("N").Substring(0, 8);
            string outputFolder = GeneratedRoot + "/Build_" + buildId;

            try
            {
                Directory.CreateDirectory(GeneratedRoot);
                AssetDatabase.Refresh();

                TreeKit stagedKit = BuildInternal(variants, outputFolder);
                if (stagedKit == null)
                    throw new InvalidOperationException("The staged Tree Kit builder returned no asset.");

                ValidateBakedKit(stagedKit, variants.Count);
                stagedKit.SetBuildState(activeSpeciesMask, buildId, outputFolder, fingerprint,
                    DateTime.UtcNow.ToString("O"));
                EditorUtility.SetDirty(stagedKit);
                AssetDatabase.SaveAssets();

                Debug.Log("[KAVS Trees] Generated and validated isolated Kit: " + outputFolder +
                          ". The world import asset was not changed.");
                return stagedKit;
            }
            catch (Exception exception)
            {
                if (AssetDatabase.IsValidFolder(outputFolder))
                    AssetDatabase.DeleteAsset(outputFolder);

                Debug.LogError("[KAVS Trees] Isolated Tree Kit generation failed. The world import asset was not touched.");
                Debug.LogException(exception);
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.Refresh();
            }
        }

        /// <summary>
        /// Explicitly publishes a validated generated Kit to the one stable Resources path consumed by world import.
        /// No generator or preview operation calls this method implicitly.
        /// </summary>
        public static TreeKit PublishStagedKit(TreeKit stagedKit)
        {
            if (Application.isPlaying)
            {
                Debug.LogError("[KAVS Trees] Stop Play Mode before importing a generated Kit into the world.");
                return null;
            }

            if (stagedKit == null)
            {
                Debug.LogError("[KAVS Trees] No generated Kit is selected for world import.");
                return null;
            }

            string stagedPath = NormalizePath(AssetDatabase.GetAssetPath(stagedKit));
            string generatedPrefix = GeneratedRoot + "/Build_";
            if (string.IsNullOrEmpty(stagedPath) ||
                !stagedPath.StartsWith(generatedPrefix, StringComparison.Ordinal) ||
                !string.Equals(Path.GetFileName(stagedPath), "Kit.asset", StringComparison.Ordinal) ||
                !string.Equals(NormalizePath(stagedKit.GeneratedRoot),
                    NormalizePath(Path.GetDirectoryName(stagedPath)), StringComparison.Ordinal))
            {
                Debug.LogError("[KAVS Trees] Import rejected: selected Kit is not a managed generated build.");
                return null;
            }

            try
            {
                ValidateBakedKit(stagedKit, ForestLayout.VariantCount);
                Directory.CreateDirectory(DefaultFolder + "/ForestKit");
                AssetDatabase.Refresh();

                TreeKit activeKit = AssetDatabase.LoadAssetAtPath<TreeKit>(ActiveKitPath);
                bool createdActiveKit = false;
                TreeKit rollback = null;
                if (activeKit == null)
                {
                    activeKit = ScriptableObject.CreateInstance<TreeKit>();
                    activeKit.name = "Kit";
                    AssetDatabase.CreateAsset(activeKit, ActiveKitPath);
                    createdActiveKit = true;
                }
                else
                {
                    rollback = UnityEngine.Object.Instantiate(activeKit);
                    rollback.hideFlags = HideFlags.HideAndDontSave;
                }

                try
                {
                    // Preserve the stable GUID consumed by Resources.Load and existing serialized references.
                    EditorUtility.CopySerialized(stagedKit, activeKit);
                    activeKit.name = "Kit";
                    EditorUtility.SetDirty(activeKit);
                    AssetDatabase.SaveAssets();
                    Debug.Log("[KAVS Trees] Generated Kit imported into world at " + ActiveKitPath +
                              " (build " + stagedKit.BuildId + ").");
                    return activeKit;
                }
                catch
                {
                    if (createdActiveKit)
                        AssetDatabase.DeleteAsset(ActiveKitPath);
                    else if (rollback != null)
                    {
                        EditorUtility.CopySerialized(rollback, activeKit);
                        EditorUtility.SetDirty(activeKit);
                        AssetDatabase.SaveAssets();
                    }
                    throw;
                }
                finally
                {
                    if (rollback != null)
                        UnityEngine.Object.DestroyImmediate(rollback);
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("[KAVS Trees] World import failed. The previous stable Kit was preserved.");
                Debug.LogException(exception);
                return null;
            }
            finally
            {
                AssetDatabase.Refresh();
            }
        }

        public static TreeKit FindLatestStagedKit()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedRoot))
                return null;

            string[] guids = AssetDatabase.FindAssets("t:TreeKit", new[] { GeneratedRoot });
            TreeKit latest = null;
            string latestPath = string.Empty;
            foreach (string guid in guids)
            {
                string path = NormalizePath(AssetDatabase.GUIDToAssetPath(guid));
                if (!path.StartsWith(GeneratedRoot + "/Build_", StringComparison.Ordinal) ||
                    !string.Equals(Path.GetFileName(path), "Kit.asset", StringComparison.Ordinal))
                    continue;

                TreeKit candidate = AssetDatabase.LoadAssetAtPath<TreeKit>(path);
                if (candidate == null || string.IsNullOrEmpty(candidate.BuildId) ||
                    !string.Equals(NormalizePath(candidate.GeneratedRoot),
                        NormalizePath(Path.GetDirectoryName(path)), StringComparison.Ordinal))
                    continue;

                if (string.CompareOrdinal(path, latestPath) > 0)
                {
                    latest = candidate;
                    latestPath = path;
                }
            }
            return latest;
        }

        private static void ValidateBakedKit(TreeKit kit, int expectedEntries)
        {
            if (kit == null || kit.entries == null || kit.entries.Length != expectedEntries)
                throw new InvalidOperationException("Baked Tree Kit entry count is invalid.");

            for (int i = 0; i < kit.entries.Length; i++)
            {
                GameObject prefab = kit.entries[i].prefab;
                if (prefab == null)
                    throw new InvalidOperationException("Baked Tree Kit contains a missing prefab at slot " + i + ".");

                LODGroup group = prefab.GetComponent<LODGroup>();
                LOD[] lods = group != null ? group.GetLODs() : null;
                if (lods == null || lods.Length != LevelNames.Length)
                    throw new InvalidOperationException("Tree " + prefab.name + " does not contain all four visual LOD levels.");

                KAVSTreeInfo info = prefab.GetComponent<KAVSTreeInfo>();
                if (info == null || info.data == null || info.data.spine == null || info.data.spine.Length < 2)
                    throw new InvalidOperationException("Tree " + prefab.name + " has no valid KAVSTreeData for chopping and collision.");
                if (group.animateCrossFading || group.fadeMode != LODFadeMode.CrossFade)
                    throw new InvalidOperationException("Tree " + prefab.name + " must use position-based LOD cross-fading.");
                if (Mathf.Abs(group.size - info.data.height * LodDistanceSizeMultiplier) > Mathf.Max(0.01f, info.data.height * LodDistanceSizeMultiplier * 0.001f))
                    throw new InvalidOperationException("Tree " + prefab.name + " has an invalid calibrated LODGroup.size.");

                for (int lod = 0; lod < lods.Length; lod++)
                {
                    if (!Mathf.Approximately(lods[lod].fadeTransitionWidth, TreeLODPolicy.CrossFadeWidth))
                        throw new InvalidOperationException("Tree " + prefab.name + " has an invalid cross-fade width in LOD" + lod + ".");
                    float expectedTransition = GetBakedTransition(lod, info.data.height);
                    if (!Mathf.Approximately(lods[lod].screenRelativeTransitionHeight, expectedTransition))
                        throw new InvalidOperationException("Tree " + prefab.name + " has an outdated screen-size threshold in LOD" + lod + ".");

                    Renderer[] renderers = lods[lod].renderers;
                    if (renderers == null || renderers.Length != 1 || renderers[0] == null ||
                        renderers[0].sharedMaterial == null || renderers[0].sharedMaterial.shader == null)
                        throw new InvalidOperationException("Tree " + prefab.name + " has an incomplete LOD" + lod + ".");

                    MeshFilter filter = renderers[0].GetComponent<MeshFilter>();
                    Mesh mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount <= 0)
                        throw new InvalidOperationException("Tree " + prefab.name + " has no valid mesh in LOD" + lod + ".");

                    int triangleCount = 0;
                    for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                        triangleCount += (int)(mesh.GetIndexCount(subMesh) / 3UL);

                    if (lod == ImpostorLodIndex)
                    {
                        if (triangleCount != 2 || mesh.vertexCount != 4)
                            throw new InvalidOperationException("Tree " + prefab.name +
                                " LOD4 must remain a two-triangle, four-vertex impostor.");

                        // The impostor shader reads TEXCOORD2 for its per-tree pivot/yaw.
                        // A prefab LOD4 has a zero local pivot because its root Transform
                        // already carries world placement, rotation and scale. Do not rely
                        // on an absent vertex attribute being initialized by a graphics API.
                        var pivotData = new List<Vector4>(mesh.vertexCount);
                        mesh.GetUVs(2, pivotData);
                        if (pivotData.Count != mesh.vertexCount)
                            throw new InvalidOperationException("Tree " + prefab.name +
                                " LOD4 is missing TEXCOORD2 / UV3 pivot data.");
                        for (int vertex = 0; vertex < pivotData.Count; vertex++)
                        {
                            if (pivotData[vertex].sqrMagnitude > 1e-8f)
                                throw new InvalidOperationException("Tree " + prefab.name +
                                    " LOD4 prefab pivot data must be zero; vertex " + vertex + " is " +
                                    pivotData[vertex] + ".");
                        }
                    }
                    else
                    {
                        TreeDetail detail = (TreeDetail)lod;
                        if (triangleCount < GameTreeGenerator.MinTriangles(detail) ||
                            triangleCount > GameTreeGenerator.MaxTriangles(detail))
                            throw new InvalidOperationException("Tree " + prefab.name + " LOD" + lod +
                                " is outside its generated triangle budget (" + triangleCount + ").");
                    }

                    string expectedShader = lod == ImpostorLodIndex
                        ? "KAVS/World/Trees/Impostor"
                        : "KAVS/World/Trees/Cards";
                    if (!string.Equals(renderers[0].sharedMaterial.shader.name, expectedShader, StringComparison.Ordinal))
                        throw new InvalidOperationException("Tree " + prefab.name + " uses the wrong shader in LOD" + lod + ".");
                }
            }
        }

        public sealed class CleanupGroup
        {
            public string root;
            public int assetCount;
        }

        public sealed class CleanupReport
        {
            public string blockingMessage;
            public readonly List<string> safePaths = new List<string>();
            public readonly List<string> referencedPaths = new List<string>();
            public readonly List<CleanupGroup> safeGroups = new List<CleanupGroup>();
            public readonly List<CleanupGroup> protectedGroups = new List<CleanupGroup>();
            public int CandidateCount => safePaths.Count + referencedPaths.Count;
        }

        /// <summary>
        /// Audits only KAVS-generated Tree Kit locations. A generation is offered as one selection
        /// unit; if any asset in it is referenced from outside, the whole generation is protected.
        /// </summary>
        public static CleanupReport AnalyzeCleanup(ICollection<string> protectedLibraryModelPaths = null)
        {
            var report = new CleanupReport();
            TreeKit activeKit = AssetDatabase.LoadAssetAtPath<TreeKit>(ActiveKitPath);
            string activeRoot = activeKit != null ? NormalizePath(activeKit.GeneratedRoot) : string.Empty;
            bool canInspectGeneratedBuilds = activeKit != null &&
                !string.IsNullOrEmpty(activeKit.BuildId) &&
                !string.IsNullOrEmpty(activeRoot) &&
                AssetDatabase.IsValidFolder(activeRoot);

            var protectedLibraryFolders = new HashSet<string>(StringComparer.Ordinal);
            if (protectedLibraryModelPaths != null)
            {
                foreach (string modelPath in protectedLibraryModelPaths)
                {
                    string normalized = NormalizePath(modelPath);
                    if (string.IsNullOrEmpty(normalized))
                        continue;
                    string modelFolder = NormalizePath(Path.GetDirectoryName(normalized));
                    if (!string.IsNullOrEmpty(modelFolder))
                        protectedLibraryFolders.Add(modelFolder);
                }
            }

            var candidateRoots = new List<string>();
            if (canInspectGeneratedBuilds && Directory.Exists(GeneratedRoot))
            {
                foreach (string directory in Directory.GetDirectories(GeneratedRoot))
                {
                    string root = NormalizePath(directory);
                    string prefix = GeneratedRoot + "/Build_";
                    if (root.StartsWith(prefix, StringComparison.Ordinal) &&
                        !string.Equals(root, activeRoot, StringComparison.Ordinal) &&
                        AssetDatabase.IsValidFolder(root))
                        candidateRoots.Add(root);
                }
            }

            if (Directory.Exists(LibraryModelRoot))
            {
                foreach (string directory in Directory.GetDirectories(LibraryModelRoot))
                {
                    string root = NormalizePath(directory);
                    if (!root.StartsWith(LibraryModelRoot + "/Variant_", StringComparison.Ordinal) ||
                        !AssetDatabase.IsValidFolder(root) || protectedLibraryFolders.Contains(root))
                        continue;
                    candidateRoots.Add(root);
                }
            }

            var candidatesByRoot = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var allCandidates = new HashSet<string>();
            foreach (string root in candidateRoots)
            {
                string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { root });
                var rootCandidates = new List<string>();
                foreach (string guid in guids)
                {
                    string path = NormalizePath(AssetDatabase.GUIDToAssetPath(guid));
                    if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path) ||
                        string.Equals(path, ActiveKitPath, StringComparison.Ordinal))
                        continue;
                    if (allCandidates.Add(path))
                        rootCandidates.Add(path);
                }
                if (rootCandidates.Count > 0)
                    candidatesByRoot[root] = rootCandidates;
            }

            if (allCandidates.Count == 0)
                return report;

            var externalAssets = new List<string>();
            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                string normalized = NormalizePath(path);
                if (!string.IsNullOrEmpty(normalized) && !AssetDatabase.IsValidFolder(normalized) &&
                    !allCandidates.Contains(normalized))
                    externalAssets.Add(normalized);
            }

            var externallyReferenced = new HashSet<string>();
            if (externalAssets.Count > 0)
            {
                // Recursive dependencies catch scene -> prefab -> mesh/material/texture references.
                foreach (string dependency in AssetDatabase.GetDependencies(externalAssets.ToArray(), true))
                    externallyReferenced.Add(NormalizePath(dependency));
            }

            foreach (KeyValuePair<string, List<string>> group in candidatesByRoot)
            {
                bool protectedByReference = false;
                foreach (string candidate in group.Value)
                {
                    if (externallyReferenced.Contains(candidate))
                    {
                        protectedByReference = true;
                        report.referencedPaths.Add(candidate);
                    }
                    else
                    {
                        report.safePaths.Add(candidate);
                    }
                }

                var summary = new CleanupGroup { root = group.Key, assetCount = group.Value.Count };
                if (protectedByReference)
                {
                    report.protectedGroups.Add(summary);
                    // Do not offer partial deletion: keep an entire generation intact if anything uses it.
                    foreach (string candidate in group.Value)
                    {
                        report.safePaths.Remove(candidate);
                        if (!externallyReferenced.Contains(candidate))
                            report.referencedPaths.Add(candidate);
                    }
                }
                else
                {
                    report.safeGroups.Add(summary);
                }
            }

            report.safePaths.Sort(StringComparer.Ordinal);
            report.referencedPaths.Sort(StringComparer.Ordinal);
            report.safeGroups.Sort((a, c) => string.CompareOrdinal(a.root, c.root));
            report.protectedGroups.Sort((a, c) => string.CompareOrdinal(a.root, c.root));
            return report;
        }

        /// <summary>
        /// Re-audits immediately before deleting selected generations. Any generation that gained
        /// an external dependency since review is preserved in full.
        /// </summary>
        public static int DeleteSafeGroups(
            CleanupReport reviewedReport, HashSet<string> selectedRoots,
            ICollection<string> protectedLibraryModelPaths = null)
        {
            if (reviewedReport == null || selectedRoots == null || selectedRoots.Count == 0)
                return 0;

            var reviewedRoots = new HashSet<string>(StringComparer.Ordinal);
            foreach (CleanupGroup group in reviewedReport.safeGroups)
                if (group != null && !string.IsNullOrEmpty(group.root))
                    reviewedRoots.Add(NormalizePath(group.root));

            CleanupReport fresh = AnalyzeCleanup(protectedLibraryModelPaths);
            if (!string.IsNullOrEmpty(fresh.blockingMessage))
                return 0;

            int deleted = 0;
            foreach (CleanupGroup group in fresh.safeGroups)
            {
                string root = NormalizePath(group.root);
                if (!reviewedRoots.Contains(root) || !selectedRoots.Contains(root))
                    continue;

                bool managedBuild = root.StartsWith(GeneratedRoot + "/Build_", StringComparison.Ordinal);
                bool managedLibraryModel = root.StartsWith(LibraryModelRoot + "/Variant_", StringComparison.Ordinal) &&
                    string.Equals(NormalizePath(Path.GetDirectoryName(root)), LibraryModelRoot, StringComparison.Ordinal);
                if ((managedBuild || managedLibraryModel) && AssetDatabase.IsValidFolder(root))
                {
                    // Each generated build/model folder is one complete output unit.
                    if (AssetDatabase.DeleteAsset(root))
                        deleted += group.assetCount;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return deleted;
        }

        private static string NormalizePath(string path) => string.IsNullOrEmpty(path)
            ? string.Empty
            : path.Replace('\\', '/');

        private static bool ValidateSettings(TreeSettings settings, out string error)
        {
            if (settings == null)
            {
                error = "settings are missing";
                return false;
            }

            if (!Enum.IsDefined(typeof(TreeSpecies), settings.species) ||
                !Enum.IsDefined(typeof(TreeColorway), settings.colorway))
            {
                error = "species or colourway enum is out of range";
                return false;
            }

            if (!InRange(settings.height, 0.5f, 1.6f) ||
                !InRange(settings.crownWidth, 0.6f, 1.5f) ||
                !InRange(settings.trunkThickness, 0.6f, 1.6f) ||
                !InRange(settings.foliageDensity, 0.6f, 1.25f) ||
                !InRange(settings.leafSize, 0.6f, 1.5f) ||
                !InRange(settings.asymmetry, 0f, 1f) ||
                !InRange(settings.gnarliness, 0f, 1f) ||
                !InRange(settings.colorVariation, 0f, 1f) ||
                !IsFinite(settings.leafTint.r) || !IsFinite(settings.leafTint.g) ||
                !IsFinite(settings.leafTint.b) || !IsFinite(settings.leafTint.a) ||
                !IsFinite(settings.barkTint.r) || !IsFinite(settings.barkTint.g) ||
                !IsFinite(settings.barkTint.b) || !IsFinite(settings.barkTint.a))
            {
                error = "one or more dimensions, density or colour values are outside the supported range";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool InRange(float value, float min, float max) =>
            IsFinite(value) && value >= min && value <= max;

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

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

        /// <summary>Creates a generated asset, or overwrites it in place within its isolated generation.</summary>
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
