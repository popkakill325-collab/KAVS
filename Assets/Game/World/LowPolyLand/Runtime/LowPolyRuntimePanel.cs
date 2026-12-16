using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LowPolyLand
{
    /// <summary>Панель настроек прямо в игре. Кнопка «Настройки» справа сверху или клавиша F1.</summary>
    [RequireComponent(typeof(InfiniteLowPolyTerrain))]
    public sealed class LowPolyRuntimePanel : MonoBehaviour
    {
        public bool startOpen = false;

        InfiniteLowPolyTerrain gen;
        bool open, changed;
        float rebuildAt = -1f;
        float fps = 60f;
        Vector2 scroll;

        string seedText = "1337";

        void Awake()
        {
            gen = GetComponent<InfiniteLowPolyTerrain>();
            open = startOpen;
            seedText = gen.seed.ToString();
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) open = !open;
#else
            if (Input.GetKeyDown(KeyCode.F1)) open = !open;
#endif
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            if (rebuildAt > 0f && Time.unscaledTime >= rebuildAt) { rebuildAt = -1f; gen.Rebuild(); }
        }

        float Slider(string label, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(118));
            float nv = GUILayout.HorizontalSlider(v, min, max, GUILayout.MinWidth(80));
            GUILayout.Label(nv.ToString("0.##"), GUILayout.Width(42));
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(nv, v)) changed = true;
            return nv;
        }

        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float W = Screen.width / s, H = Screen.height / s;

            if (GUI.Button(new Rect(W - 104, 8, 96, 34), open ? "Закрыть" : "Настройки")) open = !open;
            if (!open) return;

            var box = new Rect(W - 344, 48, 336, H - 58);
            GUI.Box(box, "Настройки будущего мира");
            GUILayout.BeginArea(new Rect(box.x + 8, box.y + 26, box.width - 16, box.height - 34));
            scroll = GUILayout.BeginScrollView(scroll);
            changed = false;

            GUILayout.Label("FPS " + fps.ToString("0") + "   чанков " + gen.ActiveChunks);

            int pr = GUILayout.SelectionGrid(-1, TerrainPresets.Names, 3);
            if (pr >= 0) { TerrainPresets.Apply(gen, pr); gen.Rebuild(); seedText = gen.seed.ToString(); }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", GUILayout.Width(118));
            seedText = GUILayout.TextField(seedText, GUILayout.MinWidth(70));
            if (GUILayout.Button("Применить", GUILayout.Width(82)))
            {
                if (int.TryParse(seedText, out int requestedSeed) && requestedSeed != gen.seed)
                {
                    gen.seed = requestedSeed;
                    gen.Rebuild();
                }
                else if (requestedSeed == gen.seed) seedText = gen.seed.ToString();
                else seedText = gen.seed.ToString();
            }
            GUILayout.EndHorizontal();

            if (GUILayout.Button("Случайный seed")) { gen.RandomSeed(); seedText = gen.seed.ToString(); }

            var n = gen.shape;
            n.continentSize = Slider("Размер материков", n.continentSize, 1000f, 9000f);
            n.landAmount = Slider("Больше суши", n.landAmount, -0.5f, 0.5f);
            n.oceanDepth = Slider("Глубина океана", n.oceanDepth, 10f, 80f);
            n.plainsHeight = Slider("Высота равнин", n.plainsHeight, 0f, 20f);
            n.plainsRoll = Slider("Волны равнин", n.plainsRoll, 0f, 10f);
            n.mountainAmount = Slider("Больше гор", n.mountainAmount, -0.6f, 0.6f);
            n.hillHeight = Slider("Высота холмов", n.hillHeight, 0f, 60f);
            n.mountainHeight = Slider("Высота гор", n.mountainHeight, 0f, 300f);
            n.terrainScale = Slider("Масштаб деталей", n.terrainScale, 40f, 400f);
            n.octaves = Mathf.RoundToInt(Slider("Детали (октавы)", n.octaves, 1f, 6f));
            n.warp = Slider("Искривление", n.warp, 0f, 1.5f);
            n.bumpHeight = Slider("Бугры земли", n.bumpHeight, 0f, 1.5f);
            n.terraceStep = Slider("Террасы", n.terraceStep, 0f, 20f);
            gen.treeDensity = Slider("Густота леса", gen.treeDensity, 0f, 1f);
            gen.rockDensity = Slider("Камни", gen.rockDensity, 0f, 1f);
            gen.viewRadius = Mathf.RoundToInt(Slider("Дальность", gen.viewRadius, 3f, 24f));
            gen.oreAmount = Slider("Руды", gen.oreAmount, 0f, 2f);
            gen.caves.cavernThreshold = Slider("Размер пещер", gen.caves.cavernThreshold, 0.35f, 0.8f);

            bool ug = GUILayout.Toggle(gen.underground, "Подземелье (пещеры, копание)");
            if (ug != gen.underground) { gen.underground = ug; changed = true; }
            bool tr = GUILayout.Toggle(gen.trees, "Деревья");
            if (tr != gen.trees) { gen.trees = tr; changed = true; }
            bool rk = GUILayout.Toggle(gen.rocks, "Камни и валуны");
            if (rk != gen.rocks) { gen.rocks = rk; changed = true; }
            bool w = GUILayout.Toggle(gen.water, "Вода");
            if (w != gen.water) { gen.water = w; changed = true; }

            if (changed) rebuildAt = Time.unscaledTime + 0.3f;

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
