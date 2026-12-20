using System;
using System.Collections;
using System.Collections.Generic;
using StarterAssets;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace KAVS.World
{
    /// <summary>One Terrain surface, three 64 m material boards and 18 samples per board.</summary>
    [DisallowMultipleComponent]
    public sealed class KAVSGeneratorLab : MonoBehaviour
    {
        public const string SceneName = "GeneratorLab";

        private const int TextureCount = 18;
        private const int BoardCount = 3;
        private const int LayerCount = 36;
        private const int Columns = 4;
        private const int Rows = 5;
        private const float TerrainSize = 256f;
        private const int HeightResolution = 257;
        private const int AlphaResolution = 512;
        private const float BoardSize = 64f;
        private const float SampleSize = 11f;
        private const float SampleGap = 1f;
        private const float SamplePitch = SampleSize + SampleGap;
        private const float GridWidth = Columns * SampleSize + (Columns - 1) * SampleGap;
        private const float GridHeight = Rows * SampleSize + (Rows - 1) * SampleGap;
        private const float GridLeftOffset = (BoardSize - GridWidth) * 0.5f;
        private const float GridBottom = -BoardSize * 0.5f + (BoardSize - GridHeight) * 0.5f;
        private const string CatalogResource = "KAVSGeneratorLabTextures";
        private const string StyleResource = "KavsGeneratorLab";
        private const string MainMenuPath = "Assets/Game/Scenes/MainMenu.unity";

        private static readonly float[] BoardCentersX = { -96f, 0f, 96f };
        private static readonly string[] BoardTitles =
        {
            "01 · ОДИНОЧНЫЕ ТЕКСТУРЫ",
            "02 · ТЕКСТУРА + ШУМ",
            "03 · СМЕШИВАНИЕ ПАР"
        };

        private enum BoardMode { Singles, SelfNoise, TexturePairs }

        private static Font signFont;
        private static bool signFontLoaded;

        private Transform player;
        private CharacterController characterController;
        private FirstPersonController movementController;
        private StarterAssetsInputs playerInputs;
        private InfiniteTerrain gameplayTerrain;

        private KAVSGeneratorLabCatalog catalog;
        private NoiseParams noiseParams;
        private int worldSeed = 1337;
        private float terrainMinHeight;
        private float terrainHeightRange;

        private TerrainData terrainData;
        private Terrain generatedTerrain;
        private GameObject terrainObject;
        private TerrainLayer[] runtimeLayers;
        private Material terrainMaterial;
        private readonly List<GameObject> runtimeMarkers = new List<GameObject>(120);

        private PanelSettings runtimePanelSettings;
        private GameObject eventSystemObject;
        private UIDocument uiDocument;
        private VisualElement uiPanel;
        private Label statusLabel;
        private Label selectedTitleLabel;
        private Label selectedDetailLabel;
        private Label hotkeyHint;
        private readonly List<Button> boardButtons = new List<Button>(BoardCount);
        private readonly List<Button> sampleButtons = new List<Button>(TextureCount);
        private Slider textureScaleSlider;
        private Slider offsetUSlider;
        private Slider offsetVSlider;
        private Slider noiseScaleSlider;
        private Slider blendThresholdSlider;
        private Slider blendSoftnessSlider;

        private BoardMode activeBoard;
        private int selectedSample;
        private bool worldReady;
        private bool panelVisible = true;

        // Apply is explicit: dragging a slider never rebuilds a 512x512x36 alpha map per frame.
        private float textureScale = 8f;
        private float textureOffsetU;
        private float textureOffsetV;
        private float noiseScale = 5.5f;
        private float blendThreshold = 0.5f;
        private float blendSoftness = 0.22f;
        private Coroutine applyRoutine;

        private Camera freeFlightCamera;
        private FlyCamera freeFlightController;
        private Behaviour freeFlightCameraBrain;
        private bool freeFlight;
        private bool flyCameraAddedByLab;
        private bool flyCameraWasEnabled;
        private bool cameraBrainWasEnabled;
        private bool movementControllerWasEnabled;
        private bool panelVisibleBeforeFlight;
        private float previousFlyCameraSpeed;
        private float previousFlyCameraFastMultiplier;

        public void Initialize(Transform playerRoot, CharacterController controller, FirstPersonController movement)
        {
            player = playerRoot;
            characterController = controller;
            movementController = movement;
            playerInputs = playerRoot != null ? playerRoot.GetComponent<StarterAssetsInputs>() : null;
            gameplayTerrain = GetComponent<InfiniteTerrain>();

            if (movementController != null)
            {
                movementController.MoveSpeed = Mathf.Max(movementController.MoveSpeed, 6f);
                movementController.SprintSpeed = Mathf.Max(movementController.SprintSpeed, 10f);
                movementController.SpeedChangeRate = Mathf.Max(movementController.SpeedChangeRate, 16f);
            }
        }

        private void Start()
        {
            catalog = Resources.Load<KAVSGeneratorLabCatalog>(CatalogResource);
            if (catalog == null || catalog.entries == null || catalog.entries.Length != TextureCount)
            {
                Debug.LogError($"[KAVS Generator Lab] Resources/{CatalogResource} must contain exactly 18 texture sets.", this);
                enabled = false;
                return;
            }

            for (int i = 0; i < TextureCount; i++)
            {
                if (catalog.entries[i] == null || catalog.entries[i].albedo == null)
                {
                    Debug.LogError($"[KAVS Generator Lab] Texture {i + 1:00} has no albedo texture.", this);
                    enabled = false;
                    return;
                }
            }

            if (player == null || characterController == null || movementController == null)
            {
                Debug.LogError("[KAVS Generator Lab] Player or movement component is missing.", this);
                enabled = false;
                return;
            }

            TerrainNoise shape = gameplayTerrain != null && gameplayTerrain.shape != null
                ? gameplayTerrain.shape
                : new TerrainNoise();
            worldSeed = gameplayTerrain != null ? gameplayTerrain.seed : 1337;
            noiseParams = shape.ToParams(worldSeed);
            CalculateGameplayHeightRange(shape);

            CreateTerrainMaterial();
            FreezePlayer();
            StartCoroutine(CreateWorld());
        }

        private void CalculateGameplayHeightRange(TerrainNoise shape)
        {
            float oceanDepth = Mathf.Max(2f, shape.oceanDepth);
            float landLow = Mathf.Min(shape.plainsHeight * 0.3f, shape.plainsHeight * 1.15f);
            float landHigh = Mathf.Max(shape.plainsHeight * 0.3f, shape.plainsHeight * 1.15f);
            float baseMin = Mathf.Min(-oceanDepth, landLow);
            float baseMax = Mathf.Max(-1.2f, landHigh);
            float roll = Mathf.Max(Mathf.Abs(shape.plainsRoll), Mathf.Abs(shape.hillHeight));
            float mountainMin = Mathf.Min(0f, shape.mountainHeight);
            float mountainMax = Mathf.Max(0f, shape.mountainHeight);
            float bump = Mathf.Abs(shape.bumpHeight);
            float terraceDrop = Mathf.Max(0f, shape.terraceStep) * Mathf.Clamp01(shape.terraceStrength);

            // Same shared vertical normalization as InfiniteTerrain.SetupUnityTerrain.
            terrainMinHeight = baseMin - roll + mountainMin - bump - terraceDrop - 1f;
            float terrainMaxHeight = baseMax + roll + mountainMax + bump + 1f;
            terrainHeightRange = Mathf.Max(1f, terrainMaxHeight - terrainMinHeight);
        }

        private void FreezePlayer()
        {
            if (movementController != null) movementController.enabled = false;
            if (characterController != null) characterController.enabled = false;
        }

        private void UnfreezePlayer()
        {
            if (characterController != null) characterController.enabled = true;
            if (movementController != null)
            {
                movementController.enabled = true;
                movementController.ResetAfterTeleport();
            }
            if (playerInputs != null) playerInputs.SetUiFocus(false);
        }

        // Iterator intentionally has no try/catch around yield statements (C# iterator restriction).
        private IEnumerator CreateWorld()
        {
            CreateTerrainSurface();
            yield return BuildGameplayHeightmap();
            yield return BuildMaterialAlphamap();

            ApplyTerrainData();
            CreateBoardMarkers();
            PlacePlayerAtStart();
            BuildInterface();

            worldReady = true;
            SetPanelVisible(true);
            statusLabel.text = $"ГОТОВО · 1 TERRAIN · 3 ПЛОЩАДКИ · 54 ОБРАЗЦА · SEED {worldSeed}";
            Debug.Log($"[KAVS Generator Lab] Ready: one Terrain, three 64 m boards, 54 material samples, gameplay seed {worldSeed}.", this);
        }

        private void CreateTerrainMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null) shader = Shader.Find("Nature/Terrain/Standard");
            if (shader == null)
            {
                Debug.LogError("[KAVS Generator Lab] Unity Terrain shader was not found.", this);
                return;
            }
            terrainMaterial = new Material(shader) { name = "KAVS Generator Lab Terrain" };
        }

        private void CreateTerrainSurface()
        {
            terrainData = new TerrainData
            {
                heightmapResolution = HeightResolution,
                alphamapResolution = AlphaResolution,
                baseMapResolution = 256,
                size = new Vector3(TerrainSize, terrainHeightRange, TerrainSize)
            };

            runtimeLayers = new TerrainLayer[LayerCount];
            for (int i = 0; i < TextureCount; i++)
            {
                KAVSGeneratorLabCatalog.TextureEntry entry = catalog.entries[i];
                runtimeLayers[i] = CreateLayer($"KAVS Lab · Texture {i + 1:00}", entry);
                runtimeLayers[i + TextureCount] = CreateLayer($"KAVS Lab · Texture {i + 1:00} · Scale Variant", entry);
            }

            ApplyLayerSettings();
            terrainData.terrainLayers = runtimeLayers;

            terrainObject = Terrain.CreateTerrainGameObject(terrainData);
            terrainObject.name = "ЕДИНАЯ ПОВЕРХНОСТЬ ЛАБОРАТОРИИ · 1 TERRAIN";
            terrainObject.transform.SetParent(transform, false);
            terrainObject.transform.localPosition = new Vector3(-TerrainSize * 0.5f, terrainMinHeight, -TerrainSize * 0.5f);
            terrainObject.transform.localRotation = Quaternion.identity;
            terrainObject.transform.localScale = Vector3.one;

            generatedTerrain = terrainObject.GetComponent<Terrain>();
            if (generatedTerrain == null)
                throw new InvalidOperationException("Terrain.CreateTerrainGameObject returned no Terrain component.");

            generatedTerrain.heightmapPixelError = 12f;
            generatedTerrain.basemapDistance = TerrainSize * 2f;
            generatedTerrain.drawInstanced = true;
            generatedTerrain.drawTreesAndFoliage = false;
            if (terrainMaterial != null) generatedTerrain.materialTemplate = terrainMaterial;
        }

        private static TerrainLayer CreateLayer(string layerName, KAVSGeneratorLabCatalog.TextureEntry entry)
        {
            return new TerrainLayer
            {
                name = layerName,
                diffuseTexture = entry.albedo,
                normalMapTexture = entry.normal,
                normalScale = 0.65f,
                tileSize = Vector2.one * 8f,
                tileOffset = Vector2.zero,
                metallic = 0f,
                smoothness = 0f
            };
        }

        private IEnumerator BuildGameplayHeightmap()
        {
            var heights = new float[HeightResolution, HeightResolution];
            float origin = -TerrainSize * 0.5f;
            float step = TerrainSize / (HeightResolution - 1);

            for (int z = 0; z < HeightResolution; z++)
            {
                float worldZ = origin + z * step;
                for (int x = 0; x < HeightResolution; x++)
                {
                    float worldX = origin + x * step;
                    float height = WorldField.Height(worldX, worldZ, noiseParams);
                    heights[z, x] = Mathf.Clamp01((height - terrainMinHeight) / terrainHeightRange);
                }
                if ((z & 7) == 7) yield return null;
            }

            terrainData.SetHeights(0, 0, heights);
        }

        private IEnumerator BuildMaterialAlphamap()
        {
            var alphamaps = new float[AlphaResolution, AlphaResolution, LayerCount];
            float origin = -TerrainSize * 0.5f;
            float step = TerrainSize / (AlphaResolution - 1);

            for (int z = 0; z < AlphaResolution; z++)
            {
                float worldZ = origin + z * step;
                for (int x = 0; x < AlphaResolution; x++)
                {
                    float worldX = origin + x * step;
                    alphamaps[z, x, 0] = 1f;

                    if (!TryGetSample(worldX, worldZ, out int boardIndex, out int sampleIndex,
                            out float localX, out float localZ))
                        continue;

                    alphamaps[z, x, 0] = 0f;

                    switch ((BoardMode)boardIndex)
                    {
                        case BoardMode.Singles:
                            alphamaps[z, x, sampleIndex] = 1f;
                            break;
                        case BoardMode.SelfNoise:
                        {
                            float blend = GetNoiseBlend(localX, localZ);
                            alphamaps[z, x, sampleIndex] = 1f - blend;
                            alphamaps[z, x, sampleIndex + TextureCount] = blend;
                            break;
                        }
                        case BoardMode.TexturePairs:
                        {
                            int nextTexture = (sampleIndex + 1) % TextureCount;
                            float blend = GetNoiseBlend(localX, localZ);
                            alphamaps[z, x, sampleIndex] = 1f - blend;
                            alphamaps[z, x, nextTexture] = blend;
                            break;
                        }
                    }
                }
                if ((z & 7) == 7) yield return null;
            }

            terrainData.SetAlphamaps(0, 0, alphamaps);
        }

        private static bool TryGetSample(
            float worldX, float worldZ,
            out int boardIndex, out int sampleIndex,
            out float localX, out float localZ)
        {
            for (int board = 0; board < BoardCount; board++)
            {
                float boardLeft = BoardCentersX[board] - BoardSize * 0.5f + GridLeftOffset;
                float x = worldX - boardLeft;
                float z = worldZ - GridBottom;

                if (x < 0f || x >= GridWidth || z < 0f || z >= GridHeight)
                    continue;

                int column = Mathf.FloorToInt(x / SamplePitch);
                int row = Mathf.FloorToInt(z / SamplePitch);
                if (column < 0 || column >= Columns || row < 0 || row >= Rows)
                    continue;

                float inCellX = x - column * SamplePitch;
                float inCellZ = z - row * SamplePitch;
                if (inCellX >= SampleSize || inCellZ >= SampleSize)
                    continue;

                int index = row * Columns + column;
                if (index >= TextureCount)
                    continue;

                boardIndex = board;
                sampleIndex = index;
                localX = inCellX;
                localZ = inCellZ;
                return true;
            }

            boardIndex = -1;
            sampleIndex = -1;
            localX = 0f;
            localZ = 0f;
            return false;
        }

        private float GetNoiseBlend(float localX, float localZ)
        {
            float seedX = noiseParams.offset.x * 0.01f;
            float seedZ = noiseParams.offset.y * 0.01f;
            float value = Mathf.PerlinNoise(
                (localX + seedX) / Mathf.Max(0.1f, noiseScale),
                (localZ + seedZ) / Mathf.Max(0.1f, noiseScale));

            float lower = Mathf.Clamp01(blendThreshold - blendSoftness);
            float upper = Mathf.Clamp01(blendThreshold + blendSoftness);
            if (upper - lower < 0.001f)
                return value >= blendThreshold ? 1f : 0f;

            float t = Mathf.Clamp01((value - lower) / (upper - lower));
            return t * t * (3f - 2f * t);
        }

        private void ApplyLayerSettings()
        {
            if (runtimeLayers == null) return;

            Vector2 baseOffset = new Vector2(textureOffsetU, textureOffsetV);
            for (int i = 0; i < TextureCount; i++)
            {
                TerrainLayer baseLayer = runtimeLayers[i];
                TerrainLayer variantLayer = runtimeLayers[i + TextureCount];

                baseLayer.tileSize = Vector2.one * textureScale;
                baseLayer.tileOffset = baseOffset;
                variantLayer.tileSize = Vector2.one * (textureScale * 1.75f);
                variantLayer.tileOffset = baseOffset + new Vector2(textureScale * 0.37f, textureScale * 0.61f);
            }

            if (terrainData != null) terrainData.terrainLayers = runtimeLayers;
        }

        private void ApplyMaterialSettings()
        {
            textureScale = Mathf.Clamp(textureScaleSlider.value, 2f, 32f);
            textureOffsetU = Mathf.Clamp(offsetUSlider.value, -16f, 16f);
            textureOffsetV = Mathf.Clamp(offsetVSlider.value, -16f, 16f);
            noiseScale = Mathf.Clamp(noiseScaleSlider.value, 2f, 24f);
            blendThreshold = Mathf.Clamp(blendThresholdSlider.value, 0.2f, 0.8f);
            blendSoftness = Mathf.Clamp(blendSoftnessSlider.value, 0.03f, 0.45f);

            ApplyLayerSettings();
            if (applyRoutine != null) StopCoroutine(applyRoutine);
            applyRoutine = StartCoroutine(ApplyMaterialSettingsRoutine());
        }

        private IEnumerator ApplyMaterialSettingsRoutine()
        {
            if (statusLabel != null) statusLabel.text = "ОБНОВЛЕНИЕ СМЕШИВАНИЯ ТЕКСТУР…";
            yield return BuildMaterialAlphamap();
            if (generatedTerrain != null) generatedTerrain.Flush();
            if (statusLabel != null) statusLabel.text = "НАСТРОЙКИ ПРИМЕНЕНЫ · РЕЛЬЕФ НЕ ПЕРЕСТРАИВАЛСЯ";
            applyRoutine = null;
        }

        private void ApplyTerrainData()
        {
            if (generatedTerrain != null)
            {
                generatedTerrain.Flush();
                generatedTerrain.enabled = true;
            }
            Physics.SyncTransforms();
        }

        private void CreateBoardMarkers()
        {
            for (int board = 0; board < BoardCount; board++)
            {
                CreateBoardHeader(board);
                float boardLeft = BoardCentersX[board] - BoardSize * 0.5f + GridLeftOffset;

                for (int sample = 0; sample < TextureCount; sample++)
                {
                    int column = sample % Columns;
                    int row = sample / Columns;
                    CreateSampleMarker(board, sample,
                        boardLeft + column * SamplePitch,
                        GridBottom + row * SamplePitch);
                }
            }
        }

        private void CreateBoardHeader(int board)
        {
            float x = BoardCentersX[board];
            float z = -BoardSize * 0.5f + 1.5f;
            float y = WorldField.Height(x, z, noiseParams);

            GameObject plaque = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plaque.name = $"Заголовок площадки {board + 1:00}";
            plaque.transform.SetParent(transform, true);
            plaque.transform.SetPositionAndRotation(new Vector3(x, y + 1.6f, z), Quaternion.identity);
            plaque.transform.localScale = new Vector3(12f, 1.2f, 0.16f);
            RemoveCollider(plaque);

            GameObject textObject = new GameObject($"Название площадки {board + 1:00}");
            textObject.transform.SetParent(transform, true);
            textObject.transform.SetPositionAndRotation(
                new Vector3(x, y + 1.62f, z - 0.095f), Quaternion.Euler(0f, 180f, 0f));

            TextMesh text = textObject.AddComponent<TextMesh>();
            ConfigureWorldText(text);
            text.fontSize = 34;
            text.characterSize = 0.045f;
            text.text = BoardTitles[board];
            runtimeMarkers.Add(plaque);
            runtimeMarkers.Add(textObject);
        }

        private void CreateSampleMarker(int board, int sample, float sampleX, float sampleZ)
        {
            float centerX = sampleX + SampleSize * 0.5f;
            float markerZ = sampleZ + 0.8f;
            float height = WorldField.Height(centerX, markerZ, noiseParams);

            GameObject plaque = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plaque.name = $"Образец {board + 1:00}-{sample + 1:00}";
            plaque.transform.SetParent(transform, true);
            plaque.transform.SetPositionAndRotation(new Vector3(centerX, height + 0.48f, markerZ), Quaternion.identity);
            plaque.transform.localScale = new Vector3(2.5f, 0.72f, 0.12f);
            RemoveCollider(plaque);

            GameObject textObject = new GameObject($"Номер образца {board + 1:00}-{sample + 1:00}");
            textObject.transform.SetParent(transform, true);
            textObject.transform.SetPositionAndRotation(
                new Vector3(centerX, height + 0.5f, markerZ - 0.07f), Quaternion.Euler(0f, 180f, 0f));

            TextMesh text = textObject.AddComponent<TextMesh>();
            ConfigureWorldText(text);
            text.fontSize = 20;
            text.characterSize = 0.035f;
            text.text = GetSampleMarkerText(board, sample);
            runtimeMarkers.Add(plaque);
            runtimeMarkers.Add(textObject);
        }

        private static string GetSampleMarkerText(int board, int sample)
        {
            int first = sample + 1;
            int second = (sample + 1) % TextureCount + 1;
            switch ((BoardMode)board)
            {
                case BoardMode.Singles: return $"{first:00} · ТЕКСТУРА {first:00}";
                case BoardMode.SelfNoise: return $"{first:00} · {first:00} + ШУМ";
                default: return $"{first:00} + {second:00} · ШУМ";
            }
        }

        private void ConfigureWorldText(TextMesh text)
        {
            if (!signFontLoaded)
            {
                signFontLoaded = true;
                try { signFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[KAVS Generator Lab] LegacyRuntime font unavailable: " + exception.Message, this);
                }
            }

            if (signFont != null) text.font = signFont;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(0.93f, 0.95f, 0.87f, 1f);
            text.fontStyle = FontStyle.Bold;
        }

        private static void RemoveCollider(GameObject target)
        {
            Collider collider = target.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
        }

        private void PlacePlayerAtStart()
        {
            const float spawnX = 0f;
            const float spawnZ = -42f;
            float spawnY = WorldField.Height(spawnX, spawnZ, noiseParams) + 1.1f;
            if (characterController != null) characterController.enabled = false;

            player.SetPositionAndRotation(
                transform.TransformPoint(new Vector3(spawnX, spawnY, spawnZ)),
                transform.rotation);
            Physics.SyncTransforms();
            UnfreezePlayer();
        }

        private void BuildInterface()
        {
            EnsureUiEventSystem();

            GameObject uiObject = new GameObject("KAVS Generator Lab UI");
            uiDocument = uiObject.AddComponent<UIDocument>();
            runtimePanelSettings = KavsMenu.CreateRuntimePanelSettings(950f);
            uiDocument.panelSettings = runtimePanelSettings;
            uiDocument.sortingOrder = 950;

            VisualElement root = uiDocument.rootVisualElement;
            root.Clear();
            StyleSheet style = Resources.Load<StyleSheet>(StyleResource);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("lab-root");

            hotkeyHint = new Label("TAB — СКРЫТЬ ПАНЕЛЬ · F2 — СВОБОДНАЯ КАМЕРА");
            hotkeyHint.AddToClassList("lab-hotkey-hint");
            root.Add(hotkeyHint);

            uiPanel = new VisualElement();
            uiPanel.AddToClassList("lab-panel");
            root.Add(uiPanel);

            var header = new VisualElement();
            header.AddToClassList("lab-header");
            uiPanel.Add(header);

            var title = new Label("ЛАБОРАТОРИЯ ТЕКСТУР KAVS");
            title.AddToClassList("lab-title");
            header.Add(title);

            var subtitle = new Label("1 TERRAIN · 3 ПЛОЩАДКИ 64×64 М · 18 ОБРАЗЦОВ НА КАЖДОЙ");
            subtitle.AddToClassList("lab-subtitle");
            header.Add(subtitle);

            var tabs = new VisualElement();
            tabs.AddToClassList("lab-tabs");
            uiPanel.Add(tabs);
            AddBoardButton(tabs, "18 ОДИНОЧНЫХ", BoardMode.Singles);
            AddBoardButton(tabs, "18 + ШУМ", BoardMode.SelfNoise);
            AddBoardButton(tabs, "18 ПАР", BoardMode.TexturePairs);

            var body = new ScrollView(ScrollViewMode.Vertical);
            body.AddToClassList("lab-content-scroll");
            uiPanel.Add(body);

            var sampleHeader = new Label("ВЫБОР ОБРАЗЦА · 4×4 + 2");
            sampleHeader.AddToClassList("lab-section-title");
            body.Add(sampleHeader);

            var sampleGrid = new VisualElement();
            sampleGrid.AddToClassList("lab-sample-grid");
            body.Add(sampleGrid);

            for (int row = 0; row < Rows; row++)
            {
                var gridRow = new VisualElement();
                gridRow.AddToClassList("lab-grid-row");
                sampleGrid.Add(gridRow);

                for (int column = 0; column < Columns; column++)
                {
                    int sample = row * Columns + column;
                    if (sample >= TextureCount) continue;

                    int captured = sample;
                    var button = new Button(() => SelectSample(captured)) { text = sample.ToString("D2") };
                    button.AddToClassList("lab-grid-cell");
                    gridRow.Add(button);
                    sampleButtons.Add(button);
                }
            }

            selectedTitleLabel = new Label("ОБРАЗЕЦ 01");
            selectedTitleLabel.AddToClassList("lab-selected-title");
            body.Add(selectedTitleLabel);

            selectedDetailLabel = new Label("Загрузка…");
            selectedDetailLabel.AddToClassList("lab-selected-detail");
            body.Add(selectedDetailLabel);

            var approach = new Button(ApproachSelectedSample) { text = "ПОДОЙТИ К ОБРАЗЦУ" };
            approach.AddToClassList("lab-action-button");
            body.Add(approach);

            var controlsHeader = new Label("НАСТРОЙКИ МАТЕРИАЛА");
            controlsHeader.AddToClassList("lab-section-title");
            body.Add(controlsHeader);

            textureScaleSlider = AddSlider(body, "Размер повторения текстуры · м", 2f, 32f, textureScale);
            offsetUSlider = AddSlider(body, "Смещение U · м", -16f, 16f, textureOffsetU);
            offsetVSlider = AddSlider(body, "Смещение V · м", -16f, 16f, textureOffsetV);
            noiseScaleSlider = AddSlider(body, "Размер пятен шума · м", 2f, 24f, noiseScale);
            blendThresholdSlider = AddSlider(body, "Порог смешивания", 0.2f, 0.8f, blendThreshold);
            blendSoftnessSlider = AddSlider(body, "Мягкость границы", 0.03f, 0.45f, blendSoftness);

            var apply = new Button(ApplyMaterialSettings) { text = "ПРИМЕНИТЬ НАСТРОЙКИ МАТЕРИАЛА" };
            apply.AddToClassList("lab-apply-button");
            body.Add(apply);

            var note = new Label("Рельеф всегда берётся из WorldField игры. Здесь меняются только повторение, смещение и смешивание текстур.");
            note.AddToClassList("lab-note");
            body.Add(note);

            statusLabel = new Label("ГОТОВО");
            statusLabel.AddToClassList("lab-status");
            uiPanel.Add(statusLabel);

            var footer = new VisualElement();
            footer.AddToClassList("lab-footer");
            uiPanel.Add(footer);

            var flight = new Button(() => SetFreeFlight(!freeFlight)) { text = "КАМЕРА · F2" };
            flight.AddToClassList("lab-footer-button");
            footer.Add(flight);

            var hide = new Button(() => SetPanelVisible(false)) { text = "СКРЫТЬ · TAB" };
            hide.AddToClassList("lab-footer-button");
            footer.Add(hide);

            var exit = new Button(ExitToMenu) { text = "В МЕНЮ" };
            exit.AddToClassList("lab-exit-button");
            footer.Add(exit);

            RefreshBoardButtons();
            RefreshSampleButtons();
            RefreshSelectedInfo();
            RefreshHotkeyHint();
        }

        private void EnsureUiEventSystem()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) eventSystem = FindAnyObjectByType<EventSystem>();

            if (eventSystem == null)
            {
                eventSystemObject = new GameObject("KAVS Generator Lab EventSystem");
                eventSystem = eventSystemObject.AddComponent<EventSystem>();
            }

