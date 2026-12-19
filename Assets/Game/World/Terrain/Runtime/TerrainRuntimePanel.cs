using UnityEngine;
using StarterAssets;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace KAVS.World
{
    /// <summary>
    /// Developer-only runtime controls for the active terrain generator.
    /// The component can live on a scene generator or on a generator prefab.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InfiniteTerrain))]
    public sealed class TerrainRuntimePanel : MonoBehaviour
    {
        public bool startOpen = false;
        static TerrainRuntimePanel activePanel;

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

        InfiniteTerrain gen;
        StarterAssetsInputs playerInputs;
        bool open, changed;
        bool previousCursorVisible;
        CursorLockMode previousCursorLockState;
        float rebuildAt = -1f;
        float fps = 60f;
        Vector2 scroll;

        // Development-only free-flight inspection.
        FlyCamera flyCamera;
        Camera freeCamera;
        Transform targetBeforeFlight;
        bool liftTargetAboveGroundBeforeFlight;
        bool flyCameraCreatedForFlight;
        bool flyCameraWasEnabled;
        float flyCameraSpeedBeforeFlight;
        float flyCameraFastMultiplierBeforeFlight;
        Behaviour cameraBrain;
        Behaviour playerCameraMode;
        ThirdPersonController controlledPlayer;
        bool freeFlight;
        bool cameraBrainWasEnabled;
        bool playerCameraModeWasEnabled;
        bool playerControllerWasEnabled;

        void Awake()
        {
            gen = GetComponent<InfiniteTerrain>();
            playerInputs = FindFirstObjectByType<StarterAssetsInputs>();
            controlledPlayer = FindFirstObjectByType<ThirdPersonController>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Faster traversal is only applied in Editor/Development builds.
            if (controlledPlayer != null)
            {
                controlledPlayer.MoveSpeed = 8f;
                controlledPlayer.SprintSpeed = 15f;
            }
#endif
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
            if (freeFlight) SetFreeFlight(false);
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
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame)
                SetOpen(!open);
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame)
                SetFreeFlight(!freeFlight);
#else
            if (Input.GetKeyDown(KeyCode.F1)) SetOpen(!open);
            if (Input.GetKeyDown(KeyCode.F2)) SetFreeFlight(!freeFlight);
#endif
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            if (rebuildAt > 0f && Time.unscaledTime >= rebuildAt)
            {
                rebuildAt = -1f;
                gen.Rebuild();
            }
#endif
        }

        static Behaviour FindBehaviour(GameObject owner, string typeName)
        {
            if (owner == null) return null;
            var behaviours = owner.GetComponents<Behaviour>();
            for (int i = 0; i < behaviours.Length; i++)
                if (behaviours[i] != null && behaviours[i].GetType().Name == typeName)
                    return behaviours[i];
            return null;
        }

        void SetFreeFlight(bool enabled)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (freeFlight == enabled) return;

            if (enabled)
            {
                freeCamera = Camera.main;
                if (freeCamera == null)
                {
                    Debug.LogWarning("[KAVS Debug] Main Camera was not found; free flight was not enabled.");
                    return;
                }

                if (controlledPlayer == null)
                    controlledPlayer = FindFirstObjectByType<ThirdPersonController>();
                if (playerInputs == null)
                    playerInputs = FindFirstObjectByType<StarterAssetsInputs>();

                targetBeforeFlight = gen != null ? gen.target : null;
                liftTargetAboveGroundBeforeFlight = gen != null && gen.liftTargetAboveGround;
                cameraBrain = FindBehaviour(freeCamera.gameObject, "CinemachineBrain");
                cameraBrainWasEnabled = cameraBrain != null && cameraBrain.enabled;

                if (controlledPlayer != null)
                {
                    playerControllerWasEnabled = controlledPlayer.enabled;
                    playerCameraMode = FindBehaviour(controlledPlayer.gameObject, "PlayerCameraModeController");
                    playerCameraModeWasEnabled = playerCameraMode != null && playerCameraMode.enabled;

                    if (playerCameraMode != null) playerCameraMode.enabled = false;
                    controlledPlayer.enabled = false;
                }

                if (cameraBrain != null) cameraBrain.enabled = false;

                flyCamera = freeCamera.GetComponent<FlyCamera>();
                flyCameraCreatedForFlight = flyCamera == null;
                if (flyCameraCreatedForFlight)
                    flyCamera = freeCamera.gameObject.AddComponent<FlyCamera>();

                flyCameraWasEnabled = flyCamera.enabled;
                flyCameraSpeedBeforeFlight = flyCamera.speed;
                flyCameraFastMultiplierBeforeFlight = flyCamera.fastMultiplier;
                flyCamera.speed = 15f;
                flyCamera.fastMultiplier = 4f;
                flyCamera.enabled = true;

                if (gen != null)
                {
                    gen.liftTargetAboveGround = false;
                    gen.target = freeCamera.transform;
                }

                freeFlight = true;

                // Close the settings panel, keep player input suppressed, and lock the mouse for RMB look.
                if (open) SetOpen(false);
                if (playerInputs != null) playerInputs.SetUiFocus(true);
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                if (flyCamera != null)
                {
                    if (flyCameraCreatedForFlight)
                    {
                        flyCamera.enabled = false;
                    }
                    else
                    {
                        flyCamera.speed = flyCameraSpeedBeforeFlight;
                        flyCamera.fastMultiplier = flyCameraFastMultiplierBeforeFlight;
                        flyCamera.enabled = flyCameraWasEnabled;
                    }
                }

                if (gen != null)
                {
                    // A null target is a valid original state: InfiniteTerrain can fall back to Camera.main.
                    gen.target = targetBeforeFlight;
                    gen.liftTargetAboveGround = liftTargetAboveGroundBeforeFlight;
                }

                if (cameraBrain != null) cameraBrain.enabled = cameraBrainWasEnabled;
                if (playerCameraMode != null) playerCameraMode.enabled = playerCameraModeWasEnabled;
                if (controlledPlayer != null) controlledPlayer.enabled = playerControllerWasEnabled;

                freeFlight = false;
                if (playerInputs != null) playerInputs.SetUiFocus(open);
                else
                {
                    Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
                    Cursor.visible = open;
                }
            }
