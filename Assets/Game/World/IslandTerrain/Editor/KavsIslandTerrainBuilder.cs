#if UNITY_EDITOR
using System;
using LowPolyLand;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kavs.World.EditorTools
{
    /// <summary>
    /// Creates a finite, smooth Unity Terrain island from KAVS procedural noise.
    /// This is a non-destructive editor tool: it does not remove or modify the legacy generator.
    /// </summary>
    public sealed class KavsIslandTerrainBuilder : EditorWindow
    {
        private const string GeneratedRoot = "Assets/Game/World/IslandTerrain/Generated";
        private const string SeaMaterialPath = "Assets/Game/World/LowPolyLand/Materials/LowPoly_Sea.mat";

        private static readonly int[] TerrainSizes = { 384, 512, 640, 768 };
        private static readonly int[] HeightmapResolutions = { 257, 513, 1025 };
        private static readonly int[] AlphamapResolutions = { 256, 512 };

        [SerializeField] private int seed = 1337;
        [SerializeField] private int terrainSize = 512;
        [SerializeField] private int heightmapResolution = 513;
        [SerializeField] private int alphamapResolution = 512;
        [SerializeField] private float islandRadius = 178f;
        [SerializeField, Range(0.72f, 1f)] private float islandAspect = 0.88f;
        [SerializeField, Range(8f, 40f)] private float shorelineWidth = 22f;
        [SerializeField, Range(12f, 36f)] private float seabedDepth = 22f;
        [SerializeField, Range(80f, 140f)] private float terrainHeight = 100f;
        [SerializeField, Range(3f, 12f)] private float baseLandHeight = 7f;
        [SerializeField, Range(1f, 10f)] private float broadRelief = 5.5f;
        [SerializeField, Range(0.25f, 3f)] private float smallRelief = 1.35f;
        [SerializeField, Range(18f, 48f)] private float mainHillHeight = 34f;
        [SerializeField, Range(42f, 90f)] private float mainHillRadius = 64f;
        [SerializeField] private bool createOceanSurface = true;
        [SerializeField] private bool frameGeneratedTerrain = true;

        private Vector2 scroll;

        [MenuItem("Tools/KAVS/Island Terrain Builder", priority = 20)]
        private static void Open()
        {
            KavsIslandTerrainBuilder window = GetWindow<KavsIslandTerrainBuilder>("KAVS Island");
            window.minSize = new Vector2(360f, 520f);
            window.Show();
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.LabelField("Finite island terrain", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Builds a baked Unity Terrain and opens a separate preview scene. The existing MainMenu, GameWorld and legacy generator remain untouched.",
                MessageType.Info);

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Terrain resolution", EditorStyles.boldLabel);
            seed = EditorGUILayout.IntField("Seed", seed);
            terrainSize = EditorGUILayout.IntPopup(
                "Terrain size (m)",
                terrainSize,
                new[] { "384", "512", "640", "768" },
                TerrainSizes);
            heightmapResolution = EditorGUILayout.IntPopup(
                "Heightmap points",
                heightmapResolution,
                new[] { "257 × 257", "513 × 513", "1025 × 1025" },
                HeightmapResolutions);
            alphamapResolution = EditorGUILayout.IntPopup(
                "Material map",
                alphamapResolution,
                new[] { "256 × 256", "512 × 512" },
                AlphamapResolutions);

            float sampleSpacing = terrainSize / (float)(heightmapResolution - 1);
            EditorGUILayout.LabelField("Height sample spacing", sampleSpacing.ToString("0.##") + " m");
            EditorGUILayout.LabelField("Height samples", (heightmapResolution * heightmapResolution).ToString("N0"));

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Island shape", EditorStyles.boldLabel);
            float maxIslandRadius = Mathf.Max(110f, terrainSize * 0.5f - 8.5f - shorelineWidth);
            islandRadius = EditorGUILayout.Slider("Main radius (m)", islandRadius, 110f, maxIslandRadius);
            islandAspect = EditorGUILayout.Slider("Shape aspect", islandAspect, 0.72f, 1f);
            shorelineWidth = EditorGUILayout.Slider("Shore transition (m)", shorelineWidth, 8f, 40f);
            seabedDepth = EditorGUILayout.Slider("Ocean floor depth (m)", seabedDepth, 12f, 36f);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Relief", EditorStyles.boldLabel);
            terrainHeight = EditorGUILayout.Slider("Terrain vertical range (m)", terrainHeight, 80f, 140f);
            baseLandHeight = EditorGUILayout.Slider("Coastal land height (m)", baseLandHeight, 3f, 12f);
            broadRelief = EditorGUILayout.Slider("Broad hills", broadRelief, 1f, 10f);
            smallRelief = EditorGUILayout.Slider("Small variation", smallRelief, 0.25f, 3f);
            mainHillHeight = EditorGUILayout.Slider("Main hill height", mainHillHeight, 18f, 48f);
            mainHillRadius = EditorGUILayout.Slider("Main hill radius", mainHillRadius, 42f, 90f);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Output", EditorStyles.boldLabel);
            createOceanSurface = EditorGUILayout.ToggleLeft("Create ocean using existing KAVS water material", createOceanSurface);
            frameGeneratedTerrain = EditorGUILayout.ToggleLeft("Frame generated terrain in Scene view", frameGeneratedTerrain);

            EditorGUILayout.Space(10f);
            EditorGUILayout.HelpBox(
                "Default: 512 m terrain, 513 × 513 height samples (about 1 m between samples). " +
                "The builder creates a separate saved preview scene, four terrain layers, an ocean surface and a Unity TerrainCollider.",
                MessageType.None);

            using (new EditorGUI.DisabledScope(!ValidateSettings(false)))
            {
                if (GUILayout.Button("Generate island terrain asset", GUILayout.Height(34f)))
                    GenerateIsland();
            }

            EditorGUILayout.EndScrollView();
        }

        private bool ValidateSettings(bool showDialog)
        {
            bool valid = terrainSize > 0 &&
                         heightmapResolution >= 33 &&
                         alphamapResolution >= 16 &&
                         islandRadius + shorelineWidth < terrainSize * 0.5f - 8f &&
                         terrainHeight > seabedDepth + baseLandHeight + broadRelief + smallRelief + mainHillHeight + 4f;

            if (!valid && showDialog)
            {
                EditorUtility.DisplayDialog(
                    "Invalid island settings",
                    "The island and shoreline must fit inside the terrain, and the vertical range must contain the seabed and highest hill.",
                    "OK");
            }

            return valid;
        }

        private void GenerateIsland()
        {
            if (!ValidateSettings(true))
                return;

            string outputFolder = null;
            GameObject terrainObject = null;
            GameObject waterObject = null;
            GameObject sunObject = null;
            GameObject cameraObject = null;
            TerrainData data = null;
            Scene previewScene = default;

            try
            {
                outputFolder = CreateUniqueOutputFolder(seed);
                EditorUtility.DisplayProgressBar("KAVS Island Builder", "Creating isolated preview scene…", 0.03f);
                previewScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                if (!previewScene.IsValid() || !previewScene.isLoaded)
                    throw new InvalidOperationException("Unity could not create the island preview scene.");

                if (!SceneManager.SetActiveScene(previewScene))
                    throw new InvalidOperationException("Unity could not activate the island preview scene.");
                EditorUtility.DisplayProgressBar("KAVS Island Builder", "Preparing terrain data…", 0.05f);

                NoiseParams noise = new TerrainNoise().ToParams(seed);

                data = new TerrainData
                {
                    heightmapResolution = heightmapResolution,
                    size = new Vector3(terrainSize, terrainHeight, terrainSize),
                    alphamapResolution = alphamapResolution,
                    baseMapResolution = Mathf.Clamp(alphamapResolution, 128, 1024)
                };

                int resolution = data.heightmapResolution;
                float[,] heights = BuildHeightmap(resolution, noise);
                EditorUtility.DisplayProgressBar("KAVS Island Builder", "Building terrain materials…", 0.58f);

                TerrainLayer[] layers = CreateTerrainLayers(outputFolder);
                data.terrainLayers = layers;
                float[,,] alpha = BuildAlphamap(heights, resolution, data.alphamapResolution);
                data.SetHeights(0, 0, heights);
                data.SetAlphamaps(0, 0, alpha);

                string dataPath = outputFolder + "/KAVS_Island_TerrainData.asset";
                AssetDatabase.CreateAsset(data, dataPath);
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();

                EditorUtility.DisplayProgressBar("KAVS Island Builder", "Creating Terrain and ocean…", 0.86f);
                terrainObject = Terrain.CreateTerrainGameObject(data);
                terrainObject.name = "KAVS Island Terrain (Seed " + seed + ")";
                terrainObject.transform.position = new Vector3(-terrainSize * 0.5f, -seabedDepth, -terrainSize * 0.5f);

                Terrain terrain = terrainObject.GetComponent<Terrain>();
                UniversalRenderPipelineAsset activeUrp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (activeUrp != null && activeUrp.defaultTerrainMaterial != null)
                    terrain.materialTemplate = activeUrp.defaultTerrainMaterial;
                terrain.drawInstanced = true;
                terrain.heightmapPixelError = 5f;
                terrain.basemapDistance = Mathf.Min(terrainSize, 512f);
                terrain.treeDistance = 0f;
                terrain.detailObjectDistance = 0f;
                terrain.allowAutoConnect = false;

                TerrainCollider terrainCollider = terrainObject.GetComponent<TerrainCollider>();
                if (terrainCollider != null)
                    terrainCollider.terrainData = data;

                Undo.RegisterCreatedObjectUndo(terrainObject, "Create KAVS Island Terrain");

                if (createOceanSurface)
                    waterObject = CreateOcean(outputFolder);

                sunObject = CreateSun();
                cameraObject = CreatePreviewCamera();
                AssetDatabase.SaveAssets();

                string previewScenePath = outputFolder + "/KAVS_Island_Preview.unity";
                if (!EditorSceneManager.SaveScene(previewScene, previewScenePath))
                    throw new InvalidOperationException("Unity could not save the island preview scene.");

                Selection.activeGameObject = terrainObject;
                EditorGUIUtility.PingObject(data);

                if (frameGeneratedTerrain && SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView.pivot = new Vector3(0f, 12f, 0f);
                    SceneView.lastActiveSceneView.size = terrainSize * 1.1f;
                    SceneView.lastActiveSceneView.Repaint();
                }

                Debug.Log(
                    "[KAVS Island Builder] Created " + previewScenePath +
                    " | TerrainData " + dataPath +
                    " | size " + terrainSize + " m | heightmap " + resolution + " × " + resolution +
                    " | seed " + seed + ".");

                EditorUtility.DisplayDialog(
                    "Island preview generated",
                    "A separate preview scene was created and saved:\n" + previewScenePath +
                    "\n\nTerrainData: " + dataPath +
                    "\nHeightmap: " + resolution + " × " + resolution +
                    "\nThe existing game scenes and legacy generator were not changed.",
                    "OK");
            }
            catch (Exception exception)
            {
                if (previewScene.IsValid() && previewScene.isLoaded)
                    EditorSceneManager.CloseScene(previewScene, true);

                if (waterObject != null)
                    DestroyImmediate(waterObject);
                if (terrainObject != null)
                    DestroyImmediate(terrainObject);
                if (sunObject != null)
                    DestroyImmediate(sunObject);
                if (cameraObject != null)
                    DestroyImmediate(cameraObject);
                if (data != null && !AssetDatabase.Contains(data))
                    DestroyImmediate(data);

                if (!string.IsNullOrEmpty(outputFolder))
                    AssetDatabase.DeleteAsset(outputFolder);
                Debug.LogException(exception);
                EditorUtility.DisplayDialog(
                    "Island generation failed",
                    "The island preview could not be generated. The partial output folder was removed.\n\n" + exception.Message,
                    "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private float[,] BuildHeightmap(int resolution, in NoiseParams noise)
        {
            float[,] heights = new float[resolution, resolution];
            float spacing = terrainSize / (float)(resolution - 1);
            float origin = -terrainSize * 0.5f;
            float radiusZ = islandRadius * islandAspect;
            float hillX = Mathf.Sin(noise.offset.x * 0.0031f) * islandRadius * 0.17f;
            float hillZ = Mathf.Cos(noise.offset.y * 0.0037f) * radiusZ * 0.17f;

            for (int z = 0; z < resolution; z++)
            {
                float worldZ = origin + z * spacing;
                for (int x = 0; x < resolution; x++)
                {
                    float worldX = origin + x * spacing;
                    float worldY = EvaluateIslandHeight(worldX, worldZ, hillX, hillZ, noise);
                    heights[z, x] = Mathf.Clamp01((worldY + seabedDepth) / terrainHeight);
                }

                if ((z & 31) == 0)
                {
                    float progress = 0.08f + 0.43f * z / (resolution - 1f);
                    EditorUtility.DisplayProgressBar("KAVS Island Builder", "Sampling heightmap…", progress);
                }
            }

            return heights;
        }

        private float EvaluateIslandHeight(
            float x,
            float z,
            float hillX,
            float hillZ,
            in NoiseParams noise)
        {
            float distance = Mathf.Sqrt(x * x + (z / islandAspect) * (z / islandAspect));
            float2 point = new float2(x, z);

            float edgeNoise = LowPolyNoise.Fbm(
                point / 105f + noise.offset + new float2(37.1f, 81.7f),
                3, 2f, 0.5f) * shorelineWidth * 0.42f;
            float edgeRadius = islandRadius + edgeNoise;
            float landMask = 1f - Smooth01(
                (distance - (edgeRadius - shorelineWidth)) / (shorelineWidth * 2f));

            if (landMask <= 0.0001f)
                return -seabedDepth;

            float broad = LowPolyNoise.Fbm(
                point / 138f + noise.offset + new float2(11.7f, 29.3f),
                4, 2f, 0.5f);
            float detail = LowPolyNoise.Fbm(
                point / 52f + noise.offset + new float2(73.2f, 5.9f),
                3, 2f, 0.5f);

            float landHeight = baseLandHeight + broad * broadRelief + detail * smallRelief;
            landHeight = Mathf.Max(1.5f, landHeight);

            float hillDistance = Vector2.Distance(new Vector2(x, z), new Vector2(hillX, hillZ));
            float hillShape = 1f - Smooth01(hillDistance / mainHillRadius);
            hillShape = hillShape * hillShape * (0.90f + 0.10f * (broad * 0.5f + 0.5f));
            landHeight += mainHillHeight * hillShape;

            return Mathf.Lerp(-seabedDepth, landHeight, landMask);
        }

        private float[,,] BuildAlphamap(float[,] heights, int heightResolution, int alphaResolution)
        {
            float[,,] alpha = new float[alphaResolution, alphaResolution, 4];
            float heightStep = terrainSize / (float)(heightResolution - 1);
            float worldBaseY = -seabedDepth;
            int last = heightResolution - 1;

            for (int z = 0; z < alphaResolution; z++)
            {
                int hz = Mathf.Clamp(
                    Mathf.RoundToInt(z / (float)(alphaResolution - 1) * last), 0, last);
                int hz0 = Mathf.Max(0, hz - 1);
                int hz1 = Mathf.Min(last, hz + 1);
                float dz = Mathf.Max(1, hz1 - hz0) * heightStep;

                for (int x = 0; x < alphaResolution; x++)
                {
                    int hx = Mathf.Clamp(
                        Mathf.RoundToInt(x / (float)(alphaResolution - 1) * last), 0, last);
                    int hx0 = Mathf.Max(0, hx - 1);
                    int hx1 = Mathf.Min(last, hx + 1);
                    float dx = Mathf.Max(1, hx1 - hx0) * heightStep;

                    float worldHeight = worldBaseY + heights[hz, hx] * terrainHeight;
                    float gx = (heights[hz, hx1] - heights[hz, hx0]) * terrainHeight / dx;
                    float gz = (heights[hz1, hx] - heights[hz0, hx]) * terrainHeight / dz;
                    float slopeDegrees = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;

                    float sand = 1f - Smooth01((worldHeight - 0.5f) / 3.2f);
                    float rock = Smooth01((slopeDegrees - 28f) / 15f);
                    float dirt = Smooth01((slopeDegrees - 10f) / 22f) * (1f - rock);
                    sand *= 1f - rock;
                    float grass = Mathf.Max(0.03f, 1f - sand - dirt - rock);

                    float sum = grass + sand + dirt + rock;
                    alpha[z, x, 0] = grass / sum;
                    alpha[z, x, 1] = sand / sum;
                    alpha[z, x, 2] = dirt / sum;
                    alpha[z, x, 3] = rock / sum;
                }

                if ((z & 31) == 0)
                {
                    float progress = 0.60f + 0.19f * z / (alphaResolution - 1f);
                    EditorUtility.DisplayProgressBar("KAVS Island Builder", "Painting terrain layers…", progress);
                }
            }

            return alpha;
        }

        private TerrainLayer[] CreateTerrainLayers(string folder)
        {
            TerrainPalette palette = new TerrainPalette();
            return new[]
            {
                CreateLayer(folder, "Grass", palette.grass, new Vector2(14f, 14f), 1),
                CreateLayer(folder, "Sand", palette.sand, new Vector2(9f, 9f), 2),
                CreateLayer(folder, "Dirt", palette.dirt, new Vector2(11f, 11f), 3),
                CreateLayer(folder, "Rock", palette.rock, new Vector2(13f, 13f), 4)
            };
        }

        private TerrainLayer CreateLayer(
            string folder,
            string name,
            Color tint,
            Vector2 tileSize,
            int textureStyle)
        {
            Texture2D texture = CreateTileTexture(name, tint, textureStyle);
            string texturePath = folder + "/KAVS_" + name + "_Tile.asset";
            AssetDatabase.CreateAsset(texture, texturePath);

            TerrainLayer layer = new TerrainLayer
            {
                name = "KAVS " + name,
                diffuseTexture = texture,
                tileSize = tileSize,
                tileOffset = Vector2.zero,
                metallic = 0f,
                smoothness = textureStyle == 4 ? 0.12f : 0.04f
            };

            AssetDatabase.CreateAsset(layer, folder + "/KAVS_" + name + ".terrainlayer");
            return layer;
        }

        private static Texture2D CreateTileTexture(string name, Color tint, int style)
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = "KAVS " + name + " Tile",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };

            Color32[] pixels = new Color32[size * size];
            float phase = style * 17.31f;
            float contrast = style == 2 ? 0.12f : style == 4 ? 0.16f : 0.09f;

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float coarse = TileableNoise(u, v, 4f, phase) * 2f - 1f;
                    float medium = TileableNoise(u, v, 11f, phase + 13.7f) * 2f - 1f;
                    float fine = TileableNoise(u, v, 29f, phase + 41.3f) * 2f - 1f;
                    float variation = coarse * 0.52f + medium * 0.31f + fine * 0.17f;

                    if (style == 2)
                        variation = variation * 0.55f + fine * 0.45f;
                    else if (style == 4)
                        variation = variation * 0.75f + medium * 0.25f;

                    float factor = 1f + variation * contrast;
                    Color color = tint * factor;
                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }

        private static float TileableNoise(float u, float v, float frequency, float offset)
        {
            float px = u * frequency;
            float py = v * frequency;

            float topLeft = Mathf.PerlinNoise(px + offset, py + offset);
            float topRight = Mathf.PerlinNoise(px - frequency + offset, py + offset);
            float bottomLeft = Mathf.PerlinNoise(px + offset, py - frequency + offset);
            float bottomRight = Mathf.PerlinNoise(px - frequency + offset, py - frequency + offset);

            float top = Mathf.Lerp(topLeft, topRight, u);
            float bottom = Mathf.Lerp(bottomLeft, bottomRight, u);
            return Mathf.Lerp(top, bottom, v);
        }

        private GameObject CreateOcean(string outputFolder)
        {
            Material sourceMaterial = AssetDatabase.LoadAssetAtPath<Material>(SeaMaterialPath);
            if (sourceMaterial == null)
            {
                Debug.LogWarning("[KAVS Island Builder] Existing LowPoly_Sea material was not found. Terrain was generated without an ocean plane.");
                return null;
            }

            UniversalRenderPipelineAsset activeUrp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Material seaMaterial = new Material(sourceMaterial)
            {
                name = "KAVS Island Sea"
            };
            seaMaterial.SetFloat("_UseDepth", activeUrp != null && activeUrp.supportsCameraDepthTexture ? 1f : 0f);
            seaMaterial.SetFloat("_UseOpaque", activeUrp != null && activeUrp.supportsCameraOpaqueTexture ? 1f : 0f);
            seaMaterial.SetFloat("_Facet", 1.8f);
            seaMaterial.SetFloat("_Wave", 0.9f);
            AssetDatabase.CreateAsset(seaMaterial, outputFolder + "/KAVS_Island_Sea.mat");

            float oceanSize = terrainSize * 4f;
            float half = oceanSize * 0.5f;
            Mesh oceanMesh = new Mesh
            {
                name = "KAVS Ocean Surface Mesh"
            };
            oceanMesh.vertices = new[]
            {
                new Vector3(-half, 0f, -half),
                new Vector3(half, 0f, -half),
                new Vector3(-half, 0f, half),
                new Vector3(half, 0f, half)
            };
            oceanMesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            oceanMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            oceanMesh.RecalculateNormals();
            oceanMesh.RecalculateBounds();
            AssetDatabase.CreateAsset(oceanMesh, outputFolder + "/KAVS_Ocean_Surface_Mesh.asset");

            GameObject ocean = new GameObject("KAVS Ocean Surface");
            MeshFilter filter = ocean.AddComponent<MeshFilter>();
            filter.sharedMesh = oceanMesh;
            MeshRenderer renderer = ocean.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = seaMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Undo.RegisterCreatedObjectUndo(ocean, "Create KAVS Ocean Surface");
            return ocean;
        }

        private static GameObject CreateSun()
        {
            GameObject sun = new GameObject("KAVS Island Sun");
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.94f, 0.82f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            RenderSettings.sun = light;
            Undo.RegisterCreatedObjectUndo(sun, "Create KAVS Island Sun");
            return sun;
        }

        private GameObject CreatePreviewCamera()
        {
            GameObject cameraObject = new GameObject("KAVS Island Preview Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 52f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = terrainSize * 2f;
            camera.clearFlags = CameraClearFlags.Skybox;
            cameraObject.transform.position = new Vector3(0f, terrainSize * 0.46f, -terrainSize * 0.88f);
            cameraObject.transform.rotation = Quaternion.LookRotation(
                new Vector3(0f, 10f, 0f) - cameraObject.transform.position,
                Vector3.up);
            Undo.RegisterCreatedObjectUndo(cameraObject, "Create KAVS Island Preview Camera");
            return cameraObject;
        }

        private static string CreateUniqueOutputFolder(int worldSeed)
        {
            EnsureFolder(GeneratedRoot);
            string baseName = "Island_" + worldSeed;
            string folderName = baseName;
            int suffix = 1;

            while (AssetDatabase.IsValidFolder(GeneratedRoot + "/" + folderName))
                folderName = baseName + "_" + suffix++;

            string path = GeneratedRoot + "/" + folderName;
            AssetDatabase.CreateFolder(GeneratedRoot, folderName);
            return path;
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];

            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static float Smooth01(float value)
        {
            float t = Mathf.Clamp01(value);
            return t * t * (3f - 2f * t);
        }
    }
}
#endif
