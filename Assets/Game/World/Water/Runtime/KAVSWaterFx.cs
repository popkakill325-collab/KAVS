using HardArtcore.ShoreLine;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using UnityEngine.Rendering;

namespace KAVS.Water
{
    /// <summary>
    /// Draws splashes, wakes and idle ripples into the ShoreLine Surface Effects buffer: expanding ring waves (height and
    /// normal tilt) and foam. One scene-wide instance, created on demand; <see cref="KAVSWaterInteractor"/> feeds it.
    /// It only registers with ShoreLine while something is alive, so a quiet sea costs nothing (no buffer pass).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("KAVS/Water/Эффекты на поверхности воды")]
    [NoAutoStaticsCleanup] // ResetStatics explicitly manages instance and quitting state.
    public sealed partial class KAVSWaterFx : WaterEffectSource
    {
        const int DesktopCapacity = 64;
        const int HandheldCapacity = 24;

        // The quad's half size relative to how far the ring travels: keeps the ring well inside the quad's fade-out.
        const float QuadPerReach = 1.7f;

        struct Stamp
        {
            public Vector2 position;
            public float birth, life, radius, amplitude, foam, ringSpeed, wavelength, foamRadius;
            public Rigidbody owner;
        }

        static readonly int StampId = Shader.PropertyToID("_Stamp");
        static readonly int StampAId = Shader.PropertyToID("_StampA");
        static readonly int StampBId = Shader.PropertyToID("_StampB");

        static KAVSWaterFx instance;
        static bool quitting;

        Stamp[] stamps;
        MaterialPropertyBlock[] blocks; // one per slot: values are captured per draw
        int nextSlot;
        bool registered;
        Mesh quad;
        Material material;
        bool ownsRuntimeMaterial;
        Mesh dropletMesh;
        Material dropletMaterial;
        ParticleSystem droplets;

        /// <summary>The scene's effects source; created on first use. Null while the application quits.</summary>
        public static KAVSWaterFx Instance
        {
            get
            {
                if (quitting)
                    return null;

                if (instance == null)
                    instance = new GameObject("KAVS Water FX").AddComponent<KAVSWaterFx>();

                // A disabled singleton must stay disabled: returning it would let Add()
                // register this WaterEffectSource again after OnDisable unregistered it.
                return instance != null && instance.isActiveAndEnabled ? instance : null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            quitting = false;
            Application.quitting -= OnQuit;
            Application.quitting += OnQuit;
        }

        static void OnQuit() => quitting = true;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            int capacity = SystemInfo.deviceType == DeviceType.Handheld ? HandheldCapacity : DesktopCapacity;
            stamps = new Stamp[capacity];
            blocks = new MaterialPropertyBlock[capacity];
            for (int i = 0; i < capacity; i++) blocks[i] = new MaterialPropertyBlock();

            quad = new Mesh { name = "KAVS Water FX Quad", hideFlags = HideFlags.HideAndDontSave };
            quad.vertices = new[]
            {
                new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f),
            };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quad.UploadMeshData(true);

            material = Resources.Load<Material>("KAVS_WaterStamp");
            if (material == null)
            {
                Shader shader = Shader.Find("KAVS/Water/Stamp");
                if (shader != null)
                {
                    material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    ownsRuntimeMaterial = true;
                }
                else Debug.LogWarning("[KAVS Water FX] KAVS_WaterStamp material and shader not found; surface stamps are disabled.", this);
            }

            BuildDropletParticles();
        }

        // Not registered while idle (see the class summary), so the base class' registration is replaced on purpose.
        protected override void OnEnable() { }

        protected override void OnDisable()
        {
            WaterEffects.Unregister(this);
            registered = false;
            if (droplets != null)
                droplets.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (stamps == null) return;

            for (int i = 0; i < stamps.Length; i++)
            {
                stamps[i].life = 0f;
                stamps[i].owner = null;
            }
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (quad != null) DestroyRuntimeObject(quad);
            if (dropletMesh != null) DestroyRuntimeObject(dropletMesh);
            if (ownsRuntimeMaterial && material != null) DestroyRuntimeObject(material);
        }

