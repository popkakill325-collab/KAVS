using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LowPolyLand
{
    /// <summary>
    /// Копание как в Minecraft / No Man's Sky. Левая кнопка мыши — копать, R — насыпать.
    /// Добытые материалы копятся в инвентаре (слева вверху). Копать можно там, где есть объёмный грунт
    /// (весь радиус LOD 0 вокруг игрока, см. Lod Radius 0; правки остаются в мире при любом удалении). Повесь на камеру или игрока.
    /// </summary>
    public sealed class PlayerDigger : MonoBehaviour
    {
        public InfiniteLowPolyTerrain terrain;
        public Camera cam;
        [Tooltip("Корень персонажа, исключаемый из луча копания.")]
        public Transform ignoreRoot;
        public float reach = 10f;
        public float radius = 1.7f;
        public float interval = 0.12f;
        public bool showHud = true;

        static readonly int[] Order = { 1, 2, 3 };
        static readonly string[] Names = new string[4];
        readonly int[] inv = new int[4];
        readonly RaycastHit[] hitBuffer = new RaycastHit[32];
        float nextTime;
        Texture2D dot;

        void Awake()
        {
            Names[1] = "Грунт"; Names[2] = "Камень"; Names[3] = "Песок";
        }

        void OnEnable()
        {
            if (terrain == null) terrain = FindFirstObjectByType<InfiniteLowPolyTerrain>();
            if (cam == null) cam = GetComponent<Camera>();
            if (cam == null) cam = Camera.main;
            if (terrain != null) terrain.OnMined += OnMined;
        }

        void OnDisable()
        {
            if (terrain != null) terrain.OnMined -= OnMined;
            if (dot != null) Destroy(dot);
        }

        void OnMined(int id, int n)
        {
            if (id >= 0 && id < inv.Length) inv[id] += n;
        }

        void Update()
        {
            if (terrain == null || cam == null || Time.unscaledTime < nextTime) return;
            if (LowPolyRuntimePanel.BlocksWorldInput) return;

            bool dig, place;
#if ENABLE_INPUT_SYSTEM
            var ms = Mouse.current;
            var kb = Keyboard.current;
            if (ms == null || kb == null) return;
            dig = ms.leftButton.isPressed;
            place = kb.rKey.isPressed;
#else
            dig = Input.GetMouseButton(0);
            place = Input.GetKey(KeyCode.R);
#endif
            if (!dig && !place) return;

            // Throttle even when the ray misses; otherwise holding dig into empty space
            // performs a physics query every rendered frame.
            nextTime = Time.unscaledTime + interval;

            int hitCount = Physics.RaycastNonAlloc(
                cam.transform.position,
                cam.transform.forward,
                hitBuffer,
                reach,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            // NonAlloc results are unordered. Fall back only in unusually crowded scenes
            // where the reusable buffer is full, so we never silently miss the nearest hit.
            if (hitCount == hitBuffer.Length)
            {
                RaycastHit[] overflowHits = Physics.RaycastAll(
                    cam.transform.position,
                    cam.transform.forward,
                    reach,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                SortHits(overflowHits, overflowHits.Length);
                ProcessHits(overflowHits, overflowHits.Length, dig);
            }
            else
            {
                SortHits(hitBuffer, hitCount);
                ProcessHits(hitBuffer, hitCount, dig);
            }
        }

        static void SortHits(RaycastHit[] hits, int count)
        {
            // In-place insertion sort avoids the comparer/delegate allocations of Array.Sort.
            for (int i = 1; i < count; i++)
            {
                RaycastHit value = hits[i];
                int j = i - 1;
                while (j >= 0 && hits[j].distance > value.distance)
                {
                    hits[j + 1] = hits[j];
                    j--;
                }
                hits[j + 1] = value;
            }
        }

        void ProcessHits(RaycastHit[] hits, int count, bool dig)
        {
            for (int i = 0; i < count; i++)
            {
                Transform hitTransform = hits[i].transform;
                if (ignoreRoot != null &&
                    (hitTransform == ignoreRoot || hitTransform.IsChildOf(ignoreRoot)))
                    continue;

                if (dig)
                    terrain.Terraform(hits[i].point - hits[i].normal * (radius * 0.35f), radius, false);
                else
                    terrain.Terraform(hits[i].point + hits[i].normal * (radius * 0.6f), radius, true);
                break;
            }
        }

        void OnGUI()
        {
            if (!showHud) return;
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            try
            {
                float s = Mathf.Max(1f, Screen.height / 720f);
                GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

                if (dot == null)
                {
                    dot = new Texture2D(1, 1);
                    dot.SetPixel(0, 0, Color.white);
                    dot.Apply();
                }
                float cx = Screen.width / s * 0.5f, cy = Screen.height / s * 0.5f;
                GUI.color = new Color(1f, 1f, 1f, 0.8f);
                GUI.DrawTexture(new Rect(cx - 1, cy - 8, 2, 16), dot);
                GUI.DrawTexture(new Rect(cx - 8, cy - 1, 16, 2), dot);
                GUI.color = Color.white;

                GUI.Box(new Rect(8, 8, 150, 26 + Order.Length * 20), "Инвентарь");
                for (int i = 0; i < Order.Length; i++)
                    GUI.Label(new Rect(16, 30 + i * 20, 140, 20), Names[Order[i]] + ": " + inv[Order[i]]);
                GUI.Label(new Rect(8, 36 + Order.Length * 20, 320, 20), "ЛКМ — копать, R — насыпать");
            }
            finally
            {
                GUI.matrix = previousMatrix;
                GUI.color = previousColor;
            }
        }
    }
}
