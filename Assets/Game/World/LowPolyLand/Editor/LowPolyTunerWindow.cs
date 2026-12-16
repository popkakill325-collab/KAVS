#if UNITY_EDITOR
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace LowPolyLand.EditorTools
{
    /// <summary>Tools → LowPoly Terrain → Tuner: карта-превью мира и все настройки в одном окне, без запуска игры.</summary>
    public sealed class LowPolyTunerWindow : EditorWindow
    {
        InfiniteLowPolyTerrain gen;
        Editor genEditor;
        Texture2D tex;
        Vector2 center;
        float area = 6000f;
        const int Res = 176;
        bool dirty = true;
        double lastBuild;
        string stats = "";
        Vector2 scroll;

        [MenuItem("Tools/LowPoly Terrain/Tuner")]
        static void Open() { GetWindow<LowPolyTunerWindow>("LowPoly Tuner").Show(); }

        void OnEnable()
        {
            FindGen();
            Undo.undoRedoPerformed += MarkDirty;
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= MarkDirty;
            EditorApplication.update -= Tick;
            if (tex != null) DestroyImmediate(tex);
            if (genEditor != null) DestroyImmediate(genEditor);
        }

        void MarkDirty() { dirty = true; Repaint(); }

        void FindGen()
        {
            if (gen == null) gen = UnityEngine.Object.FindFirstObjectByType<InfiniteLowPolyTerrain>();
            dirty = true;
        }

        void Tick()
        {
            if (dirty && gen != null && EditorApplication.timeSinceStartup - lastBuild > 0.12)
            {
                dirty = false;
                lastBuild = EditorApplication.timeSinceStartup;
                BuildPreview();
                Repaint();
            }
        }

        void Changed()
        {
            EditorUtility.SetDirty(gen);
            if (Application.isPlaying) gen.Rebuild();
            dirty = true;
            Repaint();
        }

        void OnGUI()
        {
            var newGen = (InfiniteLowPolyTerrain)EditorGUILayout.ObjectField("Генератор", gen, typeof(InfiniteLowPolyTerrain), true);
            if (newGen != gen) { gen = newGen; dirty = true; }

            if (gen == null)
            {
                EditorGUILayout.HelpBox("На сцене нет генератора. Создай: GameObject → LowPoly → Infinite Terrain.", MessageType.Info);
                if (GUILayout.Button("Найти на сцене")) FindGen();
                return;
            }

            float previewSize = Mathf.Clamp(position.width * 0.46f, 240f, 440f);
            EditorGUILayout.BeginHorizontal();

            // ---- левая колонка: карта ----
            EditorGUILayout.BeginVertical(GUILayout.Width(previewSize));
            Rect rect = GUILayoutUtility.GetRect(previewSize, previewSize, GUILayout.ExpandWidth(false));
            if (tex != null) GUI.DrawTexture(rect, tex, ScaleMode.StretchToFill, false);
            HandlePreviewInput(rect);
            EditorGUILayout.LabelField(stats, EditorStyles.miniLabel);

            EditorGUI.BeginChangeCheck();
            area = EditorGUILayout.Slider("Область, м", area, 500f, 40000f);
            if (EditorGUI.EndChangeCheck()) dirty = true;

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("В центр")) { center = Vector2.zero; dirty = true; }
            if (GUILayout.Button("К цели") && gen.target != null)
            {
                center = new Vector2(gen.target.position.x, gen.target.position.z);
                dirty = true;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("Тяни мышью — двигать, колесо — масштаб", EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();

            // ---- правая колонка: настройки ----
            EditorGUILayout.BeginVertical();
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.LabelField("Стиль мира", EditorStyles.boldLabel);
            int pr = GUILayout.SelectionGrid(-1, TerrainPresets.Names, 3);
            if (pr >= 0)
            {
                Undo.RecordObject(gen, "LowPoly preset");
                TerrainPresets.Apply(gen, pr);
                Changed();
            }
            if (GUILayout.Button("Случайный seed (" + gen.seed + ")"))
            {
                Undo.RecordObject(gen, "LowPoly seed");
                gen.seed = UnityEngine.Random.Range(1, 1000000);
                Changed();
            }
            EditorGUILayout.Space();

            Editor.CreateCachedEditor(gen, null, ref genEditor);
            EditorGUI.BeginChangeCheck();
            genEditor.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck()) dirty = true;

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();
        }

        void HandlePreviewInput(Rect rect)
        {
            var e = Event.current;
            if (!rect.Contains(e.mousePosition)) return;

            if (e.type == EventType.ScrollWheel)
            {
                area = Mathf.Clamp(area * (1f + e.delta.y * 0.05f), 500f, 40000f);
                dirty = true; e.Use(); Repaint();
            }
            else if (e.type == EventType.MouseDrag && e.button == 0)
            {
                float k = area / rect.width;
                center += new Vector2(-e.delta.x, e.delta.y) * k;
                dirty = true; e.Use(); Repaint();
            }
        }

        void BuildPreview()
        {
            if (tex == null || tex.width != Res)
            {
                if (tex != null) DestroyImmediate(tex);
                tex = new Texture2D(Res, Res, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            int n = Res, m = Res + 2;
            NoiseParams np = gen.shape.ToParams(gen.seed);
            PaletteParams pp = gen.palette.ToParams();
            pp.jitter = 0f;
            float cell = area / n;

            var h = new float[m * m];
            var sv = new float[m * m];
            var rv = new float[m * m];
            for (int j = 0; j < m; j++)
                for (int i = 0; i < m; i++)
                {
                    float wx = center.x + (i - 1 - n * 0.5f + 0.5f) * cell;
                    float wz = center.y + (j - 1 - n * 0.5f + 0.5f) * cell;
                    h[j * m + i] = LowPolyNoise.HeightAndRiver(wx, wz, np, out float s, out float r);
                    sv[j * m + i] = s;
                    rv[j * m + i] = r;
                }

            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color wc = gen.waterColor;
            float3 water = new float3(wc.r, wc.g, wc.b);
            float3 river = new float3(0.22f, 0.58f, 0.80f);
            float3 L = math.normalize(new float3(-0.6f, 0.7f, -0.4f));

            var pix = new Color32[n * n];
            float lo = float.MaxValue, hi = float.MinValue;
            int land = 0, riverPx = 0;

            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = (j + 1) * m + i + 1;
                    float hh = h[k];
                    lo = Mathf.Min(lo, hh); hi = Mathf.Max(hi, hh);

                    float dx = (h[k + 1] - h[k - 1]) / (2f * cell);
                    float dz = (h[k + m] - h[k - m]) / (2f * cell);
                    float3 nrm = math.normalize(new float3(-dx, 1f, -dz));

                    float moist = LowPolyNoise.Moisture(center.x + (i - n * 0.5f + 0.5f) * cell, center.y + (j - n * 0.5f + 0.5f) * cell, np);
                    float3 c = TerrainColor.Evaluate(hh, nrm.y, float2.zero, moist, rv[k], pp, out float mat);
                    if (linear)
                        c = new float3(Mathf.LinearToGammaSpace(c.x), Mathf.LinearToGammaSpace(c.y), Mathf.LinearToGammaSpace(c.z));

                    bool isRiver = rv[k] > 0.35f && sv[k] > 0.05f && hh < sv[k];
                    if (isRiver)
                    {
                        c = river; riverPx++; land++;
                    }
                    else if (gen.water && hh < pp.waterLevel)
                    {
                        float depth = math.saturate((pp.waterLevel - hh) / 12f);
                        c = math.lerp(c, water, wc.a) * (1f - 0.35f * depth);
                    }
                    else
                    {
                        land++;
                        float shade = math.clamp(1f + 1.6f * (math.dot(nrm, L) - L.y), 0.4f, 1.4f);
                        c *= shade;
                    }

                    c = math.saturate(c);
                    pix[j * n + i] = new Color32((byte)(c.x * 255f), (byte)(c.y * 255f), (byte)(c.z * 255f), 255);
                }

            tex.SetPixels32(pix);
            tex.Apply(false);
            stats = "Высоты: " + lo.ToString("0") + " … " + hi.ToString("0") + " м    Суша: " + (100f * land / (n * n)).ToString("0")
                  + "%    (реки в превью не считаются — их сеть прокладывается только в игре)";
        }
    }
}
#endif
