#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Creates an isolated, editor-only scene for comparing imported grass albedo textures.
/// It does not touch the game's scenes, startup scene, terrain settings, or runtime code.
/// </summary>
internal sealed class KavsGrassMaterialGalleryWindow : EditorWindow
{
    private const string DefaultGrassFolder = "Assets/Game/Art/Terrain/Island/Grass";
    private const string ScenePath = "Assets/Game/Scenes/Tools/GrassMaterialGallery.unity";
    private const string GeneratedRoot = "Assets/Game/Art/Terrain/GrassPreview/Generated";
    private const string MaterialsFolder = GeneratedRoot + "/Materials";
    private const string PatchMeshPath = GeneratedRoot + "/GrassPreviewPatch.asset";

    private const float PatchSize = 6f;
    private const float TileSpacing = 7.8f;
    private const int PatchSubdivisions = 32;

    private static readonly string[] UtilityMapTokens =
    {
        "normal", "normals", "norm", "nrm", "normalmap",
        "ao", "ambientocclusion", "occlusion",
        "height", "heightmap", "displacement", "disp",
        "metal", "metallic", "metalness",
        "rough", "roughness", "smooth", "smoothness",
        "edge", "mask", "emission", "opacity", "alpha",
        "specular", "gloss", "glossiness", "orm",
        "curvature", "cavity", "thickness", "subsurface", "sss"
    };

    private readonly List<TextureEntry> entries = new List<TextureEntry>();
    private string sourceFolder = DefaultGrassFolder;
    private Vector2 scrollPosition;
    private float repeatsPerPatch = 2f;
    private bool scanCompleted;
    private string scanMessage;

    private sealed class TextureEntry
    {
        public string Path;
        public string DisplayName;
        public Texture2D Texture;
        public bool Include = true;
    }

    [MenuItem("KAVS/Инструменты/Каталог травяных материалов")]
    private static void OpenWindow()
    {
        KavsGrassMaterialGalleryWindow window =
            GetWindow<KavsGrassMaterialGalleryWindow>("Каталог травы");
        window.minSize = new Vector2(510f, 560f);
        window.Show();
    }

    private void OnEnable()
    {
        ScanTextures();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Каталог травяных материалов", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Инструмент создаёт отдельную сцену предпросмотра. Игрока, генератора мира и игровых компонентов в ней нет. " +
            "Все текстуры сравниваются на одинаковой геометрии и при одинаковом освещении.",
            MessageType.Info);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Папка с импортированным Grass.zip", EditorStyles.miniBoldLabel);

        EditorGUILayout.BeginHorizontal();
        sourceFolder = EditorGUILayout.TextField(sourceFolder);
        if (GUILayout.Button("Обзор…", GUILayout.Width(82f)))
            BrowseForFolder();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Сканировать текстуры"))
            ScanTextures();

        if (GUILayout.Button("Открыть готовую сцену", GUILayout.Width(170f)))
            OpenGalleryScene();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Повторение текстуры", EditorStyles.miniBoldLabel);
        repeatsPerPatch = EditorGUILayout.Slider(repeatsPerPatch, 1f, 8f);

        EditorGUILayout.Space(4f);
        int selectedCount = CountSelected();
        EditorGUILayout.LabelField(
            "Найдено: " + entries.Count + "    В сцену: " + selectedCount,
            EditorStyles.boldLabel);

        if (!string.IsNullOrEmpty(scanMessage))
            EditorGUILayout.HelpBox(scanMessage, scanCompleted ? MessageType.Info : MessageType.Warning);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Выбрать все"))
            SetAllIncluded(true);
        if (GUILayout.Button("Снять все"))
            SetAllIncluded(false);
        EditorGUILayout.EndHorizontal();

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        for (int i = 0; i < entries.Count; i++)
            DrawTextureEntry(entries[i], i);
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(6f);
        using (new EditorGUI.DisabledScope(selectedCount == 0))
        {
            if (GUILayout.Button("СОЗДАТЬ / ОБНОВИТЬ СЦЕНУ ПРЕДПРОСМОТРА", GUILayout.Height(38f)))
                CreateGalleryScene();
        }