#endif
        }

        float SliderWithoutRebuild(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(118));
            float next = GUILayout.HorizontalSlider(value, min, max, GUILayout.MinWidth(80));
            GUILayout.Label(next.ToString("0.##"), GUILayout.Width(42));
            GUILayout.EndHorizontal();
            return next;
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

                GUILayout.Label("Кадров/с " + fps.ToString("0") + "   чанков " + gen.ActiveChunks);

                if (GUILayout.Button(freeFlight ? "Завершить полёт (F2)" : "Свободная камера (F2)"))
                    SetFreeFlight(!freeFlight);

                if (freeFlight && flyCamera != null)
                {
                    flyCamera.speed = SliderWithoutRebuild("Скорость полёта", flyCamera.speed, 3f, 60f);
                    GUILayout.Label("WASD — движение · Q/E — вверх-вниз · Shift — ускорение · ПКМ — обзор");
                }

                if (controlledPlayer != null)
                {
                    controlledPlayer.MoveSpeed = SliderWithoutRebuild("Скорость ходьбы", controlledPlayer.MoveSpeed, 2f, 15f);
                    controlledPlayer.SprintSpeed = SliderWithoutRebuild("Скорость бега", controlledPlayer.SprintSpeed, 3f, 25f);
                }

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
                gen.viewRadius = Mathf.RoundToInt(Slider("Радиус Terrain (чанки)", gen.viewRadius, 2f, gen.MaxViewRadius));
                gen.terrainHeightmapPixelError = Slider("Ошибка высоты Terrain", gen.terrainHeightmapPixelError, 1f, 20f);

                bool trees = GUILayout.Toggle(gen.trees, "Деревья");
                if (trees != gen.trees) { gen.trees = trees; changed = true; }
                bool rocks = GUILayout.Toggle(gen.rocks, "Камни и валуны");
                if (rocks != gen.rocks) { gen.rocks = rocks; changed = true; }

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
