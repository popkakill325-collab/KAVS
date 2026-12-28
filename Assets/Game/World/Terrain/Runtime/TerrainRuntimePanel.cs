using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using KAVS.Character;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace KAVS.World
{
    /// <summary>
    /// Developer-only runtime controls for the active terrain generator.
    /// The component can live on a scene generator or on a generator prefab.
    /// F1/F2 use the Input System when enabled; the IMGUI panel remains development-only.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InfiniteTerrain))]
    [AutoStaticsCleanup]
    public sealed partial class TerrainRuntimePanel : MonoBehaviour
    {
        public bool startOpen = false;
        static TerrainRuntimePanel activePanel;

        public static bool BlocksWorldInput
        {
            get
            {
return Debug.isDebugBuild && activePanel != null && activePanel.open;
            }
        }

        InfiniteTerrain gen;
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
        Transform collisionAnchorBeforeFlight;
        KAVSKCCFirstPersonInput playerInput;
        bool playerInputWasSuspended;
        Vector3 freeCameraLocalPositionBeforeFlight;
        Quaternion freeCameraLocalRotationBeforeFlight;
        Vector3 freeCameraLocalScaleBeforeFlight;
        bool liftTargetAboveGroundBeforeFlight;
        bool flyCameraCreatedForFlight;
        bool flyCameraWasEnabled;
        float flyCameraSpeedBeforeFlight;
        float flyCameraFastMultiplierBeforeFlight;
        Behaviour cameraBrain;
        bool freeFlight;
        bool cameraBrainWasEnabled;
        bool freeFlightCursorStateCaptured;
        CursorLockMode freeFlightPreviousCursorLockState;
        bool freeFlightPreviousCursorVisible;

        void Awake()
        {
            gen = GetComponent<InfiniteTerrain>();

            if (Debug.isDebugBuild && startOpen)
                SetOpen(true);
        }

        void OnEnable()
        {
if (Debug.isDebugBuild)
                activePanel = this;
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
            if (!Debug.isDebugBuild) return;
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
            if (!Debug.isDebugBuild) return;
            if (freeFlight == enabled) return;

            if (enabled)
            {
                freeCamera = Camera.main;
                if (freeCamera == null)
                {
                    Debug.LogWarning("[KAVS Debug] Main Camera was not found; free flight was not enabled.");
                    return;
                }

                targetBeforeFlight = gen != null ? gen.target : null;
                collisionAnchorBeforeFlight = gen != null ? gen.collisionAnchor : null;
                freeCameraLocalPositionBeforeFlight = freeCamera.transform.localPosition;
                freeCameraLocalRotationBeforeFlight = freeCamera.transform.localRotation;
                freeCameraLocalScaleBeforeFlight = freeCamera.transform.localScale;

                Transform inputSearchRoot = targetBeforeFlight != null
                    ? targetBeforeFlight
                    : freeCamera.transform.parent;
                playerInput = null;
                while (inputSearchRoot != null && playerInput == null)
                {
                    playerInput = inputSearchRoot.GetComponent<KAVSKCCFirstPersonInput>();
                    inputSearchRoot = inputSearchRoot.parent;
                }
                playerInputWasSuspended = playerInput != null && playerInput.IsInputSuspended;
                if (playerInput != null)
                    playerInput.SetInputSuspended(true);

                liftTargetAboveGroundBeforeFlight = gen != null && gen.liftTargetAboveGround;
                cameraBrain = FindBehaviour(freeCamera.gameObject, "CinemachineBrain");
                cameraBrainWasEnabled = cameraBrain != null && cameraBrain.enabled;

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
                    // The camera is a child of the player. Stream visuals around the free
                    // camera, but keep the player's original physical collision area resident.
                    gen.collisionAnchor = targetBeforeFlight != null
                        ? targetBeforeFlight
                        : freeCamera.transform.parent;
                    gen.target = freeCamera.transform;
                }

                freeFlight = true;

                // Close the panel before capturing the cursor state used by free flight.
                if (open) SetOpen(false);
                freeFlightPreviousCursorLockState = Cursor.lockState;
                freeFlightPreviousCursorVisible = Cursor.visible;
                freeFlightCursorStateCaptured = true;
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

                if (freeCamera != null)
                {
                    freeCamera.transform.localPosition = freeCameraLocalPositionBeforeFlight;
                    freeCamera.transform.localRotation = freeCameraLocalRotationBeforeFlight;
                    freeCamera.transform.localScale = freeCameraLocalScaleBeforeFlight;
                }

                if (gen != null)
                {
                    // A null target is a valid original state: InfiniteTerrain can fall back to Camera.main.
                    gen.target = targetBeforeFlight;
                    gen.collisionAnchor = collisionAnchorBeforeFlight;
                    gen.liftTargetAboveGround = liftTargetAboveGroundBeforeFlight;
                }

                if (cameraBrain != null) cameraBrain.enabled = cameraBrainWasEnabled;

                if (playerInput != null)
                    playerInput.SetInputSuspended(playerInputWasSuspended);
                playerInput = null;

                freeFlight = false;
                if (open)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else if (freeFlightCursorStateCaptured)
                {
                    Cursor.lockState = freeFlightPreviousCursorLockState;
                    Cursor.visible = freeFlightPreviousCursorVisible;
                    freeFlightCursorStateCaptured = false;
                }
            }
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
            if (!Debug.isDebugBuild || gen == null) return;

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
                gen.terrainHeightmapPixelError = Slider("Ошибка высоты Terrain", gen.terrainHeightmapPixelError, 1f, 50f);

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
        }
    }
}