        EditorGUILayout.HelpBox(
            "После создания смотри сцену в Scene View. Не нажимай Play: проект специально перенаправляет Play Mode в главное меню. " +
            "Номера на площадках нужны, чтобы потом сообщить мне, какие варианты оставить.",
            MessageType.None);
    }

    private void BrowseForFolder()
    {
        string selected = EditorUtility.OpenFolderPanel(
            "Папка с текстурами Grass",
            Application.dataPath,
            "");

        if (string.IsNullOrEmpty(selected))
            return;

        string assetsRoot = Path.GetFullPath(Application.dataPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        string fullSelected = Path.GetFullPath(selected);
        if (!fullSelected.StartsWith(assetsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            EditorUtility.DisplayDialog(
                "Каталог травы",
                "Выбери папку внутри Assets текущего Unity-проекта.",
                "OK");
            return;
        }

        sourceFolder = "Assets" + fullSelected.Substring(assetsRoot.Length).Replace('\\', '/');
        ScanTextures();
    }

    private void ScanTextures()
    {
        entries.Clear();
        scanCompleted = false;
        scanMessage = null;

        sourceFolder = (sourceFolder ?? string.Empty).Trim().Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(sourceFolder))
        {
            scanMessage = "Папка не найдена. Сначала распакуй Grass.zip внутрь Assets, затем укажи папку с текстурами.";
            Repaint();
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { sourceFolder });
        List<TextureEntry> candidates = new List<TextureEntry>();

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                continue;

            if (IsUtilityMap(path))
                continue;

            candidates.Add(new TextureEntry
            {
                Path = path,
                Texture = texture,
                DisplayName = BuildDisplayName(path)
            });
        }

        candidates.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));
        entries.AddRange(candidates);

        if (entries.Count == 0 && guids.Length > 0)
        {
            // Keep unusual naming schemes usable: expose all textures for manual filtering.
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null)
                    continue;

                entries.Add(new TextureEntry
                {
                    Path = path,
                    Texture = texture,
                    DisplayName = BuildDisplayName(path),
                    Include = false
                });
            }

            scanMessage = "Автоматический фильтр не распознал названия карт. Все найденные текстуры показаны выключенными — вручную отметь только Diffuse/Albedo.";
        }
        else
        {
            scanMessage = entries.Count == 0
                ? "В этой папке не найдено текстур. Проверь, что архив распакован и Unity закончил импорт."
                : "Отобраны изображения-кандидаты. Служебные карты Normal, AO, Height, Metallic и другие исключены по имени файла/папки.";
        }

        scanCompleted = entries.Count > 0;
        Repaint();
    }

    private static bool IsUtilityMap(string assetPath)
    {
        string normalized = assetPath.ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
        string[] tokens = normalized.Split(new[] { '/', '_', '.', ' ' }, StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i < tokens.Length; i++)
        {
            for (int j = 0; j < UtilityMapTokens.Length; j++)
            {
                if (tokens[i] == UtilityMapTokens[j])
                    return true;
            }
        }

        return false;
    }

    private static string BuildDisplayName(string assetPath)
    {
        string fileName = Path.GetFileNameWithoutExtension(assetPath);
        string normalized = fileName.ToLowerInvariant();

        if (normalized == "diffuse" || normalized == "albedo" ||
            normalized == "basecolor" || normalized == "base_color" ||
            normalized == "color" || normalized == "col")
        {
            string parent = Path.GetFileName(Path.GetDirectoryName(assetPath));
            if (!string.IsNullOrEmpty(parent))
                return parent;
        }

        return fileName.Replace('_', ' ').Replace('-', ' ');
    }

    private void DrawTextureEntry(TextureEntry entry, int index)
    {
        EditorGUILayout.BeginHorizontal("box", GUILayout.Height(58f));

        entry.Include = EditorGUILayout.Toggle(entry.Include, GUILayout.Width(18f));

        Rect previewRect = GUILayoutUtility.GetRect(72f, 48f, GUILayout.Width(72f), GUILayout.Height(48f));
        EditorGUI.DrawPreviewTexture(previewRect, entry.Texture, null, ScaleMode.ScaleToFit);

        EditorGUILayout.BeginVertical();
        EditorGUILayout.LabelField((index + 1).ToString("00") + " — " + entry.DisplayName, EditorStyles.boldLabel);
        EditorGUILayout.LabelField(entry.Path, EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();

        EditorGUILayout.EndHorizontal();
    }

    private void SetAllIncluded(bool value)
    {
        for (int i = 0; i < entries.Count; i++)
            entries[i].Include = value;
    }

    private int CountSelected()
    {
        int count = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Include && entries[i].Texture != null)
                count++;
        }

        return count;
    }

    private void CreateGalleryScene()
    {
        List<TextureEntry> selected = new List<TextureEntry>();
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Include && entries[i].Texture != null)
                selected.Add(entries[i]);
        }

        if (selected.Count == 0)
            return;

        if (!EditorUtility.DisplayDialog(
                "Каталог травяных материалов",
                "Будет создана отдельная сцена предпросмотра. Игровые сцены и настройки запуска не изменяются.",
                "Создать сцену",
                "Отмена"))
            return;

        try
        {
            EnsureFolder("Assets/Game/Scenes/Tools");
            EnsureFolder("Assets/Game/Art/Terrain/GrassPreview");
            EnsureFolder(GeneratedRoot);
            EnsureFolder(MaterialsFolder);

            DeletePreviousGeneratedAssets();

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null)
                litShader = Shader.Find("Standard");

            if (litShader == null)
                throw new InvalidOperationException("Не найден подходящий Lit shader.");

            Mesh patchMesh = BuildPatchMesh();
            AssetDatabase.CreateAsset(patchMesh, PatchMeshPath);

            Material frameMaterial = CreateSolidMaterial(
                litShader, "Preview_Frame", new Color(0.075f, 0.09f, 0.075f));
            Material plateMaterial = CreateSolidMaterial(
                litShader, "Preview_LabelPlate", new Color(0.045f, 0.055f, 0.05f));

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "GrassMaterialGallery";

            GameObject root = new GameObject("KAVS — Grass Material Gallery");
            GameObject tilesRoot = new GameObject("Материалы — сравнение");
            tilesRoot.transform.SetParent(root.transform, false);

            int columns = Mathf.Min(4, selected.Count);
            int rows = Mathf.CeilToInt(selected.Count / (float)columns);
            Font labelFont = LoadBuiltinFont();

            Vector3 labelFacing = new Vector3(0f, 0.55f, -0.84f).normalized;

            for (int i = 0; i < selected.Count; i++)
            {
                TextureEntry entry = selected[i];
                int column = i % columns;
                int row = i / columns;

                float x = (column - (columns - 1) * 0.5f) * TileSpacing;
                float z = ((rows - 1) * 0.5f - row) * TileSpacing;
                Vector3 tilePosition = new Vector3(x, 0f, z);

                GameObject tileRoot = new GameObject((i + 1).ToString("00") + " — " + entry.DisplayName);
                tileRoot.transform.SetParent(tilesRoot.transform, false);
                tileRoot.transform.position = tilePosition;

                Material grassMaterial = CreateTextureMaterial(
                    litShader,
                    i + 1,
                    entry.DisplayName,
                    entry.Texture,
                    repeatsPerPatch);

                CreateTileBase(tileRoot.transform, frameMaterial);
                CreateSurface(tileRoot.transform, patchMesh, grassMaterial);
                CreateLabel(tileRoot.transform, i + 1, entry.DisplayName, labelFacing, labelFont, plateMaterial);
            }

            CreateLightingAndCamera(root.transform, columns, rows);
            ConfigurePreviewLighting();

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView != null)
            {
                float viewSize = Mathf.Max(columns, rows) * TileSpacing * 0.82f;
                sceneView.LookAt(
                    new Vector3(0f, 0.15f, 0f),
                    Quaternion.Euler(48f, 0f, 0f),
                    viewSize,
                    true);
                sceneView.Repaint();
            }

            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath));
            Debug.Log("[KAVS Grass Gallery] Создана сцена: " + ScenePath +
                      ". Площадок: " + selected.Count + ". Текстуры: " +
                      string.Join(", ", selected.ConvertAll(item => item.DisplayName).ToArray()));

            EditorUtility.DisplayDialog(
                "Каталог создан",
                "Готово. В сцене " + selected.Count +
                " площадок. Смотри их в Scene View; игровые сцены не затронуты.",
                "OK");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog(
                "Не удалось создать каталог",
                "Подробности находятся в Console. Исходные игровые сцены и настройки запуска инструмент не меняет.",
                "OK");
        }
    }

    private static void DeletePreviousGeneratedAssets()
    {
        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
        for (int i = 0; i < materialGuids.Length; i++)
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(materialGuids[i]));

        if (AssetDatabase.LoadAssetAtPath<Mesh>(PatchMeshPath) != null)
            AssetDatabase.DeleteAsset(PatchMeshPath);
    }

    private static Material CreateSolidMaterial(Shader shader, string assetName, Color color)
    {
        Material material = new Material(shader);
        material.name = assetName;
        ApplyLitDefaults(material, color);
        AssetDatabase.CreateAsset(material, MaterialsFolder + "/" + assetName + ".mat");
        return material;
    }

    private static Material CreateTextureMaterial(
        Shader shader,
        int index,
        string displayName,
        Texture2D texture,
        float repeats)
    {
        string safeName = MakeSafeFileName(displayName);
        string assetName = "Grass_" + index.ToString("00") + "_" + safeName;

        Material material = new Material(shader);
        material.name = assetName;
        ApplyLitDefaults(material, Color.white);

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", Vector2.one * repeats);
        }

        if (material.HasProperty("_MainTex"))
        {
            material.SetTexture("_MainTex", texture);
            material.SetTextureScale("_MainTex", Vector2.one * repeats);
        }

        AssetDatabase.CreateAsset(material, MaterialsFolder + "/" + assetName + ".mat");
        return material;
    }

    private static void ApplyLitDefaults(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.12f);
        if (material.HasProperty("_Metallic"))
            material.SetFloat("_Metallic", 0f);
        material.enableInstancing = true;
    }

    private static string MakeSafeFileName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string result = value ?? "Grass";
        for (int i = 0; i < invalid.Length; i++)
            result = result.Replace(invalid[i], '_');

        result = result.Replace('/', '_').Replace('\\', '_').Trim();
        return string.IsNullOrEmpty(result) ? "Grass" : result;
    }

    private static Mesh BuildPatchMesh()
    {
        int side = PatchSubdivisions + 1;
        Vector3[] vertices = new Vector3[side * side];
        Vector2[] uvs = new Vector2[side * side];
        int[] triangles = new int[PatchSubdivisions * PatchSubdivisions * 6];

        for (int z = 0; z < side; z++)
        {
            for (int x = 0; x < side; x++)
            {
                float u = x / (float)PatchSubdivisions;
                float v = z / (float)PatchSubdivisions;
                float centeredX = (u - 0.5f) * 2f;
                float centeredZ = (v - 0.5f) * 2f;

                float broadShape =
                    Mathf.Sin(centeredX * 2.4f) * Mathf.Cos(centeredZ * 2.0f) * 0.055f;
                float smallShape =
                    (Mathf.PerlinNoise(u * 3.2f + 1.7f, v * 3.2f + 4.1f) - 0.5f) * 0.045f;

                int index = z * side + x;
                vertices[index] = new Vector3(
                    (u - 0.5f) * PatchSize,
                    0.07f + broadShape + smallShape,
                    (v - 0.5f) * PatchSize);
                uvs[index] = new Vector2(u, v);
            }
        }

        int triangleIndex = 0;
        for (int z = 0; z < PatchSubdivisions; z++)
        {
            for (int x = 0; x < PatchSubdivisions; x++)
            {
                int a = z * side + x;
                int b = a + 1;
                int c = a + side;
                int d = c + 1;

                triangles[triangleIndex++] = a;
                triangles[triangleIndex++] = c;
                triangles[triangleIndex++] = b;

                triangles[triangleIndex++] = b;
                triangles[triangleIndex++] = c;
                triangles[triangleIndex++] = d;
            }
        }

        Mesh mesh = new Mesh
        {
            name = "GrassPreviewPatch",
            vertices = vertices,
            uv = uvs,
            triangles = triangles
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void CreateTileBase(Transform parent, Material material)
    {
        GameObject baseObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        baseObject.name = "Основание площадки";
        Collider collider = baseObject.GetComponent<Collider>();
        if (collider != null)
            DestroyImmediate(collider);

        baseObject.transform.SetParent(parent, false);
        baseObject.transform.localPosition = new Vector3(0f, -0.16f, 0f);
        baseObject.transform.localScale = new Vector3(PatchSize + 0.24f, 0.32f, PatchSize + 0.24f);
        baseObject.GetComponent<Renderer>().sharedMaterial = material;
    }

    private static void CreateSurface(Transform parent, Mesh mesh, Material material)
    {
        GameObject surface = new GameObject("Поверхность");
        surface.transform.SetParent(parent, false);

        MeshFilter filter = surface.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        renderer.receiveShadows = true;
    }

    private static void CreateLabel(
        Transform parent,
        int index,
        string displayName,
        Vector3 facing,
        Font font,
        Material plateMaterial)
    {
        Vector3 labelPosition = new Vector3(0f, 0.43f, -2.55f);
        Quaternion labelRotation = Quaternion.LookRotation(facing);

        GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plate.name = "Подпись";
        Collider collider = plate.GetComponent<Collider>();
        if (collider != null)
            DestroyImmediate(collider);

        plate.transform.SetParent(parent, false);
        plate.transform.localPosition = labelPosition;
        plate.transform.localRotation = labelRotation;
        plate.transform.localScale = new Vector3(5.75f, 0.5f, 0.1f);
        plate.GetComponent<Renderer>().sharedMaterial = plateMaterial;

        if (font == null)
            return;

        GameObject label = new GameObject("Номер и название");
        label.transform.SetParent(parent, false);
        label.transform.localPosition = labelPosition + facing * 0.07f;
        label.transform.localRotation = labelRotation;

        TextMesh textMesh = label.AddComponent<TextMesh>();
        textMesh.text = index.ToString("00") + "   " + Shorten(displayName, 30);
        textMesh.font = font;
        textMesh.fontSize = 64;
        textMesh.characterSize = 0.075f;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.color = new Color(0.94f, 0.95f, 0.9f);
        textMesh.richText = false;

        MeshRenderer textRenderer = label.GetComponent<MeshRenderer>();
        textRenderer.sharedMaterial = font.material;
        textRenderer.shadowCastingMode = ShadowCastingMode.Off;
        textRenderer.receiveShadows = false;
    }

    private static string Shorten(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            return value;

        return value.Substring(0, maxLength - 3) + "...";
    }

    private static Font LoadBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return font;
    }

    private static void CreateLightingAndCamera(Transform parent, int columns, int rows)
    {
        GameObject lightObject = new GameObject("Свет — мягкий дневной");
        lightObject.transform.SetParent(parent, false);
        lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

        Light directional = lightObject.AddComponent<Light>();
        directional.type = LightType.Directional;
        directional.color = new Color(1f, 0.94f, 0.82f);
        directional.intensity = 1.35f;
        directional.shadows = LightShadows.Soft;

        float distance = Mathf.Max(34f, Mathf.Max(columns, rows) * TileSpacing * 1.15f);
        GameObject cameraObject = new GameObject("Камера предпросмотра");
        cameraObject.transform.SetParent(parent, false);

        Camera camera = cameraObject.AddComponent<Camera>();
        cameraObject.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.18f, 0.22f, 0.19f);
        camera.fieldOfView = 50f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 300f;
        camera.allowHDR = true;
        camera.allowMSAA = true;

        cameraObject.transform.position = new Vector3(0f, distance * 0.72f, -distance);
        cameraObject.transform.LookAt(new Vector3(0f, 0.1f, 0f));
    }

    private static void ConfigurePreviewLighting()
    {
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.59f, 0.54f);
        RenderSettings.ambientEquatorColor = new Color(0.43f, 0.45f, 0.39f);
        RenderSettings.ambientGroundColor = new Color(0.2f, 0.21f, 0.18f);
        RenderSettings.ambientIntensity = 1f;
    }

    private static void EnsureFolder(string folderPath)
    {
        string[] parts = folderPath.Split('/');
        string current = parts[0];

        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static void OpenGalleryScene()
    {
        if (!File.Exists(ScenePath) && !AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
        {
            EditorUtility.DisplayDialog(
                "Каталог травы",
                "Сцена ещё не создана. Сначала отсканируй текстуры и нажми «Создать сцену».",
                "OK");
            return;
        }

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }
}
#endif