#if ENABLE_INPUT_SYSTEM
            InputSystemUIInputModule module = eventSystem.GetComponent<InputSystemUIInputModule>();
            if (module == null)
            {
                BaseInputModule legacy = eventSystem.GetComponent<BaseInputModule>();
                if (legacy != null) legacy.enabled = false;
                eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            }
#else
            if (eventSystem.GetComponent<StandaloneInputModule>() == null)
                eventSystem.gameObject.AddComponent<StandaloneInputModule>();
#endif
        }

        private void AddBoardButton(VisualElement parent, string label, BoardMode board)
        {
            var button = new Button(() => SelectBoard(board)) { text = label };
            button.AddToClassList("lab-tab");
            parent.Add(button);
            boardButtons.Add(button);
        }

        private Slider AddSlider(VisualElement parent, string label, float min, float max, float value)
        {
            var slider = new Slider(label, min, max) { value = value };
            slider.AddToClassList("lab-slider");
            parent.Add(slider);
            return slider;
        }

        private void SelectBoard(BoardMode board)
        {
            activeBoard = board;
            RefreshBoardButtons();
            RefreshSelectedInfo();
        }

        private void SelectSample(int sample)
        {
            selectedSample = Mathf.Clamp(sample, 0, TextureCount - 1);
            RefreshSampleButtons();
            RefreshSelectedInfo();
        }

        private void RefreshBoardButtons()
        {
            for (int i = 0; i < boardButtons.Count; i++)
                boardButtons[i].EnableInClassList("active", i == (int)activeBoard);
        }

        private void RefreshSampleButtons()
        {
            for (int i = 0; i < sampleButtons.Count; i++)
                sampleButtons[i].EnableInClassList("selected", i == selectedSample);
        }

        private void RefreshSelectedInfo()
        {
            if (selectedTitleLabel == null || selectedDetailLabel == null) return;
            selectedTitleLabel.text = $"ОБРАЗЕЦ {selectedSample + 1:00}";

            switch (activeBoard)
            {
                case BoardMode.Singles:
                    selectedDetailLabel.text =
                        $"ОДИНОЧНАЯ ТЕКСТУРА {selectedSample + 1:00}\nОдин материал, без смешивания. Проверяй повторение и смещение U/V.";
                    break;
                case BoardMode.SelfNoise:
                    selectedDetailLabel.text =
                        $"ТЕКСТУРА {selectedSample + 1:00} · ВАРИАЦИЯ ПО ШУМУ\nОдна текстура в двух масштабах и со сдвигом. Шум распределяет эти варианты по поверхности.";
                    break;
                default:
                    int next = (selectedSample + 1) % TextureCount;
                    selectedDetailLabel.text =
                        $"ТЕКСТУРЫ {selectedSample + 1:00} + {next + 1:00}\nДва разных материала смешиваются по шумовой маске. Пара меняется на каждом образце.";
                    break;
            }
        }

        private void ApproachSelectedSample()
        {
            if (player == null || generatedTerrain == null) return;

            float boardLeft = BoardCentersX[(int)activeBoard] - BoardSize * 0.5f + GridLeftOffset;
            int column = selectedSample % Columns;
            int row = selectedSample / Columns;
            float sampleX = boardLeft + column * SamplePitch;
            float sampleZ = GridBottom + row * SamplePitch;

            Vector3 world = transform.TransformPoint(new Vector3(sampleX + SampleSize * 0.5f, 0f, sampleZ - 2.2f));
            world.y = generatedTerrain.SampleHeight(world) + 1.1f;

            if (characterController != null) characterController.enabled = false;
            player.SetPositionAndRotation(world, transform.rotation);
            Physics.SyncTransforms();
            if (characterController != null) characterController.enabled = true;
            if (movementController != null) movementController.ResetAfterTeleport();
            SetPanelVisible(false);
        }

        private void SetPanelVisible(bool visible)
        {
            panelVisible = visible;
            if (uiPanel != null)
                uiPanel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

            if (playerInputs != null) playerInputs.SetUiFocus(visible);
            else
            {
                UnityEngine.Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
                UnityEngine.Cursor.visible = visible;
            }
            RefreshHotkeyHint();
        }

        private void RefreshHotkeyHint()
        {
            if (hotkeyHint == null) return;
            hotkeyHint.text = freeFlight
                ? "F2 — ВЕРНУТЬ ИГРОКА · WASD — ДВИЖЕНИЕ · Q/E — ВЫСОТА · SHIFT — УСКОРЕНИЕ · ПКМ — ОБЗОР"
                : panelVisible
                    ? "TAB — СКРЫТЬ ПАНЕЛЬ · F2 — СВОБОДНАЯ КАМЕРА"
                    : "TAB — ОТКРЫТЬ ЛАБОРАТОРИЮ · F2 — СВОБОДНАЯ КАМЕРА";
        }

        private void Update()
        {
            if (!worldReady) return;
            if (WasFlightTogglePressed()) SetFreeFlight(!freeFlight);
            if (!freeFlight && WasPanelTogglePressed()) SetPanelVisible(!panelVisible);
        }

        private bool WasPanelTogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && (keyboard.tabKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        private bool WasFlightTogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.f2Key.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.F2);