        static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        void Update()
        {
            if (!registered || stamps == null) return;

            float now = Time.time;
            bool hasLiveStamp = false;
            for (int i = 0; i < stamps.Length; i++)
            {
                ref Stamp stamp = ref stamps[i];
                if (stamp.life <= 0f || now - stamp.birth >= stamp.life)
                {
                    stamp.life = 0f;
                    stamp.owner = null;
                    continue;
                }

                hasLiveStamp = true;
            }

            if (!hasLiveStamp)
            {
                WaterEffects.Unregister(this);
                registered = false;
            }
        }

        /// <summary>A body hitting the water: a ring burst and a foam crown. strength 0..1.</summary>
        public void Splash(Vector3 position, float strength) => Splash(position, strength, null);

        /// <summary>Same as Splash, tagged with the Rigidbody that caused it for self-interaction filtering.</summary>
        public void Splash(Vector3 position, float strength, Rigidbody owner) =>
            Splash(position, strength, owner, 0.3f);

        /// <summary>
        /// Splash scaled by the contacting body's horizontal half-width. A wider body creates a broader foam crown
        /// while preserving the original speed-driven wave amplitude.
        /// </summary>
        public void Splash(Vector3 position, float strength, Rigidbody owner, float halfWidth)
        {
            float s = Mathf.Clamp01(strength);
            EmitDroplets(position, s);
            float foamRadius = Mathf.Clamp(
                Mathf.Max(Mathf.Lerp(0.3f, 0.8f, s), halfWidth * 0.9f),
                0.3f, 0.9f);
            Add(position, life: Mathf.Lerp(1.2f, 2.0f, s), ringSpeed: Mathf.Lerp(1.1f, 1.6f, s),
                amplitude: Mathf.Lerp(0.02f, 0.06f, s), wavelength: Mathf.Lerp(0.35f, 0.55f, s),
                foam: Mathf.Lerp(0.55f, 1f, s), foamRadius: foamRadius, owner: owner);
        }

        /// <summary>One link of a wake trail: call every few tens of centimetres along a moving body. strength 0..1, halfWidth in metres.</summary>
        public void Wake(Vector3 position, float strength, float halfWidth) => Wake(position, strength, halfWidth, null);

        /// <summary>Same as Wake, tagged with the Rigidbody that caused it for self-interaction filtering.</summary>
        public void Wake(Vector3 position, float strength, float halfWidth, Rigidbody owner)
        {
            float s = Mathf.Clamp01(strength);
            Add(position, life: Mathf.Lerp(1.5f, 2.4f, s), ringSpeed: Mathf.Lerp(0.8f, 1.2f, s),
                amplitude: Mathf.Lerp(0.01f, 0.028f, s), wavelength: 0.4f,
                foam: Mathf.Lerp(0.4f, 0.75f, s), foamRadius: Mathf.Clamp(halfWidth * 0.9f, 0.15f, 0.9f), owner: owner);
        }

        /// <summary>
        /// A small, soft contact pulse from one foot while a CharacterController walks through shallow water.
        /// It deliberately emits no droplets; a separate splash is reserved for entering the water.
        /// </summary>
        public void Footstep(Vector3 position, float strength, Rigidbody owner)
        {
            float s = Mathf.Clamp01(strength);
            Add(position, life: Mathf.Lerp(0.85f, 1.15f, s), ringSpeed: Mathf.Lerp(0.65f, 0.9f, s),
                amplitude: Mathf.Lerp(0.006f, 0.014f, s), wavelength: Mathf.Lerp(0.26f, 0.34f, s),
                foam: Mathf.Lerp(0.08f, 0.24f, s), foamRadius: Mathf.Lerp(0.12f, 0.2f, s), owner: owner);
        }

