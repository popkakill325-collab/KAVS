using System;
using System.Collections.Generic;
using UnityEngine;

namespace HardArtcore.ShoreLine
{
    /// <summary>
    /// Put this on every water object. It samples the same displacement model as the shader (Gerstner or KAVS noise),
    /// keeps renderer bounds large enough for waves, and in Ocean Mode makes the water mesh
    /// follow the camera. Add-ons find water through <see cref="Active"/>.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("HardArtcore/ShoreLine/Water Surface")]
    public class WaterSurface : MonoBehaviour
    {
        static readonly List<WaterSurface> active = new List<WaterSurface>();

        /// <summary>All enabled water surfaces.</summary>
        public static IReadOnlyList<WaterSurface> Active => active;

        /// <summary>
        /// The active water whose renderer covers <paramref name="positionWS"/> on XZ; where several overlap, the one
        /// whose surface is nearest in height. Outside all of them, the nearest Ocean Mode water (it reaches
        /// everywhere), else null.
        /// </summary>
        public static WaterSurface Find(Vector3 positionWS)
        {
            WaterSurface best = null, ocean = null;
            float bestDy = float.MaxValue, oceanDy = float.MaxValue;
            for (int i = 0; i < active.Count; i++)
            {
                var w = active[i];
                float dy = Mathf.Abs(positionWS.y - w.transform.position.y);
                if (w.oceanMode && dy < oceanDy) { ocean = w; oceanDy = dy; }
                if (!w.TryGetComponent<Renderer>(out var r)) continue;
                var b = r.bounds;
                if (positionWS.x >= b.min.x && positionWS.x <= b.max.x && positionWS.z >= b.min.z && positionWS.z <= b.max.z &&
                    dy < bestDy) { best = w; bestDy = dy; }
            }
            return best != null ? best : ocean;
        }

        [Tooltip("Moves the water mesh with the camera (snapped to the grid step, so waves don't slide). " +
                 "Use with an ocean mesh from Tools > HardArtcore > ShoreLine > Create Water Mesh.")]
        [SerializeField] bool oceanMode;

        [Tooltip("Camera to follow in Ocean Mode. Empty = Camera.main.")]
        [SerializeField] Camera followCamera;

        [Tooltip("Asset: use the mesh on the Mesh Filter, as always. Generated: build the ocean mesh from Wave Distance, no mesh asset " +
                 "needed (the assigned mesh is kept for switching back).")]
        [SerializeField] MeshSource meshSource;

        [Tooltip("How far a Generated ocean carries waves. Auto = Short on mobile, Long elsewhere.")]
        [SerializeField] WaveDistance waveDistance;

        // The mesh that was on the Mesh Filter before Generated took over; the generated one is never saved.
        [SerializeField, HideInInspector] Mesh assetMesh;

        readonly Vector4[] waves = new Vector4[4];
        int waveCount;
        float waveSpeed;
        bool noiseWaves;
        KAVSWaveStyle waveStyle; // KAVS ocean wind drift and gusts, read from the material like the waves
        Vector4 wavePhase;
        float maxAmplitude;
        // ponytail: fixed guess at ripple/wake height; let sources report their max if add-ons go taller.
        const float SurfaceEffectsAllowance = 1f; // meters, up and down
        const float SkirtSize = 4000f; // meters, like the demos' ocean mesh
        float dampingDepth; // 0 = Shallow Water Damping off
        SurfaceContribution[] contributions = Array.Empty<SurfaceContribution>(); // SampleSurface scratch, grown on demand
        static readonly HashSet<WaterEffectSource> loggedSources = new HashSet<WaterEffectSource>(); // sources whose exception was logged

        public bool OceanMode { get => oceanMode; set => oceanMode = value; }
        public Camera FollowCamera { get => followCamera; set => followCamera = value; }

        /// <summary>Where the mesh comes from. Generated builds a graded ocean mesh from <see cref="WaveDistance"/> and keeps the assigned one to restore.</summary>
        public MeshSource MeshSource { get => meshSource; set { meshSource = value; ApplyMesh(); } }

        /// <summary>How far a Generated ocean carries waves.</summary>
        public WaveDistance WaveDistance { get => waveDistance; set { waveDistance = value; ApplyMesh(); } }

        /// <summary><see cref="WaveDistance"/> with Auto resolved for this platform.</summary>
        public WaveDistance ResolvedWaveDistance => OceanLevels.Resolve(waveDistance, Application.isMobilePlatform);

