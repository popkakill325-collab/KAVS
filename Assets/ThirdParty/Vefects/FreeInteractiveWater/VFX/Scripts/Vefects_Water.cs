using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Vefects
{
    /// <summary>Drop the prefab in the scene, set the size and play with Intensity. A scene can have as many waters as you want.</summary>
    [ExecuteAlways, DefaultExecutionOrder(1000), AddComponentMenu("Vefects/Vefects Water")]
    public class Vefects_Water : MonoBehaviour
    {
        [Header("Water")]
        [Range(0, 5), Tooltip("How rough the water is: 0 Still, 1 Calm, 2 Hazy, 3 Rough, 4 Dark, 5 Storm. In-between values blend the two presets. Change it at any time, it eases there on its own")]
        public float Intensity = 1;
        [Range(0, 5), Tooltip("Presets per second when Intensity changes")]
        public float Blend_Speed = 0.35f;
        [Tooltip("Full size of the water, in metres. Rotate the object to turn it")]
        public Vector2 Water_Size = new Vector2(280, 280);
        [Min(0), Tooltip("How deep the water goes, in metres. Below that the camera is not underwater any more")]
        public float Water_Depth = 15;
        [Range(0, 3), Tooltip("Speed of the waves")]
        public float Time_Scale = 1;
        [Range(0, 4), Tooltip("Multiplies the height of the waves of every preset. Lower it in small pools")]
        public float Wave_Height = 1;
        [Range(0.2f, 3), Tooltip("Length of the waves. Do not animate it: the waves would race")]
        public float Wave_Scale = 1;
        [Range(0, 4), Tooltip("Multiplies every ripple")]
        public float Ripple_Strength = 1;
        [Range(0, 1), Tooltip("White foam on the crests, on top of what the preset has")]
        public float Foam = 0;
        [Tooltip("On = the water takes the colour below instead of the one of the preset")]
        public bool Custom_Color = false;
        [ColorUsage(false, true), Tooltip("Only with Custom Color")]
        public Color Water_Color = new Color(0.09f, 0.95f, 1.12f, 1);
        [Tooltip("Tints what the water reflects from the reflection probes. Very bright lights keep their strength")]
        public Color Reflection_Color = Color.white;
        [Tooltip("Optional, any light. Tilts the caustics and the light shafts")]
        public Light Sun;

        [Header("Features")]
        [Tooltip("Thick waterline, underwater fog, light shafts and drops on the lens")]
        public bool Show_Lens = true;
        [Tooltip("From below, see the real world refracted through the surface. Off = flat sky colour, cheaper")]
        public bool Show_Above = true;
        [Tooltip("Moving light on everything under the water")]
        public bool Show_Caustics = true;
        [Tooltip("Burst of air when the camera goes under")]
        public bool Show_Bubbles = true;
        [Tooltip("The water reflects what is on the screen. The rest comes from the reflection probes. Off = only the probes, cheaper")]
        public bool Screen_Reflections = true;
        [Tooltip("Half the triangles, for slower machines. The waves reach just as far. While playing, call Set_Optimized_Mesh")]
        public bool Optimized_Mesh = false;
        [Tooltip("What the capture of the world above can see")]
        public LayerMask Above_Layers = ~0;
        [Tooltip("Optional. Played when the camera goes under")]
        public AudioClip Enter_Sound;
        [Tooltip("Optional. Played when the camera comes out")]
        public AudioClip Exit_Sound;

        [Header("Presets, one per level of Intensity")]
        [Tooltip("Add your own at any place, but keep the three lists the same length")]
        public Material[] Surface_Levels;
        public Material[] Underside_Levels;
        public Material[] Lens_Levels;

        [Header("Parts")]
        public Material Caustics_Material;
        public Material Bubbles_Material;
        public Material Above_Depth_Material;
        [Tooltip("Large waters: it travels with the camera")]
        public Mesh Ocean_Mesh;
        public Mesh Ocean_Optimized_Mesh;
        [Tooltip("Waters under 25 metres: it stays in its place")]
        public Mesh Pool_Mesh;
        public Mesh Pool_Optimized_Mesh;
        public Mesh Bubbles_Mesh;

        /// <summary>Every water of the scene.</summary>
        public static IReadOnlyList<Vefects_Water> All => all;
        /// <summary>The first water of the scene.</summary>
        public static Vefects_Water Instance => all.Count > 0 ? all[0] : null;
        /// <summary>True while the main camera is inside the limits of this water, above or below the surface.</summary>
        public bool Is_Over { get; private set; }
        /// <summary>True while the main camera is under the water.</summary>
        public bool Is_Submerged { get; private set; }
        /// <summary>How deep the main camera is, in metres. Negative above the water.</summary>
        public float Eye_Depth { get; private set; }
        /// <summary>Intensity at this moment, while it eases towards Intensity.</summary>
        public float Current_Intensity { get; private set; }

        /// <summary>The Vefects_Water_Mask that calms this water. It sets it by itself.</summary>
        [System.NonSerialized] public Vefects_Water_Mask Mask;

        static readonly List<Vefects_Water> all = new List<Vefects_Water>();
        static readonly Plane[] frustum = new Plane[6];

        // Direction XY, length and height in cm. The same table lives in Vefects_Water_Core.hlsl: change both
        static readonly Vector4[] Wave_Table = { new Vector4(0.62f, 0.78f, 2600, 6), new Vector4(-0.88f, 0.47f, 1850, 5), new Vector4(0.97f, -0.24f, 1200, 4), new Vector4(0.20f, 0.98f, 825, 3.1f), new Vector4(-0.55f, -0.84f, 550, 2.2f), new Vector4(0.81f, 0.59f, 365, 1.5f), new Vector4(-0.35f, 0.94f, 245, 0.95f), new Vector4(0.94f, 0.34f, 165, 0.6f) };
        static readonly float[] Wave_Phase = { 0, 1.7f, 3.1f, 0.6f, 4.4f, 2.2f, 5.3f, 3.9f };

        const float Crossing = 0.15f;       // metres around the surface where the waterline is drawn
        const float Above_Fov = 146;        // the shader knows its tangent
        const int Above_Resolution = 1024;
        const float Pool_Limit = 25;        // metres: smaller waters use the pool mesh

        readonly Vector4[] ripples = new Vector4[8];        // centre XY in cm, age, size
        readonly Vector4[] ripples_now = new Vector4[8];    // centre XY in cm, age, strength at this moment
        int active_ripples;
        MaterialPropertyBlock block;                        // the state of this water for the shaders
        float water_time, wave_height = 1, wave_choppiness = 1, caustics_intensity = 1;
        float drops, dunk, seed, burst_age = 100, burst_surface;
        Vector3 camera_position, last_camera, burst_at, burst_speed, above_at = Vector3.one * 1e6f, above_position;
        bool above_ready;
        Material surface, underside, lens;
        Camera above; static readonly List<Camera> captures = new List<Camera>(); RenderTexture above_color, above_depth; RTHandle above_depth_handle;
        Water_Pass lens_pass, depth_pass; static Water_Pass caustics_pass; // the caustics of every water go together

        static class Id
        {
            public static readonly int Clock = Shader.PropertyToID("_VW_Clock"), Center = Shader.PropertyToID("_VW_Center"), Size = Shader.PropertyToID("_VW_Size"), Ripples = Shader.PropertyToID("_VW_Ripples"), Line = Shader.PropertyToID("_VW_Line"), Slope = Shader.PropertyToID("_VW_Slope"), Sun = Shader.PropertyToID("_VW_Sun"), Eye = Shader.PropertyToID("_VW_Eye"), Seed = Shader.PropertyToID("_VW_Seed"),
                Above_At = Shader.PropertyToID("_VW_Above_At"), Above_Color = Shader.PropertyToID("_VW_Above_Color"), Above_Depth = Shader.PropertyToID("_VW_Above_Depth"), Burst_At = Shader.PropertyToID("_VW_Burst_At"), Burst_Speed = Shader.PropertyToID("_VW_Burst_Speed"), Reflection = Shader.PropertyToID("_VW_Reflection"), Mask_Texture = Shader.PropertyToID("_VW_Mask_Texture"), Mask_At = Shader.PropertyToID("_VW_Mask_At"), Mask_Axes = Shader.PropertyToID("_VW_Mask_Axes"),
                Foam = Shader.PropertyToID("_FoamAmount"), Glow = Shader.PropertyToID("_GlowColor"), Scatter = Shader.PropertyToID("_ScatterColor"), Absorption = Shader.PropertyToID("_AbsorptionColor"), Deep = Shader.PropertyToID("_DeepColor"), Fog = Shader.PropertyToID("_UnderwaterColor"), Tint = Shader.PropertyToID("_UnderwaterTint"),
                Wave_Height = Shader.PropertyToID("_WaveHeight"), Wave_Scale = Shader.PropertyToID("_WaveScale"), Wave_Choppiness = Shader.PropertyToID("_WaveChoppiness"), Caustics = Shader.PropertyToID("_CausticsIntensity");
        }

        #region Use it

        /// <summary>Changes how rough the water is. Instant skips the blend.</summary>
        public void Set_Intensity(float level, bool instant = false)
        {
            Intensity = level;
            if (instant) { Current_Intensity = level; Apply_Intensity(); }
        }

        /// <summary>Applies Wave_Height, Wave_Scale, Foam and the colour after changing them from code.</summary>
        public void Refresh() => Apply_Intensity();

        /// <summary>Swaps the mesh of the water: On has half the triangles. For a quality menu.</summary>
        public void Set_Optimized_Mesh(bool on) => Optimized_Mesh = on;

        /// <summary>The water at this XZ. Null if there is none.</summary>
        public static Vefects_Water At(Vector3 point)
        {
            foreach (var water in all) if (water.Is_Inside(point)) return water; return null;
        }

        /// <summary>Throws a ring of ripples from this point. Size 1 is a person falling in, 0.2 a small object.</summary>
        public void Add_Ripple(Vector3 point, float size = 1)
        {
            // Small ripples too far away to be seen do not take a place
            if (size <= 0.3f && Vector3.Distance(point, camera_position) > 35) return;
            // There are eight: the weakest one makes room
            int index = 0; for (int i = 1; i < 8; i++) if (ripples_now[i].w < ripples_now[index].w) index = i;
            ripples[index] = ripples_now[index] = new Vector4(point.x * 100, point.z * 100, 0, size);
        }

        /// <summary>Height of the water at this XZ, with waves and ripples. Use it to float anything.</summary>
        public float Get_Water_Height(Vector3 point) => Get_Water_Height(point, out _);

        /// <summary>Height and tilt of the water at this XZ, with waves and ripples. Use it to float anything.</summary>
        public float Get_Water_Height(Vector3 point, out Vector3 normal)
        {
            // The waves also push sideways: find the water that is here now
            Vector2 p = new Vector2(point.x, point.z) * 100; float waves = Mask ? Mask.Sample(point) : 1;
            Sample_Waves(p, out Vector3 offset, out _);
            Sample_Waves(p - new Vector2(offset.x, offset.y) * waves, out offset, out Vector3 slope);
            normal = new Vector3(-slope.x * waves, Mathf.Max(1 - slope.z * wave_choppiness * waves, 0.35f), -slope.y * waves).normalized;
            return transform.position.y + (offset.z + Sample_Ripples(p)) * waves * 0.01f;
        }

        /// <summary>Is this XZ over the water?</summary>
        public bool Is_Inside(Vector3 point)
        {
            Vector3 d = Quaternion.Euler(0, -transform.eulerAngles.y, 0) * (point - transform.position);
            return Mathf.Abs(d.x) < Water_Size.x * 0.5f && Mathf.Abs(d.z) < Water_Size.y * 0.5f;
        }

        /// <summary>Is this point under the water, and how deep in metres?</summary>
        public bool Is_Underwater(Vector3 point, out float depth)
        {
            depth = Get_Water_Height(point) - point.y;
            return depth > 0 && depth < Water_Depth && Is_Inside(point);
        }

        #endregion

        void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this); block ??= new MaterialPropertyBlock();
            surface = Copy(Surface_Levels); underside = Copy(Underside_Levels); lens = Copy(Lens_Levels);
            lens_pass = new Water_Pass("Vefects Water Lens", RenderPassEvent.BeforeRenderingPostProcessing, true);
            caustics_pass ??= new Water_Pass("Vefects Water Caustics", RenderPassEvent.AfterRenderingSkybox, false);
            depth_pass = new Water_Pass("Vefects Water Above Depth", RenderPassEvent.AfterRenderingTransparents, false);
            Current_Intensity = Intensity; Apply_Intensity(); above_ready = false; above_at = Vector3.one * 1e6f;
            Camera main = Camera.main; if (main) last_camera = camera_position = main.transform.position;
            RenderPipelineManager.beginCameraRendering += Begin_Camera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin_Camera;
            all.Remove(this); Is_Over = Is_Submerged = false;
            Remove(surface); Remove(underside); Remove(lens); if (above) { captures.Remove(above); Remove(above.gameObject); }
            above_depth_handle?.Release(); above_depth_handle = null;
            if (above_color) { above_color.Release(); Remove(above_color); } if (above_depth) { above_depth.Release(); Remove(above_depth); }
            if (all.Count == 0) { Shader.SetGlobalVector(Id.Clock, Vector4.zero); Shader.SetGlobalVector(Id.Line, Vector4.zero); Shader.SetGlobalVector(Id.Eye, Vector4.zero); }
        }

        static Material Copy(Material[] levels) => levels != null && levels.Length > 0 && levels[0] ? new Material(levels[0]) { hideFlags = HideFlags.HideAndDontSave } : null;
        static void Remove(Object o) { if (!o) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void OnValidate() { if (isActiveAndEnabled && surface && !Application.isPlaying) { Current_Intensity = Intensity; Apply_Intensity(); } }

        // Everything the water does, in order. After every script that moves the camera
        void LateUpdate()
        {
            if (!surface || !underside || !lens) return;
            if (!Application.isPlaying) { above_at = Vector3.one * 1e6f; Capture_Above(); return; }
            float delta = Time.deltaTime; water_time += delta * Time_Scale;
            if (Mathf.Abs(Current_Intensity - Intensity) > 0.0005f) { Current_Intensity = Mathf.MoveTowards(Current_Intensity, Intensity, delta * Blend_Speed); Apply_Intensity(); }
            Update_Ripples(delta); Update_Camera(delta); Capture_Above();
        }

        /// <summary>Blends the two nearest presets.</summary>
        void Apply_Intensity()
        {
            if (!surface || !underside || !lens) return;
            int last = Mathf.Min(Surface_Levels.Length, Underside_Levels.Length, Lens_Levels.Length) - 1; float level = Mathf.Clamp(Current_Intensity, 0, last); int a = Mathf.FloorToInt(level), b = Mathf.Min(a + 1, last); float t = level - a;
            surface.Lerp(Surface_Levels[a], Surface_Levels[b], t); underside.Lerp(Underside_Levels[a], Underside_Levels[b], t); lens.Lerp(Lens_Levels[a], Lens_Levels[b], t);
            surface.SetFloat(Id.Wave_Scale, Wave_Scale); underside.SetFloat(Id.Wave_Scale, Wave_Scale);
            // What the rest of the script needs to know
            wave_height = surface.GetFloat(Id.Wave_Height) * Wave_Height; surface.SetFloat(Id.Wave_Height, wave_height); underside.SetFloat(Id.Wave_Height, wave_height); surface.SetFloat(Id.Foam, Mathf.Min(surface.GetFloat(Id.Foam) + Foam, 1));
            if (Custom_Color) Apply_Color();
            wave_choppiness = surface.GetFloat(Id.Wave_Choppiness); caustics_intensity = lens.GetFloat(Id.Caustics);
        }

        /// <summary>One colour for everything: what the water gives back, what it eats and the fog underwater.</summary>
        void Apply_Color()
        {
            Color c = Water_Color; float Eats(float v) => Mathf.Max(3.6f - v * 3.2f, 0.25f);
            surface.SetColor(Id.Glow, c); surface.SetColor(Id.Scatter, c * 0.35f); surface.SetColor(Id.Absorption, new Color(Eats(c.r), Eats(c.g), Eats(c.b), 0));
            underside.SetColor(Id.Deep, c * 0.22f); lens.SetColor(Id.Fog, c * 0.5f); lens.SetColor(Id.Tint, Color.LerpUnclamped(Color.white, c, 0.5f));
        }

        /// <summary>Each ripple grows quickly, spreads and fades.</summary>
        void Update_Ripples(float delta)
        {
            active_ripples = 0;
            for (int i = 0; i < 8; i++)
            {
                Vector4 r = ripples[i]; if (r.w <= 0) { ripples_now[i].w = 0; continue; }
                r.z += delta; if (r.z >= 11.5f) r.w = 0; ripples[i] = r;
                r.w *= Ripple_Strength * 0.24f * Mathf.Clamp01(r.z / 0.7f) * Mathf.InverseLerp(11.5f, 6, r.z) * Mathf.Exp(r.z * -0.12f); ripples_now[i] = r; active_ripples++;
            }
        }

        /// <summary>Is the main camera above, below or right at the surface?</summary>
        void Update_Camera(float delta)
        {
            // The splash of going under and the drops of coming out dry on their own
            dunk = Mathf.Max(dunk - delta / 1.35f, 0); drops = Mathf.Max(drops - delta / 3.6f, 0); burst_age += delta;
            Camera main = Camera.main; if (!main) return;
            camera_position = main.transform.position; float height = Get_Water_Height(camera_position); Eye_Depth = height - camera_position.y;
            Is_Over = Is_Inside(camera_position) && Eye_Depth < Water_Depth; bool under = Is_Over && Eye_Depth > 0;
            if (under && !Is_Submerged)
            {
                Is_Submerged = true; dunk = 1; Add_Ripple(camera_position, 1);
                // The air you drag down with you starts with the speed of the camera
                Vector3 v = (camera_position - last_camera) / Mathf.Max(delta, 0.001f); burst_age = 0; burst_at = camera_position; burst_surface = height; burst_speed = v.normalized * Mathf.Clamp(v.magnitude, 1, 6);
                if (Enter_Sound) AudioSource.PlayClipAtPoint(Enter_Sound, camera_position);
            }
            else if (!under && Is_Submerged)
            {
                Is_Submerged = false; drops = 1; seed = Random.Range(0f, 50f); Add_Ripple(camera_position, 0.6f);
                if (Exit_Sound) AudioSource.PlayClipAtPoint(Exit_Sound, camera_position);
            }
            last_camera = camera_position;
        }

        /// <summary>The world above the water, for the window you see from below. Only when the camera has moved enough.</summary>
        void Capture_Above()
        {
            Camera main = Camera.main; if (!Show_Above || !main || !Above_Depth_Material) { above_ready &= Show_Above; return; }
            Vector3 at = main.transform.position; float height = Get_Water_Height(at);
            if (!Is_Inside(at) || height - at.y < -0.6f || height - at.y > Water_Depth || (above_ready && Vector3.Distance(at, above_at) < 3.5f)) return;
            if (!above) Create_Above();
            above_at = at; above_position = new Vector3(at.x, height + 0.4f, at.z); above.transform.SetPositionAndRotation(above_position, Quaternion.LookRotation(Vector3.up, Vector3.right));
            above.cullingMask = Above_Layers; above.farClipPlane = Mathf.Max(main.farClipPlane, 300); above.clearFlags = main.clearFlags; above.backgroundColor = main.backgroundColor;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = above_color };
            if (RenderPipeline.SupportsRenderRequest(above, request)) { RenderPipeline.SubmitRenderRequest(above, request); above_ready = true; }
        }

        void Create_Above()
        {
            var go = new GameObject("Vefects Water Above") { hideFlags = HideFlags.HideAndDontSave }; above = go.AddComponent<Camera>(); above.enabled = false; captures.Add(above); above.fieldOfView = Above_Fov; above.aspect = 1; above.nearClipPlane = 0.05f; above.allowMSAA = false;
            var data = above.GetUniversalAdditionalCameraData(); data.renderShadows = false; data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None;
            above_color = new RenderTexture(Above_Resolution, Above_Resolution, 24, RenderTextureFormat.ARGBHalf) { name = "Vefects Water Above Color", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; above_color.Create();
            above_depth = new RenderTexture(Above_Resolution, Above_Resolution, 0, RenderTextureFormat.RFloat) { name = "Vefects Water Above Depth", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point }; above_depth.Create();
            above_depth_handle = RTHandles.Alloc(above_depth);
        }

        #region Drawing

        /// <summary>Draws the water for each camera, always with the fine part of the mesh under it.</summary>
        void Begin_Camera(ScriptableRenderContext context, Camera camera)
        {
            if (!surface || !underside || !lens || !Ocean_Mesh || !Pool_Mesh) return;
            if (camera == above) { depth_pass.Setup(Above_Depth_Material, Water_Pass.Quad(), Screen_Quad(camera), null, null, above_depth_handle); camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(depth_pass); return; }
            if (captures.Contains(camera)) return;
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            if ((camera.cullingMask & (1 << gameObject.layer)) == 0) return;

            Camera main = Camera.main; bool is_main = Application.isPlaying && camera == main;
            #if UNITY_EDITOR
            if (!Application.isPlaying) water_time = (float)(UnityEditor.EditorApplication.timeSinceStartup % 3600) * Time_Scale;
            #endif

            // The water at this camera
            Vector3 eye = camera.transform.position, center = transform.position; float height = Get_Water_Height(eye, out Vector3 up), depth = height - eye.y; bool over = Is_Inside(eye) && depth < Water_Depth;
            bool under = is_main ? Is_Submerged : over && depth > 0, crossing = over && Mathf.Abs(depth) < Crossing && !camera.orthographic, line = crossing && Show_Lens, wet = is_main && drops > 0;

            // Out of sight: nothing to draw
            float side = Mathf.Max(Water_Size.x, Water_Size.y) * 1.42f, high = 1 + wave_height * 0.25f; GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            Bounds bounds = new Bounds(center, new Vector3(side, high * 2, side)), box = new Bounds(center + Vector3.up * (4.5f - Water_Depth * 0.5f), new Vector3(side + 0.6f, Water_Depth + 9, side + 0.6f));
            bool seen = GeometryUtility.TestPlanesAABB(frustum, bounds), lit = GeometryUtility.TestPlanesAABB(frustum, box); if (!over && !wet && !seen && !lit) return;
            Send_State(depth, up, under, line, is_main, over || Instance == this && !(is_main && Any_Over()));

            // Only the face that can be seen. A large mesh travels with the camera in steps of one vertex; the waves stay where they are. A small one stays with the object
            bool pool = Mathf.Max(Water_Size.x, Water_Size.y) < Pool_Limit; Mesh mesh = pool ? Optimized_Mesh && Pool_Optimized_Mesh ? Pool_Optimized_Mesh : Pool_Mesh : Optimized_Mesh && Ocean_Optimized_Mesh ? Ocean_Optimized_Mesh : Ocean_Mesh;
            Quaternion turn = Quaternion.Euler(0, transform.eulerAngles.y, 0); Matrix4x4 spot = pool ? Matrix4x4.TRS(center, turn, new Vector3(Water_Size.x + 6, 1, Water_Size.y + 6)) : Matrix4x4.Translate(new Vector3(Mathf.Round(eye.x / 0.15f) * 0.15f, center.y, Mathf.Round(eye.z / 0.15f) * 0.15f));
            if (seen && (crossing || !under)) Draw(surface, mesh, spot, bounds, camera);
            if (seen && (crossing || under)) Draw(underside, mesh, spot, bounds, camera);
            if (Show_Bubbles && burst_age < 5 && Bubbles_Material && Bubbles_Mesh) Draw(Bubbles_Material, Bubbles_Mesh, Matrix4x4.Translate(burst_at), new Bounds(burst_at, Vector3.one * 12), camera);

            var renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer; if (renderer == null || camera.orthographic) return;
            // Caustics: a box of light from the floor to a bit above the surface
            if (lit && Show_Caustics && Caustics_Material && caustics_intensity > 0.001f) { if (caustics_pass.Add(camera, Caustics_Material, Matrix4x4.TRS(box.center, turn, new Vector3(Water_Size.x + 0.4f, Water_Depth + 9, Water_Size.y + 0.4f)), block)) renderer.EnqueuePass(caustics_pass); }
            if (Show_Lens && (under || line || wet)) { lens_pass.Setup(lens, Water_Pass.Quad(), Screen_Quad(camera), block, "_VW_Scene_Color", null); renderer.EnqueuePass(lens_pass); }
        }

        static bool Any_Over() { foreach (var water in all) if (water.Is_Over) return true; return false; }

        void Draw(Material material, Mesh mesh, Matrix4x4 matrix, Bounds bounds, Camera camera)
        {
            Graphics.RenderMesh(new RenderParams(material) { camera = camera, matProps = block, layer = gameObject.layer, worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes, lightProbeUsage = LightProbeUsage.Off }, mesh, 0, matrix);
        }

        /// <summary>What the shaders need to know about this water. With shared, also as globals: for your own shaders.</summary>
        void Send_State(float depth, Vector3 up, bool under, bool line, bool is_main, bool shared)
        {
            void Set(int id, Vector4 value) { block.SetVector(id, value); if (shared) Shader.SetGlobalVector(id, value); }
            void Set_Texture(int id, Texture value) { block.SetTexture(id, value); if (shared) Shader.SetGlobalTexture(id, value); }
            Vector3 c = transform.position * 100; float yaw = -transform.eulerAngles.y * Mathf.Deg2Rad; Vector2 sun = new Vector2(0.42f, 0.63f);
            if (Sun) { Vector3 f = Sun.transform.forward; sun = new Vector2(f.x, f.z) / Mathf.Max(-f.y, 0.2f); }
            Set(Id.Clock, new Vector4(water_time, 1)); Set(Id.Center, new Vector4(c.x, c.z, c.y)); Set(Id.Size, new Vector4(Water_Size.x * 50, Water_Size.y * 50, Mathf.Cos(yaw), Mathf.Sin(yaw)));
            block.SetVectorArray(Id.Ripples, ripples_now); if (shared) Shader.SetGlobalVectorArray(Id.Ripples, ripples_now);
            Set(Id.Line, new Vector4(line ? 1 : 0, depth * 100, 1)); Set(Id.Slope, new Vector4(-up.x / up.y, -up.z / up.y)); Set(Id.Sun, new Vector4(sun.x, sun.y, caustics_intensity));
            Set(Id.Eye, new Vector4(under ? 1 : 0, 1 - Mathf.InverseLerp(5, 14, Mathf.Abs(depth) * 100), is_main ? drops : 0, is_main ? dunk : 0)); Set(Id.Seed, new Vector4(seed, 0)); Color tint = Reflection_Color.linear; Set(Id.Reflection, new Vector4(Screen_Reflections ? 1 : 0, tint.r, tint.g, tint.b));
            Set(Id.Above_At, new Vector4(above_position.x * 100, above_position.z * 100, above_position.y * 100, Show_Above && above_ready ? 1 : 0)); if (above_color) { Set_Texture(Id.Above_Color, above_color); Set_Texture(Id.Above_Depth, above_depth); }
            Set(Id.Burst_At, new Vector4(burst_at.x * 100, burst_at.z * 100, burst_at.y * 100, burst_age)); Set(Id.Burst_Speed, new Vector4(burst_speed.x * 100, burst_speed.z * 100, burst_speed.y * 100, burst_surface * 100));
            if (Mask && Mask.Texture) { Set_Texture(Id.Mask_Texture, Mask.Texture); Set(Id.Mask_At, Mask.Place); Set(Id.Mask_Axes, Mask.Axes); } else Set(Id.Mask_At, Vector4.zero);
        }

        /// <summary>A quad just behind the near plane that fills the view.</summary>
        static Matrix4x4 Screen_Quad(Camera camera)
        {
            float d = camera.nearClipPlane * 1.5f + 0.01f, h = 2.04f * d * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad); Transform t = camera.transform;
            return Matrix4x4.TRS(t.position + t.forward * d, t.rotation, new Vector3(h * camera.aspect, h, 1));
        }

        #endregion

        /// <summary>The same eight waves as the shader. Offset and slope in cm, Z up.</summary>
        void Sample_Waves(Vector2 p, out Vector3 offset, out Vector3 slope)
        {
            offset = slope = Vector3.zero;
            for (int i = 0; i < 8; i++)
            {
                Vector4 w = Wave_Table[i]; float k = 6.2831853f / (w.z * Wave_Scale), phase = k * (w.x * p.x + w.y * p.y) - Mathf.Sqrt(980 * k) * 0.72f * water_time + Wave_Phase[i], a = w.w * wave_height, s = Mathf.Sin(phase) * a, c = Mathf.Cos(phase) * a;
                offset += new Vector3(w.x * c * wave_choppiness, w.y * c * wave_choppiness, s); slope += new Vector3(w.x * c, w.y * c, s) * k;
            }
        }

        float Sample_Ripples(Vector2 p)
        {
            float sum = 0; if (active_ripples == 0) return 0;
            for (int i = 0; i < 8; i++)
            {
                Vector4 r = ripples_now[i]; if (r.w <= 0.0005f) continue;
                float d = Vector2.Distance(p, r), front = d - r.z * 230, length = 34 + r.z * 2.5f, width = front / (130 + r.z * 55); sum -= Mathf.Cos(front / length) * length * Mathf.Exp(-width * width) * r.w / (1 + d * 0.0012f);
            }
            return sum;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0, transform.eulerAngles.y, 0), Vector3.one); Gizmos.color = new Color(0.1f, 0.9f, 1); Gizmos.DrawWireCube(Vector3.down * Water_Depth * 0.5f, new Vector3(Water_Size.x, Water_Depth, Water_Size.y));
        }
    }
}
