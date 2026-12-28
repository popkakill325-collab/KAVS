using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace KAVS.World.Trees.Editor
{
    /// <summary>Preview, compare and save trees: Tools > KAVS > Trees > Tree Studio.</summary>
    public class TreeStudioWindow : EditorWindow
    {
        private enum View { Hero, Lod0, Lod1, Lod2, Lod3, Impostor }
        private enum Compare { Single, FourSeeds, AllSpecies, AllLods }

        private sealed class Item
        {
            public Mesh mesh;
            public Material material;
            public string label;
            public float height, width;
        }

        [SerializeField] private TreeSettings settings = TreeSettings.Default(TreeSpecies.Oak, 3);
        [SerializeField] private View view = View.Hero;
        [SerializeField] private Compare compare = Compare.Single;

        private PreviewRenderUtility _preview;
        private readonly List<Item> _items = new List<Item>();
        private readonly List<UnityEngine.Object> _temporary = new List<UnityEngine.Object>();
        private Material _cards;
        private Vector2 _orbit = new Vector2(25f, 10f);
        private float _zoom = 1f;
        private bool _dirty = true;

        [MenuItem("Tools/KAVS/Trees/Tree Studio")]
        private static void Open() => GetWindow<TreeStudioWindow>("Tree Studio").minSize = new Vector2(720f, 480f);

        private void OnEnable()
        {
            _preview = new PreviewRenderUtility();
            _preview.camera.fieldOfView = 25f;
            _preview.camera.nearClipPlane = 0.3f;
            _preview.camera.farClipPlane = 500f;
            _dirty = true;
        }

        private void OnDisable()
        {
            Release();
            if (_cards != null)
            {
                DestroyImmediate(_cards.GetTexture("_BaseMap"));
                DestroyImmediate(_cards.GetTexture("_BarkMaps"));
                DestroyImmediate(_cards);
            }
            _preview?.Cleanup();
            _preview = null;
        }

        private void Release()
        {
            foreach (var o in _temporary)
                if (o != null) DestroyImmediate(o);
            _temporary.Clear();
            _items.Clear();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(280f))) Controls();
                Rect rect = GUILayoutUtility.GetRect(100f, 10000f, 100f, 10000f);
                if (_dirty && Event.current.type == EventType.Layout) Regenerate();
                Draw(rect);
            }
        }

        private void Controls()
        {
            EditorGUI.BeginChangeCheck();
            var species = (TreeSpecies)EditorGUILayout.EnumPopup("Species", settings.species);
            if (species != settings.species) settings = TreeSettings.Default(species, settings.seed);
            settings.seed = EditorGUILayout.IntField("Seed", settings.seed);
            if (GUILayout.Button("Random seed")) { settings.seed = UnityEngine.Random.Range(1, 100000); GUI.changed = true; }
            settings.height = EditorGUILayout.Slider("Height", settings.height, 0.5f, 1.6f);
            settings.crownWidth = EditorGUILayout.Slider("Crown width", settings.crownWidth, 0.6f, 1.5f);
            settings.trunkThickness = EditorGUILayout.Slider("Trunk", settings.trunkThickness, 0.6f, 1.6f);
            settings.foliageDensity = EditorGUILayout.Slider("Density", settings.foliageDensity, 0.6f, 1.25f);
            settings.leafSize = EditorGUILayout.Slider("Leaf size", settings.leafSize, 0.6f, 1.5f);
            settings.asymmetry = EditorGUILayout.Slider("Asymmetry", settings.asymmetry, 0f, 1f);
            settings.gnarliness = EditorGUILayout.Slider("Gnarliness", settings.gnarliness, 0f, 1f);
            settings.colorVariation = EditorGUILayout.Slider("Colour variation", settings.colorVariation, 0f, 1f);
            settings.colorway = (TreeColorway)EditorGUILayout.EnumPopup("Colorway", settings.colorway);
            settings.leafTint = EditorGUILayout.ColorField("Leaf tint", settings.leafTint);
            settings.barkTint = EditorGUILayout.ColorField("Bark tint", settings.barkTint);
            EditorGUILayout.Space();
            compare = (Compare)EditorGUILayout.EnumPopup("Compare", compare);
            using (new EditorGUI.DisabledScope(compare == Compare.AllLods))
                view = (View)EditorGUILayout.EnumPopup("Representation", view);
            if (EditorGUI.EndChangeCheck()) _dirty = true;

            EditorGUILayout.Space();
            foreach (var item in _items)
                EditorGUILayout.LabelField(item.label, item.mesh.triangles.Length / 3 + " tris");
            EditorGUILayout.Space();
            // baking opens a progress bar, so it runs after this GUI pass has finished
            if (GUILayout.Button("Save this tree as prefab"))
            {
                var copy = settings.Clone();
                EditorApplication.delayCall += () => EditorGUIUtility.PingObject(TreeKitBuilder.Build(new[] { copy },
                    TreeKitBuilder.DefaultFolder + "/" + copy.species + "_" + copy.seed));
            }
            if (GUILayout.Button("Build KAVS tree kit (14 variants)"))
                EditorApplication.delayCall += TreeKitBuilder.BuildForestKit;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Under canopy"))
                {
                    _orbit.y = -72f;
                    Repaint();
                }
                if (GUILayout.Button("Reset view"))
                {
                    _orbit = new Vector2(25f, 10f);
                    _zoom = 1f;
                    Repaint();
                }
            }

            EditorGUI.BeginChangeCheck();
            float elevation = EditorGUILayout.Slider("Camera elevation", _orbit.y, -85f, 60f);
            if (EditorGUI.EndChangeCheck())
            {
                _orbit.y = elevation;
                Repaint();
            }

            EditorGUILayout.HelpBox(
                "Drag to orbit, scroll to zoom. Use Under canopy to inspect the crown from below. " +
                "This window generates temporary preview meshes only; it does not rebuild the runtime Tree Kit. " +
                "Saved trees always use cards + impostor.", MessageType.None);
        }

        private void Regenerate()
        {
            _dirty = false;
            Release();
            switch (compare)
            {
                case Compare.Single:
                    Add(settings, view, view.ToString());
                    break;
                case Compare.AllLods:
                    Add(settings, View.Hero, "LOD0.1");
                    Add(settings, View.Lod0, "LOD0");
                    Add(settings, View.Lod1, "LOD1");
                    Add(settings, View.Lod2, "LOD2");
                    Add(settings, View.Lod3, "LOD3");
                    Add(settings, View.Impostor, "LOD4");
                    break;
                case Compare.FourSeeds:
                    for (int i = 0; i < 4; i++)
                    {
                        var s = settings.Clone();
                        s.seed += i;
                        Add(s, view, "Seed " + s.seed);
                    }
                    break;
                default:
                    for (int i = 0; i < TreeSettings.SpeciesCount; i++)
                        Add(TreeSettings.Default((TreeSpecies)i, settings.seed), view, ((TreeSpecies)i).ToString());
                    break;
            }
            Repaint();
        }

        private T Temp<T>(T o) where T : UnityEngine.Object
        {
            o.hideFlags = HideFlags.HideAndDontSave;
            _temporary.Add(o);
            return o;
        }

        private Material CardMaterial()
        {
            if (_cards != null) return _cards;
            var texture = TreeMeshUtility.AtlasTexture();
            texture.hideFlags = HideFlags.HideAndDontSave;
            _cards = new Material(Shader.Find("KAVS/World/Trees/Cards")) { hideFlags = HideFlags.HideAndDontSave };
            _cards.SetTexture("_BaseMap", texture);
            var bark = TreeMeshUtility.BarkArray();
            bark.hideFlags = HideFlags.HideAndDontSave;
            _cards.SetTexture("_BarkMaps", bark);

            // Match TreeKitBuilder exactly so the preview is the same material balance
            // that will be written into the runtime Kit after visual approval.
            _cards.SetFloat("_LeafPBR", 0.18f);
            _cards.SetFloat("_LeafSmoothness", 0.10f);
            _cards.SetFloat("_LeafWrap", 0.24f);
            _cards.SetFloat("_ShadowStrength", 0.72f);
            _cards.SetFloat("_Translucency", 0.12f);
            _cards.SetFloat("_VolumeShading", 0.98f);
            _cards.SetFloat("_CrownLight", 0.72f);
            _cards.SetFloat("_ClumpEdge", 0.78f);
            _cards.SetFloat("_WindAmount", 0f);
            return _cards;
        }

        private void Add(TreeSettings s, View mode, string label)
        {
            var shape = ShapeBuilder.Build(s);
            var item = new Item { label = label };
            if (mode == View.Impostor)
            {
                var image = ImpostorBaker.Bake(GameTreeGenerator.Build(shape, TreeDetail.Hero), TreeMeshUtility.AtlasMips());
                var albedo = Temp(TreeMeshUtility.ToTexture(AlphaMips.Build(image.albedo, image.width, image.height, 8, 1),
                    image.width, image.height, false, "albedo"));
                var normal = Temp(TreeMeshUtility.ToTexture(AlphaMips.Build(image.normalAo, image.width, image.height, 8, 1, 0),
                    image.width, image.height, true, "normal"));
                var material = Temp(new Material(Shader.Find("KAVS/World/Trees/Impostor")));
                material.SetTexture("_AlbedoMap", albedo);
                material.SetTexture("_NormalMap", normal);
                material.SetFloat("_WindAmount", 0f);
                item.mesh = Temp(TreeMeshUtility.ImpostorMesh(image.frame, 0, 1, "impostor"));
                item.material = material;
            }
            else
            {
                item.mesh = Temp(TreeMeshUtility.ToMesh(GameTreeGenerator.Build(shape, (TreeDetail)mode), "cards"));
                item.material = CardMaterial();
            }
            var b = item.mesh.bounds;
            item.height = b.max.y;
            item.width = Mathf.Max(b.size.x, b.size.z);
            _items.Add(item);
        }

        private void Draw(Rect rect)
        {
            var e = Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDrag)
                {
                    _orbit.x += e.delta.x * 0.5f;
                    _orbit.y = Mathf.Clamp(_orbit.y + e.delta.y * 0.3f, -85f, 60f);
                    e.Use();
                    Repaint();
                }
                else if (e.type == EventType.ScrollWheel)
                {
                    _zoom = Mathf.Clamp(_zoom * (1f + e.delta.y * 0.03f), 0.3f, 3f);
                    e.Use();
                    Repaint();
                }
            }
            if (e.type != EventType.Repaint || _preview == null || _items.Count == 0 || rect.width < 10f) return;

            float total = 0f, tallest = 0f;
            foreach (var item in _items)
            {
                total += item.width + 1f;
                tallest = Mathf.Max(tallest, item.height);
            }

            _preview.BeginPreview(rect, GUIStyle.none);
            var camera = _preview.camera;
            float tan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float distance = Mathf.Max(tallest * 0.6f / tan, total * 0.55f / (tan * rect.width / rect.height)) * _zoom;
            var rotation = Quaternion.Euler(_orbit.y, 0f, 0f);
            var target = new Vector3(0f, tallest * 0.5f, 0f);
            camera.transform.position = target - rotation * Vector3.forward * distance;
            camera.transform.rotation = rotation;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.6f, 0.74f, 0.82f);
            _preview.lights[0].intensity = 1.5f;
            _preview.lights[0].color = new Color(1f, 0.93f, 0.78f);
            _preview.lights[0].transform.rotation = Quaternion.Euler(45f, 40f, 0f);
            _preview.lights[1].intensity = 0f;

            float x = -total * 0.5f;
            foreach (var item in _items)
            {
                x += (item.width + 1f) * 0.5f;
                // the trees spin in place while the camera only tilts, so the row stays readable
                var matrix = Matrix4x4.TRS(new Vector3(x, 0f, 0f), Quaternion.Euler(0f, _orbit.x, 0f), Vector3.one);
                _preview.DrawMesh(item.mesh, matrix, item.material, 0);
                x += (item.width + 1f) * 0.5f;
            }
            _preview.Render(true);
            GUI.DrawTexture(rect, _preview.EndPreview(), ScaleMode.StretchToFill, false);
        }
    }
}