        /// <summary>Vertices of the generated mesh, 0 while Mesh Source is Asset.</summary>
        public int GeneratedVertexCount => generated != null ? generated.vertexCount : 0;

        public Material Material => TryGetComponent<MeshRenderer>(out var r) ? r.sharedMaterial : null;

        /// <summary>Spacing of the inner grid, read from the mesh (WaterMeshBuilder layout). 0 if unknown.</summary>
        public float GridStep { get; private set; }

        /// <summary>Half-size of the inner grid, read from the mesh (WaterMeshBuilder layout). 0 if unknown.</summary>
        public float InnerHalfSize { get; private set; }

        /// <summary>
        /// Ocean Mode only: true when wave displacement fades out inside the fine inner grid. The long ring quads
        /// can't carry wave shape, and the snapped camera can sit up to half a grid step off-center.
        /// </summary>
        public bool WaveFadeFitsGrid
        {
            get
            {
                var m = Material;
                if (!oceanMode || meshSource == MeshSource.Generated || m == null || !m.HasProperty("_WaveFadeEnd")) return true;
                return m.GetFloat("_WaveFadeEnd") <= WaveFadeLimit;
            }
        }

        /// <summary>
        /// Ocean Mode: the largest Wave Fade End that keeps waves on the fine inner grid (half its size minus half a
        /// step, since the snapped camera can sit that far off-center). 0 or less when the mesh has no ocean layout.
        /// </summary>
        public float WaveFadeLimit => InnerHalfSize - GridStep * 0.5f;

        ReadOnlySpan<Vector4> Waves => new ReadOnlySpan<Vector4>(waves, 0, waveCount);

        void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
            ApplyMesh(); // also after a domain reload: the generated mesh doesn't survive it
            RefreshWaveCache();
        }

        void OnDisable()
        {
            active.Remove(this);
            // Edit mode: a domain reload disables every component first, and the generated mesh doesn't survive it, so release it
            // here or it is left behind. In play mode a disable/enable pair keeps the mesh (rebuilding it is a hitch); OnDestroy frees it.
            if (!Application.isPlaying && generated != null) ReleaseGenerated();
        }

        void OnDestroy()
        {
            if (generated != null) ReleaseGenerated();
        }

        void OnValidate()
        {
            RefreshWaveCache();
#if UNITY_EDITOR
            // Assigning a mesh isn't allowed from OnValidate: apply an inspector edit on the next editor tick.
            // (update, not delayCall: that one doesn't run while the Editor is unfocused.)
            UnityEditor.EditorApplication.update -= ApplyMeshOnTick;
            UnityEditor.EditorApplication.update += ApplyMeshOnTick;
#endif
        }

#if UNITY_EDITOR
        void ApplyMeshOnTick()
        {
            UnityEditor.EditorApplication.update -= ApplyMeshOnTick;
            if (this != null) ApplyMesh();
        }
#endif

        // Mesh Source = Generated: the HideAndDontSave mesh for the resolved level, rebuilt only when that changes.
        Mesh generated;
        OceanLayout layout;
        WaveDistance generatedLevel;
        MaterialPropertyBlock block;
        float snapStep;
        static readonly int OceanLodId = Shader.PropertyToID("_HAW_OceanLod");
        static readonly int OceanRings0Id = Shader.PropertyToID("_HAW_OceanRings0");
        static readonly int OceanRings1Id = Shader.PropertyToID("_HAW_OceanRings1");
        static readonly int OceanGeneratedId = Shader.PropertyToID("_HAW_OceanGenerated");
        static readonly int OceanLodCenterId = Shader.PropertyToID("_HAW_OceanLodCenter");

        void ApplyMesh()
        {
            if (!isActiveAndEnabled || !TryGetComponent<MeshFilter>(out var f)) return;
            if (meshSource != MeshSource.Generated)
            {
                if (generated == null) return;
                ReleaseGenerated();
                RefreshWaveCache();
                return;
            }
            var level = ResolvedWaveDistance;
            if (generated != null && level == generatedLevel && f.sharedMesh == generated) return;
            // After a scene load the filter is empty and assetMesh already holds the asset. A copy (Ctrl+D, Instantiate) arrives
            // holding its source's generated mesh: never stash a mesh that can't be saved.
            if (f.sharedMesh != null && f.sharedMesh != generated && (f.sharedMesh.hideFlags & HideFlags.DontSave) == 0)
                assetMesh = f.sharedMesh;
            DestroyMesh(generated);
            layout = OceanLevels.Layout(level);
            generatedLevel = level;
            generated = WaterMeshBuilder.BuildClipmap(layout, SkirtSize);
            generated.hideFlags = HideFlags.HideAndDontSave;
            // Nothing reads it back on the CPU (the layout is known), so in play mode keep only the GPU copy (~14 MB on Long).
            // Edit mode keeps it readable for tools and tests.
            if (Application.isPlaying) generated.UploadMeshData(true);
            f.sharedMesh = generated;
            SetOceanConstants();
            RefreshWaveCache();
        }