        /// <summary>
        /// A body leaving the surface: a smaller trailing ring. Rigidbody bodies also shed a restrained spray;
        /// the CharacterController player gets only the surface pulse.
        /// </summary>
        public void WaterExit(Vector3 position, float strength, Rigidbody owner, float halfWidth)
        {
            float s = Mathf.Clamp01(strength);
            if (owner != null && s > 0.12f)
                EmitDroplets(position, s * 0.55f);

            float foamRadius = Mathf.Clamp(Mathf.Max(0.16f, halfWidth * 0.55f), 0.16f, 0.7f);
            Add(position, life: Mathf.Lerp(0.8f, 1.35f, s), ringSpeed: Mathf.Lerp(0.65f, 1.05f, s),
                amplitude: Mathf.Lerp(0.007f, 0.022f, s), wavelength: Mathf.Lerp(0.3f, 0.43f, s),
                foam: Mathf.Lerp(0.12f, 0.42f, s), foamRadius: foamRadius, owner: owner);
        }

        /// <summary>A faint ring from something bobbing in place.</summary>
        public void Ripple(Vector3 position, float strength) => Ripple(position, strength, null);

        /// <summary>Same as Ripple, tagged with the Rigidbody that caused it for self-interaction filtering.</summary>
        public void Ripple(Vector3 position, float strength, Rigidbody owner)
        {
            float s = Mathf.Clamp01(strength);
            Add(position, life: 2.2f, ringSpeed: 0.7f, amplitude: Mathf.Lerp(0.006f, 0.016f, s), wavelength: 0.35f,
                foam: 0f, foamRadius: 0.1f, owner: owner);
        }

        void Add(Vector3 position, float life, float ringSpeed, float amplitude, float wavelength, float foam, float foamRadius, Rigidbody owner)
        {
            if (!isActiveAndEnabled || material == null || stamps == null) return;

            float now = Time.time;
            ref Stamp s = ref stamps[nextSlot];
            nextSlot = (nextSlot + 1) % stamps.Length;
            s.position = new Vector2(position.x, position.z);
            s.birth = now;
            s.life = life;
            s.ringSpeed = ringSpeed;
            s.amplitude = amplitude;
            s.wavelength = wavelength;
            s.foam = foam;
            s.foamRadius = foamRadius;
            s.radius = Mathf.Max(ringSpeed * life * QuadPerReach, foamRadius * 3f);
            s.owner = owner;

            if (!registered)
            {
                WaterEffects.Register(this);
                registered = true;
            }
        }

        public override void Draw(RasterCommandBuffer cmd, in SurfaceEffectsContext context)
        {
            if (material == null || stamps == null) return;

            float now = Time.time;
            Rect view = context.WorldRect;
            for (int i = 0; i < stamps.Length; i++)
            {
                ref Stamp s = ref stamps[i];
                float age = now - s.birth;
                if (s.life <= 0f || age < 0f || age >= s.life) continue;
                if (s.position.x + s.radius < view.xMin || s.position.x - s.radius > view.xMax ||
                    s.position.y + s.radius < view.yMin || s.position.y - s.radius > view.yMax) continue;

                MaterialPropertyBlock block = blocks[i];
                block.SetVector(StampId, new Vector4(s.position.x, s.position.y, s.radius, age));
                block.SetVector(StampAId, new Vector4(s.amplitude, s.foam, s.ringSpeed, s.wavelength));
                block.SetVector(StampBId, new Vector4(s.life, s.foamRadius, 0f, 0f));
                cmd.DrawMesh(quad, Matrix4x4.identity, material, 0, 0, block);
            }
        }

