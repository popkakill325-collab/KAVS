using UnityEngine;
using UnityEngine.Rendering;

namespace Vefects
{
    /// <summary>Keeps the water calm where you paint it: black is flat water, white is full waves. Drop it over the water, select it and paint in the Scene view.</summary>
    [ExecuteAlways, AddComponentMenu("Vefects/Vefects Water Mask")]
    public class Vefects_Water_Mask : MonoBehaviour
    {
        public const int Resolution = 128;

        [Tooltip("The water to calm. Empty = the one below it")]
        public Vefects_Water Water;
        [Range(1, 300), Tooltip("Side of the painted square, in metres. Outside it the waves are untouched. Smaller = finer paint")]
        public float Mask_Size = 20;
        [Tooltip("Shows the painted area in red in the editor. It is never seen in the game")]
        public bool Show_Mask = true;
        [SerializeField, HideInInspector] byte[] paint = new byte[0];

        /// <summary>The paint, for the shaders.</summary>
        public Texture2D Texture { get; private set; }
        /// <summary>Centre XY in cm, and 1.</summary>
        public Vector4 Place => new Vector4(transform.position.x * 100, transform.position.z * 100, 0, 1);
        /// <summary>Cosine and sine of the yaw, over the size in cm.</summary>
        public Vector4 Axes { get { float yaw = -transform.eulerAngles.y * Mathf.Deg2Rad; return new Vector4(Mathf.Cos(yaw), Mathf.Sin(yaw)) / (Mask_Size * 100); } }

        Vefects_Water connected; Material preview; static Mesh square;

        void OnEnable() { Refresh(); RenderPipelineManager.beginCameraRendering += Show; }
        void Update() { if (!connected || connected != Water && Water || connected.Mask != this) Connect(); }
        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Show;
            if (connected && connected.Mask == this) connected.Mask = null; connected = null; Remove(Texture); Remove(preview); Texture = null;
        }
        static void Remove(Object o) { if (!o) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        /// <summary>Reads the paint again.</summary>
        public void Refresh()
        {
            if (paint == null || paint.Length != Resolution * Resolution) paint = new byte[Resolution * Resolution];
            if (!Texture) Texture = new Texture2D(Resolution, Resolution, TextureFormat.R8, false, true) { name = "Vefects Water Mask", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            Texture.SetPixelData(paint, 0); Texture.Apply(false); Connect();
        }

        void Connect()
        {
            if (connected && connected.Mask == this) connected.Mask = null;
            connected = Water ? Water : Vefects_Water.At(transform.position); if (!connected) connected = Vefects_Water.Instance; if (connected) connected.Mask = this;
        }

        /// <summary>How calm each point is: 0 full waves, 1 flat water. X and Z in metres from the centre of the mask.</summary>
        public void Fill(System.Func<Vector2, float> calm)
        {
            if (paint == null || paint.Length != Resolution * Resolution) paint = new byte[Resolution * Resolution];
            for (int y = 0; y < Resolution; y++) for (int x = 0; x < Resolution; x++) paint[y * Resolution + x] = (byte)Mathf.RoundToInt(Mathf.Clamp01(calm(Point(x, y))) * 255);
            Refresh();
        }

        /// <summary>One stroke of a round brush. Calm: 1 paints flat water, 0 gives the waves back.</summary>
        public void Paint(Vector3 point, float radius, float strength, float calm)
        {
            Vector3 l = Quaternion.Euler(0, -transform.eulerAngles.y, 0) * (point - transform.position); Vector2 at = new Vector2(l.x, l.z);
            for (int y = 0; y < Resolution; y++) for (int x = 0; x < Resolution; x++)
            {
                float d = Vector2.Distance(Point(x, y), at) / Mathf.Max(radius, 0.01f); if (d >= 1) continue;
                int i = y * Resolution + x; paint[i] = (byte)Mathf.RoundToInt(Mathf.Lerp(paint[i], calm * 255, strength * Mathf.SmoothStep(1, 0, d)));
            }
            Refresh();
        }

        // Metres from the centre of the mask. The columns go along Z and the rows against X, like in the shader
        Vector2 Point(int column, int row) => new Vector2(0.5f - (row + 0.5f) / Resolution, (column + 0.5f) / Resolution - 0.5f) * Mask_Size;

        /// <summary>How much of the waves is left at this point: 1 all, 0 none.</summary>
        public float Sample(Vector3 point)
        {
            if (paint == null || paint.Length != Resolution * Resolution) return 1;
            Vector3 l = Quaternion.Euler(0, -transform.eulerAngles.y, 0) * (point - transform.position); float x = (l.z / Mask_Size + 0.5f) * Resolution - 0.5f, y = (0.5f - l.x / Mask_Size) * Resolution - 0.5f;
            if (x <= 0 || y <= 0 || x >= Resolution - 1.01f || y >= Resolution - 1.01f) return 1;
            int i = (int)y * Resolution + (int)x; float u = x - (int)x, v = y - (int)y;
            return 1 - Mathf.Lerp(Mathf.Lerp(paint[i], paint[i + 1], u), Mathf.Lerp(paint[i + Resolution], paint[i + Resolution + 1], u), v) / 255;
        }

        /// <summary>The paint in red, only in the editor. Never in a reflection probe: it would stay in the baked reflections.</summary>
        void Show(ScriptableRenderContext context, Camera camera)
        {
            #if UNITY_EDITOR
            if (Application.isPlaying || !Show_Mask || !Texture || camera.cameraType != CameraType.SceneView && camera.cameraType != CameraType.Game) return;
            if (!preview) { var shader = Shader.Find("/_Vefects_/SH_Vefects_Water_Mask_01"); if (!shader) return; preview = new Material(shader) { hideFlags = HideFlags.HideAndDontSave }; }
            if (!square) { square = new Mesh { name = "Vefects Water Mask", hideFlags = HideFlags.HideAndDontSave, vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) }, uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } }; square.RecalculateNormals(); }
            preview.SetTexture("_MaskTexture", Texture);
            Graphics.RenderMesh(new RenderParams(preview) { camera = camera, layer = gameObject.layer, worldBounds = new Bounds(transform.position, Vector3.one * Mask_Size * 1.5f) }, square, 0, Matrix4x4.TRS(transform.position, Quaternion.Euler(0, transform.eulerAngles.y, 0), new Vector3(Mask_Size, 1, Mask_Size)));
            #endif
        }

        void OnDrawGizmosSelected() { Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0, transform.eulerAngles.y, 0), Vector3.one); Gizmos.color = new Color(1, 0.2f, 0.2f); Gizmos.DrawWireCube(Vector3.zero, new Vector3(Mask_Size, 0, Mask_Size)); }
    }
}