        void ReleaseGenerated()
        {
            // Put the asset back over our own mesh only, never over a mesh someone else assigned. With nothing stashed (a demo
            // ocean) the filter is emptied: better than a reference to the mesh destroyed below.
            if (TryGetComponent<MeshFilter>(out var f) && f.sharedMesh == generated) f.sharedMesh = assetMesh;
            DestroyMesh(generated);
            generated = null;
            layout = null;
            SetOceanConstants();
        }

        static void DestroyMesh(Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) Destroy(m);
            else DestroyImmediate(m);
        }

        // Per-renderer constants for the shader. A block is only ever set once Generated was used: Asset water keeps the SRP Batcher.
        void SetOceanConstants()
        {
            if (!TryGetComponent<MeshRenderer>(out var r)) return;
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block); // keep what others set
            block.SetFloat(OceanGeneratedId, generated != null ? 1f : 0f);
            if (generated != null)
            {
                var h = layout.HalfSizes;
                float H(int i) => i < h.Length ? h[i] : 0f;
                block.SetVector(OceanLodId, new Vector4(layout.FineSpacing, layout.MaxOffset, layout.Rings, 0f));
                block.SetVector(OceanRings0Id, new Vector4(H(0), H(1), H(2), H(3)));
                block.SetVector(OceanRings1Id, new Vector4(H(4), H(5), H(6), H(7)));
                block.SetVector(OceanLodCenterId, Application.isPlaying && lodCenter.HasValue ? lodCenter.Value : transform.position);
            }
            r.SetPropertyBlock(block);
        }

        // Where the rings fade the waves from: the camera the ocean follows (play mode, moves smoothly, so snaps don't show), else
        // the ocean's own centre. Never the camera drawing it: a Scene view or extra camera away from the centre would end the
        // waves at a hard line.
        Vector3? lodCenter;

        void SetLodCenter(Vector3 center)
        {
            lodCenter = center;
            if (generated == null || !TryGetComponent<MeshRenderer>(out var r)) return;
            r.GetPropertyBlock(block);
            block.SetVector(OceanLodCenterId, center);
            r.SetPropertyBlock(block);
        }

        /// <summary>
        /// Re-reads wave settings and the mesh layout. Called automatically on enable and inspector edits;
        /// call it yourself after changing the water material from code at runtime. A generated ocean's shader values are
        /// set again too, in case a script replaced the renderer's property block.
        /// </summary>
        public void RefreshWaveCache()
        {
            if (generated != null) SetOceanConstants();
            var m = Material;
            waveCount = 0;
            waveSpeed = 0f;
            wavePhase = Vector4.zero;
            dampingDepth = 0f;
            noiseWaves = m != null && m.IsKeywordEnabled("_KAVS_NOISE_WAVES");
            waveStyle = default;
            if (noiseWaves && m.HasProperty("_KavsWind") && m.HasProperty("_KavsDrift") && m.HasProperty("_KavsGust"))
            {
                Vector4 wind = m.GetVector("_KavsWind");
                waveStyle = new KAVSWaveStyle(wind.x, wind.y, m.GetFloat("_KavsDrift"), m.GetFloat("_KavsGust"),
                    m.HasProperty("_KavsChop") ? m.GetFloat("_KavsChop") : 0f);
            }
            if (m != null && m.IsKeywordEnabled("_HAW_WAVES"))
            {
                waveCount = Mathf.Clamp((int)m.GetFloat("_WaveCount"), 0, 4);
                waves[0] = m.GetVector("_WaveA");
                waves[1] = m.GetVector("_WaveB");
                waves[2] = m.GetVector("_WaveC");
                waves[3] = m.GetVector("_WaveD");
                waveSpeed = m.GetFloat("_WaveSpeed");
                if (m.HasProperty("_WavePhase")) wavePhase = m.GetVector("_WavePhase");
                if (m.IsKeywordEnabled("_HAW_WAVE_DAMPING") && m.HasProperty("_WaveDampingDepth"))
                    dampingDepth = Mathf.Max(m.GetFloat("_WaveDampingDepth"), 1e-3f);
            }
            maxAmplitude = noiseWaves ? KAVSNoiseWaves.MaxAmplitude(Waves) * waveStyle.MaxHeightScale : GerstnerWaves.MaxAmplitude(Waves);
            ReadMeshLayout();
            UpdateBounds();
        }

        /// <summary>
        /// World height of the water surface above <paramref name="positionWS"/> (its Y is ignored). Matches the
        /// shader's waves; ignores the distance fade, Shallow Water Damping (see the overload with water depth) and
        /// add-on surface effects (GPU only).
        /// </summary>
        public float SampleHeight(Vector3 positionWS) => noiseWaves
            ? KAVSNoiseWaves.SampleHeight(positionWS, Waves, waveSpeed, ShaderTime, transform.position.y, 1f, out _, wavePhase, waveStyle)
            : GerstnerWaves.SampleHeight(positionWS, Waves, waveSpeed, ShaderTime, transform.position.y, 1f, wavePhase);

        /// <summary>
        /// Like <see cref="SampleHeight(Vector3)"/>, plus Shallow Water Damping when the material uses it: pass the water depth
        /// (m) at this point, e.g. from a raycast down to your terrain. The GPU reads depth from the camera depth texture,
        /// which the CPU can't see, so <see cref="SampleHeight(Vector3)"/> alone returns undamped waves.
        /// </summary>
        public float SampleHeight(Vector3 positionWS, float waterDepth) => noiseWaves
            ? KAVSNoiseWaves.SampleHeight(positionWS, Waves, waveSpeed, ShaderTime, transform.position.y,
                dampingDepth > 0f ? GerstnerWaves.ShallowWaterDamping(waterDepth, dampingDepth) : 1f, out _, wavePhase, waveStyle)
            : GerstnerWaves.SampleHeight(positionWS, Waves, waveSpeed, ShaderTime, transform.position.y,
                dampingDepth > 0f ? GerstnerWaves.ShallowWaterDamping(waterDepth, dampingDepth) : 1f, wavePhase);

        /// <summary>
        /// The water at each of <paramref name="positionsWS"/> right now (Y is ignored): waves plus every registered
        /// effect source (wakes, ripples...), nothing ignored, no Shallow Water Damping. Needs no allocation; see the
        /// full overload.
        /// </summary>
        public void SampleSurface(ReadOnlySpan<Vector3> positionsWS, Span<WaterSample> results) =>
            SampleSurface(positionsWS, default, results, new SurfaceQuery(null, ShaderTime));

        /// <summary>
        /// The water at each of <paramref name="positionsWS"/> (Y is ignored): the waves at <c>query.Time</c> plus the sum
        /// of every registered effect source's <see cref="WaterEffectSource.AddSurface"/>, which skips what
        /// <c>query.Ignore</c> owns. Effects don't depend on any camera. <paramref name="waterDepths"/> is empty (no
        /// damping) or one depth per position: Shallow Water Damping scales the waves only, like the shader, which
        /// adds effect height undamped. A source that throws is skipped, and logged the first time. Allocates only on a larger batch
        /// than before.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="results"/> is shorter than <paramref name="positionsWS"/>, or
        /// <paramref name="waterDepths"/> is neither empty nor as long as it.</exception>
        public void SampleSurface(ReadOnlySpan<Vector3> positionsWS, ReadOnlySpan<float> waterDepths, Span<WaterSample> results,
            in SurfaceQuery query)
        {
            int n = positionsWS.Length;
            if (results.Length < n) throw new ArgumentException("results is shorter than positionsWS", nameof(results));
            if (waterDepths.Length != 0 && waterDepths.Length != n)
                throw new ArgumentException("waterDepths must be empty or have one depth per position", nameof(waterDepths));

            if (contributions.Length < n) contributions = new SurfaceContribution[n];
            var added = new Span<SurfaceContribution>(contributions, 0, n);
            added.Clear();
            var sources = WaterEffects.Sources;
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                if (source == null) continue;
                try { source.AddSurface(positionsWS, added, query); }
                catch (Exception e) // one broken add-on must not break the rest
                {
                    if (loggedSources.Add(source)) Debug.LogException(e, source); // once: it would throw every body, every step
                }
            }

            float baseHeight = transform.position.y;
            for (int i = 0; i < n; i++)
            {
                float damping = waterDepths.Length > 0 && dampingDepth > 0f ? GerstnerWaves.ShallowWaterDamping(waterDepths[i], dampingDepth) : 1f;
                Vector2 slope;
                float height = noiseWaves
                    ? KAVSNoiseWaves.SampleHeight(positionsWS[i], Waves, waveSpeed, query.Time, baseHeight, damping, out slope, wavePhase, waveStyle)
                    : GerstnerWaves.SampleHeight(positionsWS[i], Waves, waveSpeed, query.Time, baseHeight, damping, out slope, wavePhase);
                slope += added[i].Slope;
                results[i] = new WaterSample
                {
                    Height = height + added[i].Height,
                    Normal = new Vector3(-slope.x, 1f, -slope.y).normalized,
                    Flow = added[i].Flow,
                };
            }
        }

        /// <summary>The clock URP feeds into the shader's _Time.y (Time.time in play mode and players,
        /// Time.realtimeSinceStartup in edit mode). CPU wave queries must use this to stay in phase.</summary>
        public static float ShaderTime
        {
            get
            {
#if UNITY_EDITOR
                return Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
#else
                return Time.time;
#endif
            }
        }

        /// <summary>Camera position snapped to the grid step on XZ, at height <paramref name="y"/>.</summary>
        public static Vector3 SnapToGrid(Vector3 cameraPos, float spacing, float y) =>
            new Vector3(Mathf.Round(cameraPos.x / spacing) * spacing, y, Mathf.Round(cameraPos.z / spacing) * spacing);

        void LateUpdate()
        {
            // Only in play mode: moving the transform in edit mode would dirty the scene every frame.
            if (!oceanMode || !Application.isPlaying || snapStep <= 0f) return;
            var cam = followCamera != null ? followCamera : Camera.main;
            if (cam == null) return;
            var cameraPos = cam.transform.position;
            Follow(cameraPos);
            SetLodCenter(cameraPos);
        }

        void Follow(Vector3 cameraPos) => transform.position = SnapToGrid(cameraPos, snapStep, transform.position.y);