#endif
        }

        private void SetFreeFlight(bool enabled)
        {
            if (freeFlight == enabled) return;

            if (enabled)
            {
                freeFlightCamera = Camera.main;
                if (freeFlightCamera == null)
                {
                    Debug.LogWarning("[KAVS Generator Lab] Main Camera was not found; free flight was not enabled.", this);
                    return;
                }

                freeFlightCameraBrain = FindCameraBehaviour(freeFlightCamera.gameObject, "CinemachineBrain");
                cameraBrainWasEnabled = freeFlightCameraBrain != null && freeFlightCameraBrain.enabled;
                if (freeFlightCameraBrain != null) freeFlightCameraBrain.enabled = false;

                movementControllerWasEnabled = movementController != null && movementController.enabled;
                if (movementController != null) movementController.enabled = false;

                freeFlightController = freeFlightCamera.GetComponent<FlyCamera>();
                flyCameraAddedByLab = freeFlightController == null;
                if (flyCameraAddedByLab) freeFlightController = freeFlightCamera.gameObject.AddComponent<FlyCamera>();

                flyCameraWasEnabled = freeFlightController.enabled;
                previousFlyCameraSpeed = freeFlightController.speed;
                previousFlyCameraFastMultiplier = freeFlightController.fastMultiplier;
                freeFlightController.speed = 30f;
                freeFlightController.fastMultiplier = 4f;
                freeFlightController.enabled = true;

                panelVisibleBeforeFlight = panelVisible;
                panelVisible = false;
                if (uiPanel != null) uiPanel.style.display = DisplayStyle.None;
                if (playerInputs != null) playerInputs.SetUiFocus(true);
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
                freeFlight = true;
                RefreshHotkeyHint();
                if (statusLabel != null) statusLabel.text = "СВОБОДНАЯ КАМЕРА · WASD · Q/E · SHIFT · ПКМ";
                return;
            }

            if (freeFlightController != null)
            {
                if (flyCameraAddedByLab)
                {
                    freeFlightController.enabled = false;
                    DestroyRuntimeObject(freeFlightController);
                }
                else
                {
                    freeFlightController.speed = previousFlyCameraSpeed;
                    freeFlightController.fastMultiplier = previousFlyCameraFastMultiplier;
                    freeFlightController.enabled = flyCameraWasEnabled;
                }
            }

            if (freeFlightCameraBrain != null) freeFlightCameraBrain.enabled = cameraBrainWasEnabled;
            if (movementController != null)
            {
                movementController.enabled = movementControllerWasEnabled;
                if (movementController.enabled) movementController.ResetAfterTeleport();
            }

            freeFlight = false;
            panelVisible = panelVisibleBeforeFlight;
            if (uiPanel != null) uiPanel.style.display = panelVisible ? DisplayStyle.Flex : DisplayStyle.None;
            if (playerInputs != null) playerInputs.SetUiFocus(panelVisible);
            else
            {
                UnityEngine.Cursor.lockState = panelVisible ? CursorLockMode.None : CursorLockMode.Locked;
                UnityEngine.Cursor.visible = panelVisible;
            }

            freeFlightController = null;
            freeFlightCameraBrain = null;
            freeFlightCamera = null;
            RefreshHotkeyHint();
        }

        private static Behaviour FindCameraBehaviour(GameObject owner, string typeName)
        {
            if (owner == null) return null;
            Behaviour[] behaviours = owner.GetComponents<Behaviour>();
            for (int i = 0; i < behaviours.Length; i++)
                if (behaviours[i] != null && behaviours[i].GetType().Name == typeName)
                    return behaviours[i];
            return null;
        }

        private void ExitToMenu()
        {
            SetPanelVisible(false);
            SceneManager.LoadScene(MainMenuPath, LoadSceneMode.Single);
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            if (freeFlight) SetFreeFlight(false);
            if (playerInputs != null) playerInputs.SetUiFocus(false);

            for (int i = 0; i < runtimeMarkers.Count; i++)
                DestroyRuntimeObject(runtimeMarkers[i]);
            runtimeMarkers.Clear();

            if (generatedTerrain != null) generatedTerrain.terrainData = null;
            DestroyRuntimeObject(terrainObject);
            terrainObject = null;

            DestroyRuntimeObject(terrainData);
            terrainData = null;

            if (runtimeLayers != null)
            {
                for (int i = 0; i < runtimeLayers.Length; i++)
                    DestroyRuntimeObject(runtimeLayers[i]);
                runtimeLayers = null;
            }

            DestroyRuntimeObject(terrainMaterial);
            terrainMaterial = null;
            if (uiDocument != null) DestroyRuntimeObject(uiDocument.gameObject);
            if (runtimePanelSettings != null) DestroyRuntimeObject(runtimePanelSettings);
            if (eventSystemObject != null) DestroyRuntimeObject(eventSystemObject);
        }

        private static void DestroyRuntimeObject(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
