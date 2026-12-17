using UnityEngine;
using StarterAssets;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LowPolyLand
{
    /// <summary>
    /// Developer-only runtime controls for the active terrain generator.
    /// The component can live on a scene generator or on a generator prefab.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InfiniteLowPolyTerrain))]
    public sealed class LowPolyRuntimePanel : MonoBehaviour
    {
        public bool startOpen = false;

        static LowPolyRuntimePanel activePanel;

        InfiniteLowPolyTerrain gen;
        StarterAssetsInputs playerInputs;
        bool open, changed;
        bool previousCursorVisible;
        CursorLockMode previousCursorLockState;
        float rebuildAt = -1f;
        float fps = 60f;
        Vector2 scroll;

        public static bool BlocksWorldInput
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return activePanel != null && activePanel.open;
#else
                return false;
#endif
            }
        }

        void Awake()
        {
            gen = GetComponent<InfiniteLowPolyTerrain>();
            playerInputs = FindFirstObjectByType<StarterAssetsInputs>();
            if (startOpen) SetOpen(true);
        }

        void OnEnable()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            activePanel = this;
#endif
        }

        void OnDisable()
        {
            if (open) SetOpen(false);
            if (activePanel == this) activePanel = null;
        }

        void SetOpen(bool value)
        {
            if (open == value) return;

            open = value;
            if (playerInputs == null)
                playerInputs = FindFirstObjectByType<StarterAssetsInputs>();

            if (playerInputs != null)
            {
                playerInputs.SetUiFocus(open);
                return;
            }

            // Fallback for generator-only scenes without a Starter Assets player.
            if (open)
            {
                previousCursorLockState = Cursor.lockState;
                previousCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = previousCursorLockState;
                Cursor.visible = previousCursorVisible;
            }
        }

        void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
                SetOpen(!open);
#else
            if (Input.GetKeyDown(KeyCode.F1))
                SetOpen(!open);
#endif
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            if (rebuildAt > 0f && Time.unscaledTime >= rebuildAt)
            {
                rebuildAt = -1f;
                gen.Rebuild();
            }
#endif
        }

        float Slider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(118));
            float next = GUILayout.HorizontalSlider(value, min, max, GUILayout.MinWidth(80));
            GUILayout.Label(next.ToString("0.##"), GUILayout.Width(42));
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(next, value)) changed = true;
            return next;
        }

        void OnGUI()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (gen == null) return;

            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            try
            {
                float scale = Mathf.Max(1f, Screen.height / 720f);
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
                float width = Screen.width / scale;
                float height = Screen.height / scale;

                if (GUI.Button(new Rect(width - 124f, 8f, 116f, 34f),
                        open ? "Закрыть (F1)" : "Настройки (F1)"))
                    SetOpen(!open);
                if (!open) return;

                var box = new Rect(width - 344f, 48f, 336f, Mathf.Max(120f, height - 58f));
                GUI.Box(box, "Ландшафт");
                GUILayout.BeginArea(new Rect(box.x + 8f, box.y + 26f, box.width - 16f, box.height - 34f));
                scroll = GUILayout.BeginScrollView(scroll);
                changed = false;

                GUILayout.Label("FPS " + fps.ToString("0") + "   чанков " + gen.ActiveChunks);
                GUILayout.Label("Чанк 32 м = 2×2 чанка Minecraft");

                int preset = GUILayout.SelectionGrid(-1, TerrainPresets.Names, 3);
                if (preset >= 0)
                {
                    TerrainPresets.Apply(gen, preset);
                    rebuildAt = -1f;
                    gen.Rebuild();
                }

                if (GUILayout.Button("Случайный seed (" + gen.seed + ")"))
                {
                    rebuildAt = -1f;
                    gen.RandomSeed();
                }

                var shape = gen.shape;
                shape.continentSize = Slider("Размер материков", shape.continentSize, 1000f, 9000f);
                shape.landAmount = Slider("Больше суши", shape.landAmount, -0.5f, 0.5f);
                shape.oceanDepth = Slider("Глубина океана", shape.oceanDepth, 10f, 80f);
                shape.plainsHeight = Slider("Высота равнин", shape.plainsHeight, 0f, 20f);
                shape.plainsRoll = Slider("Волны равнин", shape.plainsRoll, 0f, 10f);
                shape.mountainAmount = Slider("Больше гор", shape.mountainAmount, -0.6f, 0.6f);
                shape.hillHeight = Slider("Высота холмов", shape.hillHeight, 0f, 60f);
                shape.mountainHeight = Slider("Высота гор", shape.mountainHeight, 0f, 300f);
                shape.terrainScale = Slider("Масштаб деталей", shape.terrainScale, 40f, 400f);
                shape.octaves = Mathf.RoundToInt(Slider("Детали (октавы)", shape.octaves, 1f, 6f));
                shape.warp = Slider("Искривление", shape.warp, 0f, 1.5f);
                shape.bumpHeight = Slider("Бугры земли", shape.bumpHeight, 0f, 1.5f);
                shape.terraceStep = Slider("Террасы", shape.terraceStep, 0f, 20f);
                gen.treeDensity = Slider("Густота леса", gen.treeDensity, 0f, 1f);
                gen.rockDensity = Slider("Камни", gen.rockDensity, 0f, 1f);
                gen.viewRadius = Mathf.RoundToInt(Slider("Дальность (чанки по 32 м)", gen.viewRadius, 3f, 48f));
                gen.oreAmount = Slider("Руды", gen.oreAmount, 0f, 2f);
                gen.caves.cavernThreshold = Slider("Размер пещер", gen.caves.cavernThreshold, 0.35f, 0.8f);

                bool underground = GUILayout.Toggle(gen.underground, "Подземелье (пещеры, копание)");
                if (underground != gen.underground) { gen.underground = underground; changed = true; }
                bool trees = GUILayout.Toggle(gen.trees, "Деревья");
                if (trees != gen.trees) { gen.trees = trees; changed = true; }
                bool rocks = GUILayout.Toggle(gen.rocks, "Камни и валуны");
                if (rocks != gen.rocks) { gen.rocks = rocks; changed = true; }
                bool water = GUILayout.Toggle(gen.water, "Вода");
                if (water != gen.water) { gen.water = water; changed = true; }

                if (changed) rebuildAt = Time.unscaledTime + 0.3f;

                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally
            {
                GUI.matrix = previousMatrix;
                GUI.color = previousColor;
            }
#endif
        }
    }
}