#if UNITY_EDITOR
        // Editor only: pick up material/mesh edits made outside this component's inspector (cheap: 4 vectors).
        void Update()
        {
            if (!Application.isPlaying) RefreshWaveCache();
        }
#endif

        Mesh layoutMesh;
        float localGridStep, localInnerHalfSize;

        void ReadMeshLayout()
        {
            var mesh = TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
            if (mesh != layoutMesh)
            {
                layoutMesh = mesh;
                localGridStep = localInnerHalfSize = 0f;
                if (generated != null && mesh == generated)
                {
                    // Our own mesh: the layout says it, no vertex readback (it may not be readable).
                    localGridStep = layout.FineSpacing;
                    localInnerHalfSize = layout.HalfSizes[0];
                }
                else if (mesh != null && mesh.vertexCount >= 2 && mesh.isReadable)
                {
                    // WaterMeshBuilder layout: vertex 0 is the inner grid's -x/-z corner, vertex 1 the next one along +x.
                    var v = mesh.vertices;
                    localGridStep = Mathf.Max(0f, v[1].x - v[0].x);
                    localInnerHalfSize = Mathf.Max(0f, -v[0].x);
                }
            }
            // World units: snapping and the wave-fade check happen in world space.
            float scale = Mathf.Abs(transform.lossyScale.x);
            GridStep = localGridStep * scale;
            InnerHalfSize = localInnerHalfSize * scale;
            // A generated mesh follows the camera in steps of its coarsest spacing, so every ring's lattice stays put.
            snapStep = (generated != null ? layout.Spacing(layout.Rings) : localGridStep) * scale;
        }

        void UpdateBounds()
        {
            if (!TryGetComponent<MeshFilter>(out var f) || f.sharedMesh == null || !TryGetComponent<MeshRenderer>(out var r))
                return;
            var bounds = f.sharedMesh.bounds;
            var scale = transform.lossyScale;
            // Waves are in world units; renderer bounds are local, so undo the object's scale.
            // Surface Effects (ripples, wakes) add height on the GPU too: keep a fixed vertical allowance for them.
            bounds.Expand(new Vector3(
                2f * maxAmplitude / Mathf.Max(Mathf.Abs(scale.x), 1e-4f),
                2f * (maxAmplitude + SurfaceEffectsAllowance) / Mathf.Max(Mathf.Abs(scale.y), 1e-4f),
                2f * maxAmplitude / Mathf.Max(Mathf.Abs(scale.z), 1e-4f)));
            r.localBounds = bounds;
        }
    }
}

