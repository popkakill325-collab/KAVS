using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KAVS.World
{
    /// <summary>
    /// Runtime showcase for the imported Yughues ground and sand materials.
    /// Each swatch is a real 2 x 2 metre surface, rendered through URP Lit without
    /// modifying the original Built-in Standard material assets.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KAVSMaterialGallery : MonoBehaviour
    {
        [SerializeField] Material[] materials;
        [SerializeField] Camera previewCamera;
        [SerializeField, Range(3, 10)] int columns = 7;
        [SerializeField, Min(1f)] float tileSize = 2f;
        [SerializeField, Min(0.25f)] float spacing = 0.62f;

        readonly List<Material> runtimeMaterials = new List<Material>();
        readonly List<Transform> billboards = new List<Transform>();

        Transform galleryRoot;
        UIDocument runtimeDocument;
        PanelSettings runtimePanelSettings;
        Material frameMaterial;
        Material labelMaterial;
        Material floorMaterial;

        void Start()
        {
            if (materials == null || materials.Length == 0)
            {
                Debug.LogError("[KAVS Material Gallery] No source materials assigned.");
                BuildInterface();
                return;
            }

            if (previewCamera == null)
                previewCamera = Camera.main;

            BuildSamples();
            ConfigureCamera();
            BuildInterface();
        }

        void LateUpdate()
        {
            if (previewCamera == null) return;

            Quaternion facing = Quaternion.LookRotation(
                previewCamera.transform.position - transform.position,
                previewCamera.transform.up);

            for (int i = 0; i < billboards.Count; i++)
            {
                Transform label = billboards[i];
                if (label != null)
                    label.rotation = Quaternion.LookRotation(
                        previewCamera.transform.position - label.position,
                        previewCamera.transform.up);
            }
        }

        void BuildSamples()
        {
            galleryRoot = new GameObject("Material Samples").transform;
            galleryRoot.SetParent(transform, false);

            frameMaterial = CreateColorMaterial("Gallery Frame", new Color(0.085f, 0.105f, 0.115f, 1f));
            labelMaterial = CreateColorMaterial("Gallery Label Plates", new Color(0.12f, 0.15f, 0.16f, 1f));
            floorMaterial = CreateColorMaterial("Gallery Floor", new Color(0.045f, 0.06f, 0.067f, 1f));

            int count = materials.Length;
            int rowCount = Mathf.CeilToInt(count / (float)columns);
            float stride = tileSize + spacing;
            float width = (columns - 1) * stride + tileSize;
            float depth = (rowCount - 1) * stride + tileSize;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Gallery Floor";
            RemoveCollider(floor);
            floor.transform.SetParent(galleryRoot, false);
            floor.transform.localPosition = new Vector3(0f, -0.12f, 0f);
            floor.transform.localScale = new Vector3((width + 2.2f) / 10f, 1f, (depth + 2.2f) / 10f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;

            for (int i = 0; i < count; i++)
            {
                Material source = materials[i];
                if (source == null) continue;

                int column = i % columns;
                int row = i / columns;
                float x = (column - (columns - 1) * 0.5f) * stride;
                float z = ((rowCount - 1) * 0.5f - row) * stride;

                GameObject frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
                frame.name = source.name + " Frame";
                RemoveCollider(frame);
                frame.transform.SetParent(galleryRoot, false);
                frame.transform.localPosition = new Vector3(x, 0f, z);
                frame.transform.localScale = new Vector3(tileSize + 0.12f, 0.08f, tileSize + 0.12f);
                frame.GetComponent<MeshRenderer>().sharedMaterial = frameMaterial;

                GameObject sample = GameObject.CreatePrimitive(PrimitiveType.Plane);
                sample.name = source.name + " 2m x 2m";
                RemoveCollider(sample);
                sample.transform.SetParent(galleryRoot, false);
                sample.transform.localPosition = new Vector3(x, 0.043f, z);
                sample.transform.localScale = new Vector3(tileSize / 10f, 1f, tileSize / 10f);

                string mapInfo;
                Material display = CreateDisplayMaterial(source, out mapInfo);
                sample.GetComponent<MeshRenderer>().sharedMaterial = display;

                float labelZ = z - tileSize * 0.5f - spacing * 0.5f;
                GameObject labelPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                labelPlate.name = source.name + " Label Plate";
                RemoveCollider(labelPlate);
                labelPlate.transform.SetParent(galleryRoot, false);
                labelPlate.transform.localPosition = new Vector3(x, 0.015f, labelZ);
                labelPlate.transform.localScale = new Vector3(tileSize, 0.035f, 0.48f);
                labelPlate.GetComponent<MeshRenderer>().sharedMaterial = labelMaterial;

                GameObject labelObject = new GameObject(source.name + " Label");
                labelObject.transform.SetParent(galleryRoot, false);
                labelObject.transform.localPosition = new Vector3(x, 0.045f, labelZ);
                TextMesh label = labelObject.AddComponent<TextMesh>();
                label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                label.fontSize = 42;
                label.characterSize = 0.055f;
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.color = new Color(0.92f, 0.93f, 0.88f, 1f);
                label.text = FriendlyName(source.name) + "\n" + mapInfo;
                label.richText = false;
                billboards.Add(labelObject.transform);
            }
        }

        Material CreateDisplayMaterial(Material source, out string mapInfo)
        {
            Texture albedo = ReadTexture(source, "_MainTex", "_BaseMap");
            Texture normal = ReadTexture(source, "_BumpMap", "_NormalMap");
            Texture specular = ReadTexture(source, "_SpecGlossMap", "_SpecularHighlights");

            mapInfo = "A:" + (albedo != null ? "OK" : "--") +
                      "  N:" + (normal != null ? "OK" : "--") +
                      "  S:" + (specular != null ? "OK" : "--");

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) shader = Shader.Find("Unlit/Texture");

            if (shader == null)
            {
                Debug.LogError("[KAVS Material Gallery] No compatible display shader found.");
                return source;
            }

            Material display = new Material(shader);
            display.name = source.name + " (KAVS Gallery)";
            display.enableInstancing = true;

            Color tint = source.HasProperty("_Color")
                ? source.GetColor("_Color")
                : Color.white;

            if (display.HasProperty("_BaseColor"))
                display.SetColor("_BaseColor", tint);
            if (albedo != null && display.HasProperty("_BaseMap"))
            {
                display.SetTexture("_BaseMap", albedo);
                if (source.HasProperty("_MainTex"))
                    display.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
            }

            if (normal != null && display.HasProperty("_BumpMap"))
            {
                display.SetTexture("_BumpMap", normal);
                display.EnableKeyword("_NORMALMAP");
                if (display.HasProperty("_BumpScale"))
                {
                    float bump = source.HasProperty("_BumpScale") ? source.GetFloat("_BumpScale") : 1f;
                    display.SetFloat("_BumpScale", bump);
                }
            }

            if (specular != null && display.HasProperty("_SpecGlossMap"))
            {
                display.EnableKeyword("_SPECULAR_SETUP");
                display.SetTexture("_SpecGlossMap", specular);
                if (display.HasProperty("_SpecColor"))
                {
                    Color specColor = source.HasProperty("_SpecColor")
                        ? source.GetColor("_SpecColor")
                        : new Color(0.2f, 0.2f, 0.2f, 1f);
                    display.SetColor("_SpecColor", specColor);
                }
            }

            float smoothness = source.HasProperty("_Glossiness")
                ? source.GetFloat("_Glossiness")
                : 0.18f;
            if (display.HasProperty("_Smoothness"))
                display.SetFloat("_Smoothness", smoothness);
            if (display.HasProperty("_Metallic"))
                display.SetFloat("_Metallic", 0f);

            runtimeMaterials.Add(display);
            return display;
        }

        static Texture ReadTexture(Material source, params string[] properties)
        {
            for (int i = 0; i < properties.Length; i++)
            {
                string property = properties[i];
                if (!source.HasProperty(property)) continue;

                Texture texture = source.GetTexture(property);
                if (texture != null) return texture;
            }
            return null;
        }

        Material CreateColorMaterial(string materialName, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            Material material = new Material(shader);
            material.name = materialName;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.08f);

            runtimeMaterials.Add(material);
            return material;
        }

        void ConfigureCamera()
        {
            if (previewCamera == null) return;

            int rows = Mathf.CeilToInt(materials.Length / (float)columns);
            float stride = tileSize + spacing;
            float width = (columns - 1) * stride + tileSize;
            float depth = (rows - 1) * stride + tileSize;

            previewCamera.orthographic = true;
            previewCamera.transform.position = new Vector3(0f, 30f, -8f);
            previewCamera.transform.rotation = Quaternion.LookRotation(
                new Vector3(0f, 0f, 0f) - previewCamera.transform.position,
                Vector3.up);
            previewCamera.orthographicSize = Mathf.Max(
                (depth + 1.8f) * 0.55f,
                (width / Mathf.Max(1f, previewCamera.aspect) + 1.8f) * 0.55f);
            previewCamera.nearClipPlane = 0.1f;
            previewCamera.farClipPlane = 100f;
        }

        void BuildInterface()
        {
            GameObject uiObject = new GameObject("Material Gallery UI");
            runtimeDocument = uiObject.AddComponent<UIDocument>();
            runtimePanelSettings = KavsMenu.CreateRuntimePanelSettings(950f);
            runtimeDocument.panelSettings = runtimePanelSettings;

            VisualElement root = runtimeDocument.rootVisualElement;
            root.style.flexGrow = 1;

            VisualElement header = new VisualElement();
            header.style.position = Position.Absolute;
            header.style.left = 28f;
            header.style.right = 28f;
            header.style.top = 24f;
            header.style.height = 92f;
            header.style.paddingLeft = 24f;
            header.style.paddingRight = 24f;
            header.style.paddingTop = 12f;
            header.style.paddingBottom = 12f;
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.backgroundColor = new Color(0.035f, 0.055f, 0.065f, 0.92f);
            header.style.borderBottomLeftRadius = 8f;
            header.style.borderBottomRightRadius = 8f;
            header.style.borderTopLeftRadius = 8f;
            header.style.borderTopRightRadius = 8f;

            VisualElement titles = new VisualElement();
            titles.style.flexDirection = FlexDirection.Column;

            Label title = new Label("БИБЛИОТЕКА МАТЕРИАЛОВ");
            title.style.fontSize = 25f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = new Color(0.96f, 0.94f, 0.86f, 1f);
            titles.Add(title);

            Label subtitle = new Label(materials != null ? materials.Length + " образца · каждый 2 × 2 м · A — Albedo / N — Normal / S — Specular" : "Нет назначенных материалов");
            subtitle.style.fontSize = 15f;
            subtitle.style.color = new Color(0.67f, 0.75f, 0.72f, 1f);
            subtitle.style.marginTop = 5f;
            titles.Add(subtitle);
            header.Add(titles);

            Button back = new Button(() => SceneManager.LoadScene("MainMenu"));
            back.text = "В ГЛАВНОЕ МЕНЮ";
            back.style.height = 48f;
            back.style.paddingLeft = 22f;
            back.style.paddingRight = 22f;
            back.style.backgroundColor = new Color(0.19f, 0.28f, 0.27f, 1f);
            back.style.color = new Color(0.96f, 0.94f, 0.86f, 1f);
            back.style.fontSize = 16f;
            back.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.Add(back);

            root.Add(header);
        }

        static string FriendlyName(string sourceName)
        {
            string name = sourceName.Replace("M_YFGM_", "").Replace("M_YFSM_", "");
            name = name.Replace("GrassLeafs", "Leaf Grass ");
            name = name.Replace("GroundStones", "Rocky Ground ");
            name = name.Replace("SoilGravel", "Gravel ");
            name = name.Replace("SoilMoss", "Moss Soil");
            name = name.Replace("SoilWeeds", "Weedy Soil");
            name = name.Replace("SandySoil", "Sandy Soil");
            name = name.Replace("FrozenGrass", "Frozen Grass");
            name = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
            name = Regex.Replace(name, "(\\D)(\\d)", "$1 $2");
            return name.Trim();
        }

        static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        void OnDestroy()
        {
            if (runtimePanelSettings != null)
                Destroy(runtimePanelSettings);

            for (int i = 0; i < runtimeMaterials.Count; i++)
                if (runtimeMaterials[i] != null)
                    Destroy(runtimeMaterials[i]);
        }
    }
}