        /// <summary>
        /// CPU mirror of the GPU stamp field. WaterSurface.SampleSurface uses this for buoyancy and other
        /// physics queries, keeping the queried height/normal in phase with the rendered ring packet.
        /// The source is registered only while stamps are alive, and this path performs no allocations.
        /// </summary>
        public override void AddSurface(System.ReadOnlySpan<Vector3> positionsWS, System.Span<SurfaceContribution> results, in SurfaceQuery query)
        {
            if (stamps == null || positionsWS.Length == 0 || results.Length == 0)
                return;

            int pointCount = System.Math.Min(positionsWS.Length, results.Length);
            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
            {
                Vector3 point = positionsWS[pointIndex];
                float totalHeight = 0f;
                float totalSlopeX = 0f;
                float totalSlopeZ = 0f;
                float totalFlowX = 0f;
                float totalFlowZ = 0f;

                for (int stampIndex = 0; stampIndex < stamps.Length; stampIndex++)
                {
                    ref Stamp stamp = ref stamps[stampIndex];
                    if (stamp.life <= 0f || (query.Ignore != null && stamp.owner == query.Ignore))
                        continue;

                    float age = query.Time - stamp.birth;
                    if (age < 0f || age >= stamp.life)
                        continue;

                    KAVSWaterStampMath.Evaluate(
                        point.x - stamp.position.x,
                        point.z - stamp.position.y,
                        age,
                        stamp.life,
                        stamp.radius,
                        stamp.amplitude,
                        stamp.ringSpeed,
                        stamp.wavelength,
                        out float height,
                        out float slopeX,
                        out float slopeZ,
                        out float flowX,
                        out float flowZ);

                    totalHeight += height;
                    totalSlopeX += slopeX;
                    totalSlopeZ += slopeZ;
                    totalFlowX += flowX;
                    totalFlowZ += flowZ;
                }

                if (totalHeight == 0f && totalSlopeX == 0f && totalSlopeZ == 0f &&
                    totalFlowX == 0f && totalFlowZ == 0f)
                    continue;

                // Bound the combined velocity from overlapping stamps before it reaches Rigidbody drag.
                const float MaxCombinedFlow = 0.75f;
                float flowLengthSquared = totalFlowX * totalFlowX + totalFlowZ * totalFlowZ;
                if (flowLengthSquared > MaxCombinedFlow * MaxCombinedFlow)
                {
                    float scale = MaxCombinedFlow / (float)System.Math.Sqrt(flowLengthSquared);
                    totalFlowX *= scale;
                    totalFlowZ *= scale;
                }

                SurfaceContribution contribution = results[pointIndex];
                contribution.Height += totalHeight;
                contribution.Slope += new Vector2(totalSlopeX, totalSlopeZ);
                contribution.Flow += new Vector2(totalFlowX, totalFlowZ);
                results[pointIndex] = contribution;
            }
        }

        void BuildDropletParticles()
        {
            dropletMaterial = Resources.Load<Material>("KAVS_WaterDroplet");
            if (dropletMaterial == null)
            {
                Debug.LogWarning("[KAVS Water FX] KAVS_WaterDroplet material not found; impact droplets are disabled.", this);
                return;
            }

            dropletMesh = BuildDropletMesh();
            GameObject particleObject = new GameObject("Water Impact Droplets");
            particleObject.transform.SetParent(transform, false);
            droplets = particleObject.AddComponent<ParticleSystem>();

            // AddComponent can leave the new system in its default playing state.
            // Stop and clear it before changing duration or other MainModule settings.
            droplets.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = droplets.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            main.gravityModifier = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.34f, 0.72f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.09f);
            main.startSpeed = 0f;
            main.startColor = Color.white;
            main.startRotation3D = true;

            ParticleSystem.EmissionModule emission = droplets.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = droplets.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule color = droplets.colorOverLifetime;
            color.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.82f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = new ParticleSystem.MinMaxGradient(fade);

