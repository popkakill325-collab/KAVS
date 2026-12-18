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
    /// Создаёт конечный остров на Unity Terrain, используя существующую функцию процедурного шума.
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

        [MenuItem("Tools/Островной мир/Редактор острова", priority = 20)]
        private static void Open()
        {
            // Clear the old project-wide MainMenu Play Mode override so this editor tool stays isolated.
            EditorSceneManager.playModeStartScene = null;
            KavsIslandTerrainBuilder window = GetWindow<KavsIslandTerrainBuilder>();
            window.titleContent = new GUIContent("Редактор острова");
            window.minSize = new Vector2(390f, 580f);
            window.Show();
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("РЕДАКТОР ОСТРОВА", EditorStyles.largeLabel);
            EditorGUILayout.HelpBox(
                "Самостоятельный инструмент для создания конечного острова на Unity Terrain. " +
                "Он не запускает игру. Перед созданием предпросмотра открытые сцены сохраняются; после успешной генерации они закрываются, а их файлы остаются на месте.",
                MessageType.Info);

            EditorGUILayout.Space(6f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Размер и детализация", EditorStyles.boldLabel);
            seed = EditorGUILayout.IntField("Сид генерации", seed);
            terrainSize = EditorGUILayout.IntPopup(
                "Размер участка (м)",
                terrainSize,
                new[] { "384", "512", "640", "768" },
                TerrainSizes);
            heightmapResolution = EditorGUILayout.IntPopup(
                "Точек карты высот",
                heightmapResolution,
                new[] { "257 × 257", "513 × 513", "1025 × 1025" },
                HeightmapResolutions);
            alphamapResolution = EditorGUILayout.IntPopup(
                "Разрешение материалов",
                alphamapResolution,
                new[] { "256 × 256", "512 × 512" },
                AlphamapResolutions);

            float sampleSpacing = terrainSize / (float)(heightmapResolution - 1);
            EditorGUILayout.LabelField("Шаг между точками", sampleSpacing.ToString("0.##") + " м");
            EditorGUILayout.LabelField("Всего точек высоты", (heightmapResolution * heightmapResolution).ToString("N0"));
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Форма острова и берег", EditorStyles.boldLabel);
            float maxIslandRadius = Mathf.Max(110f, terrainSize * 0.5f - 8.5f - shorelineWidth);
            islandRadius = EditorGUILayout.Slider("Радиус суши (м)", islandRadius, 110f, maxIslandRadius);
            islandAspect = EditorGUILayout.Slider("Форма острова", islandAspect, 0.72f, 1f);
            shorelineWidth = EditorGUILayout.Slider("Ширина берега (м)", shorelineWidth, 8f, 40f);
            seabedDepth = EditorGUILayout.Slider("Глубина дна (м)", seabedDepth, 12f, 36f);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Рельеф", EditorStyles.boldLabel);
            terrainHeight = EditorGUILayout.Slider("Диапазон высот (м)", terrainHeight, 80f, 140f);
            baseLandHeight = EditorGUILayout.Slider("Высота побережья (м)", baseLandHeight, 3f, 12f);
            broadRelief = EditorGUILayout.Slider("Плавные холмы", broadRelief, 1f, 10f);
            smallRelief = EditorGUILayout.Slider("Мелкие неровности", smallRelief, 0.25f, 3f);
            mainHillHeight = EditorGUILayout.Slider("Высота главного холма", mainHillHeight, 18f, 48f);
            mainHillRadius = EditorGUILayout.Slider("Размер главного холма", mainHillRadius, 42f, 90f);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Вода и предпросмотр", EditorStyles.boldLabel);
            createOceanSurface = EditorGUILayout.ToggleLeft("Создать поверхность океана", createOceanSurface);
            frameGeneratedTerrain = EditorGUILayout.ToggleLeft("Навести вид на созданный остров", frameGeneratedTerrain);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(
                "Стартовые параметры: участок 512 м и карта высот 513 × 513 (примерно 1 м между точками). " +
                "Создаётся отдельная сцена предпросмотра, четыре слоя рельефа, океан и TerrainCollider.",
                MessageType.None);

            using (new EditorGUI.DisabledScope(!ValidateSettings(false)))
            {
                if (GUILayout.Button("СОЗДАТЬ ОСТРОВ", GUILayout.Height(38f)))
                    GenerateIsland();
            }

            EditorGUILayout.EndScrollView();
        }

        private bool EnsureCurrentScenesSaved()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded || !string.IsNullOrEmpty(scene.path))
                    continue;

                string scenePath = EditorUtility.SaveFilePanelInProject(
                    "Сохранить текущую сцену",
                    "Рабочая_сцена",
                    "unity",
                    "Перед созданием отдельного предпросмотра Unity должна сохранить текущую сцену.",
                    "Assets/Game/Scenes");

                if (string.IsNullOrEmpty(scenePath))
                    return false;

                if (!EditorSceneManager.SaveScene(scene, scenePath))
                    return false;
            }

            return true;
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
                    "Некорректные параметры острова",
                    "Остров и береговая зона должны помещаться в выбранный размер Terrain. Диапазона высот должно хватать для дна океана и самой высокой точки.",
                    "OK");
            }

            return valid;
        }

        private void GenerateIsland()
        {
            if (!ValidateSettings(true))
                return;

            if (!EnsureCurrentScenesSaved())
            {
                EditorUtility.DisplayDialog(
                    "Создание отменено",
                    "Текущая сцена должна быть сохранена перед открытием отдельного предпросмотра. " +
                    "Сцена не изменена, генерация не запускалась.",
                    "Понятно");
                return;
            }

            string outputFolder = null;
            GameObject terrainObject = null;
            GameObject waterObject = null;
            GameObject sunObject = null;
            GameObject cameraObject = null;
            TerrainData data = null;
            Scene previewScene = default;
            Scene[] previousScenes = new Scene[SceneManager.sceneCount];
            for (int i = 0; i < previousScenes.Length; i++)
                previousScenes[i] = SceneManager.GetSceneAt(i);

            try
            {
                outputFolder = CreateUniqueOutputFolder(seed);
                EditorUtility.DisplayProgressBar("Редактор острова", "Подготовка отдельной сцены предпросмотра…", 0.03f);
                previewScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                if (!previewScene.IsValid() || !previewScene.isLoaded)
                    throw new InvalidOperationException("Unity не смогла создать отдельную сцену предпросмотра.");

                if (!SceneManager.SetActiveScene(previewScene))
                    throw new InvalidOperationException("Unity не смогла активировать сцену предпросмотра.");
                EditorUtility.DisplayProgressBar("Редактор острова", "Подготовка данных рельефа…", 0.05f);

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
                EditorUtility.DisplayProgressBar("Редактор острова", "Создание материалов рельефа…", 0.58f);

                TerrainLayer[] layers = CreateTerrainLayers(outputFolder);
                data.terrainLayers = layers;
                float[,,] alpha = BuildAlphamap(heights, resolution, data.alphamapResolution);
                data.SetHeights(0, 0, heights);
                data.SetAlphamaps(0, 0, alpha);

                string dataPath = outputFolder + "/Island_TerrainData.asset";
                AssetDatabase.CreateAsset(data, dataPath);
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();

                EditorUtility.DisplayProgressBar("Редактор острова", "Создание поверхности и океана…", 0.86f);
                terrainObject = Terrain.CreateTerrainGameObject(data);
                terrainObject.name = "Островной рельеф (сид " + seed + ")";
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

                Undo.RegisterCreatedObjectUndo(terrainObject, "Создать рельеф острова");

                if (createOceanSurface)
                    waterObject = CreateOcean(outputFolder);

                sunObject = CreateSun();
                cameraObject = CreatePreviewCamera();
                AssetDatabase.SaveAssets();

                string previewScenePath = outputFolder + "/Island_Preview.unity";
                if (!EditorSceneManager.SaveScene(previewScene, previewScenePath))
                    throw new InvalidOperationException("Unity не смогла сохранить сцену предпросмотра.");

                // Keep the preview isolated from the game menu and gameplay bootstrap scenes.
                for (int i = previousScenes.Length - 1; i >= 0; i--)
                {
                    Scene previousScene = previousScenes[i];
                    if (previousScene.IsValid() && previousScene.isLoaded)
                        EditorSceneManager.CloseScene(previousScene, true);
                }
                SceneManager.SetActiveScene(previewScene);

                Selection.activeGameObject = terrainObject;
                EditorGUIUtility.PingObject(data);

                if (frameGeneratedTerrain && SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView.pivot = new Vector3(0f, 12f, 0f);
                    SceneView.lastActiveSceneView.size = terrainSize * 1.1f;
                    SceneView.lastActiveSceneView.Repaint();
                }

                Debug.Log(
                    "[Редактор острова] Создана сцена: " + previewScenePath +
                    " | Данные рельефа: " + dataPath +
                    " | размер: " + terrainSize + " м | карта высот: " + resolution + " × " + resolution +
                    " | сид: " + seed + ".");

                EditorUtility.DisplayDialog(
                    "Остров создан",
                    "Создана и сохранена отдельная сцена предпросмотра:\n" + previewScenePath +
                    "\n\nДанные рельефа: " + dataPath +
                    "\nКарта высот: " + resolution + " × " + resolution +
                    "\nИгровые сцены и старый генератор не изменялись.",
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
                    "Ошибка создания острова",
                    "Не удалось создать остров. Незавершённые файлы удалены.\n\n" + exception.Message,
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
                    EditorUtility.DisplayProgressBar("Редактор острова", "Расчёт карты высот…", progress);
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
                    EditorUtility.DisplayProgressBar("Редактор острова", "Распределение материалов по рельефу…", progress);
                }
            }

            return alpha;
        }

        private TerrainLayer[] CreateTerrainLayers(string folder)
        {
            TerrainPalette palette = new TerrainPalette();
            return new[]
            {
                CreateLayer(folder, "Трава", palette.grass, new Vector2(14f, 14f), 1),
                CreateLayer(folder, "Песок", palette.sand, new Vector2(9f, 9f), 2),
                CreateLayer(folder, "Грунт", palette.dirt, new Vector2(11f, 11f), 3),
                CreateLayer(folder, "Камень", palette.rock, new Vector2(13f, 13f), 4)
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
            string texturePath = folder + "/Island_" + name + "_Tile.asset";
            AssetDatabase.CreateAsset(texture, texturePath);

            TerrainLayer layer = new TerrainLayer
            {
                name = "Остров " + name,
                diffuseTexture = texture,
                tileSize = tileSize,
                tileOffset = Vector2.zero,
                metallic = 0f,
                smoothness = textureStyle == 4 ? 0.12f : 0.04f
            };

            AssetDatabase.CreateAsset(layer, folder + "/Island_" + name + ".terrainlayer");
            return layer;
        }

        private static Texture2D CreateTileTexture(string name, Color tint, int style)
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = "Остров " + name + " Tile",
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
                Debug.LogWarning("[Редактор острова] Материал существующей воды не найден. Остров создан без поверхности океана.");
                return null;
            }

            UniversalRenderPipelineAsset activeUrp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Material seaMaterial = new Material(sourceMaterial)
            {
                name = "Океан острова"
            };
            seaMaterial.SetFloat("_UseDepth", activeUrp != null && activeUrp.supportsCameraDepthTexture ? 1f : 0f);
            seaMaterial.SetFloat("_UseOpaque", activeUrp != null && activeUrp.supportsCameraOpaqueTexture ? 1f : 0f);
            seaMaterial.SetFloat("_Facet", 1.8f);
            seaMaterial.SetFloat("_Wave", 0.9f);
            AssetDatabase.CreateAsset(seaMaterial, outputFolder + "/Island_Sea.mat");

            float oceanSize = terrainSize * 4f;
            float half = oceanSize * 0.5f;
            Mesh oceanMesh = new Mesh
            {
                name = "Сетка поверхности океана"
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
            AssetDatabase.CreateAsset(oceanMesh, outputFolder + "/Island_Ocean_Surface_Mesh.asset");

            GameObject ocean = new GameObject("Поверхность океана");
            MeshFilter filter = ocean.AddComponent<MeshFilter>();
            filter.sharedMesh = oceanMesh;
            MeshRenderer renderer = ocean.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = seaMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Undo.RegisterCreatedObjectUndo(ocean, "Создать поверхность океана");
            return ocean;
        }

        private static GameObject CreateSun()
        {
            GameObject sun = new GameObject("Солнце острова");
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.94f, 0.82f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            RenderSettings.sun = light;
            Undo.RegisterCreatedObjectUndo(sun, "Создать солнце острова");
            return sun;
        }

        private GameObject CreatePreviewCamera()
        {
            GameObject cameraObject = new GameObject("Камера предпросмотра острова");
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
            Undo.RegisterCreatedObjectUndo(cameraObject, "Создать камеру предпросмотра");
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