            ParticleSystem.SizeOverLifetimeModule size = droplets.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.22f));

            ParticleSystemRenderer particleRenderer = droplets.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            particleRenderer.mesh = dropletMesh;
            particleRenderer.sharedMaterial = dropletMaterial;
            particleRenderer.alignment = ParticleSystemRenderSpace.Local;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
        }

        void EmitDroplets(Vector3 position, float strength)
        {
            if (!isActiveAndEnabled || droplets == null || dropletMesh == null || dropletMaterial == null)
                return;

            if (!droplets.isPlaying)
                droplets.Play(true);

            int count = SystemInfo.deviceType == DeviceType.Handheld
                ? Mathf.RoundToInt(Mathf.Lerp(5f, 9f, strength))
                : Mathf.RoundToInt(Mathf.Lerp(8f, 18f, strength));

            for (int i = 0; i < count; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float radialSpeed = Random.Range(0.45f, 1.3f) * Mathf.Lerp(0.7f, 1.25f, strength);
                float upwardSpeed = Random.Range(1.15f, 2.7f) * Mathf.Lerp(0.75f, 1.25f, strength);
                Vector3 velocity = new Vector3(
                    Mathf.Cos(angle) * radialSpeed,
                    upwardSpeed,
                    Mathf.Sin(angle) * radialSpeed);

                ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
                emit.position = position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle))
                    * Random.Range(0.015f, 0.14f) + Vector3.up * 0.035f;
                emit.velocity = velocity;
                emit.startLifetime = Random.Range(0.34f, 0.68f);
                emit.startSize = Random.Range(0.045f, 0.09f);
                emit.startColor = Color.Lerp(
                    new Color(0.63f, 0.84f, 0.98f, 0.78f),
                    new Color(0.96f, 1f, 1f, 0.96f), Random.value);
                emit.rotation3D = Quaternion.FromToRotation(Vector3.up, velocity.normalized).eulerAngles;
                droplets.Emit(emit, 1);
            }
        }

        static Mesh BuildDropletMesh()
        {
            const int segments = 10;
            float[] heights = { -0.29f, -0.04f, 0.22f, 0.42f };
            float[] radii = { 0.27f, 0.43f, 0.31f, 0.13f };
            int ringCount = heights.Length;
            Vector3[] vertices = new Vector3[2 + ringCount * segments];
            Vector2[] uvs = new Vector2[vertices.Length];
            int[] triangles = new int[segments * 6 * ringCount];

            vertices[0] = new Vector3(0f, -0.5f, 0f);
            vertices[1] = new Vector3(0f, 0.53f, 0f);
            for (int ring = 0; ring < ringCount; ring++)
            {
                for (int segment = 0; segment < segments; segment++)
                {
                    float angle = segment / (float)segments * Mathf.PI * 2f;
                    int index = 2 + ring * segments + segment;
                    vertices[index] = new Vector3(Mathf.Cos(angle) * radii[ring], heights[ring],
                        Mathf.Sin(angle) * radii[ring]);
                    uvs[index] = new Vector2(segment / (float)segments, ring / (float)(ringCount - 1));
                }
            }

            int triangleIndex = 0;
            int firstRing = 2;
            for (int segment = 0; segment < segments; segment++)
            {
                int next = (segment + 1) % segments;
                triangles[triangleIndex++] = 0;
                triangles[triangleIndex++] = firstRing + next;
                triangles[triangleIndex++] = firstRing + segment;
            }

            for (int ring = 0; ring < ringCount - 1; ring++)
            {
                int lower = 2 + ring * segments;
                int upper = lower + segments;
                for (int segment = 0; segment < segments; segment++)
                {
                    int next = (segment + 1) % segments;
                    int a = lower + segment, b = lower + next, c = upper + segment, d = upper + next;
                    triangles[triangleIndex++] = a;
                    triangles[triangleIndex++] = c;
                    triangles[triangleIndex++] = b;
                    triangles[triangleIndex++] = b;
                    triangles[triangleIndex++] = c;
                    triangles[triangleIndex++] = d;
                }
            }

            int lastRing = 2 + (ringCount - 1) * segments;
            for (int segment = 0; segment < segments; segment++)
            {
                int next = (segment + 1) % segments;
                triangles[triangleIndex++] = lastRing + segment;
                triangles[triangleIndex++] = 1;
                triangles[triangleIndex++] = lastRing + next;
            }

            Mesh mesh = new Mesh
            {
                name = "KAVS Water Droplet",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = vertices,
                uv = uvs,
                triangles = triangles
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
