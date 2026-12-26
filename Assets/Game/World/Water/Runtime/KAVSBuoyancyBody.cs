using HardArtcore.ShoreLine;
using KAVS.World;
using UnityEngine;

namespace KAVS.Water
{
    /// <summary>
    /// Rigidbody buoyancy driven by the exact Gerstner surface queried by ShoreLine.
    /// Attach to a floating item together with one or more solid colliders.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [AddComponentMenu("KAVS/Water/Плавучесть Rigidbody")]
    public sealed class KAVSBuoyancyBody : MonoBehaviour
    {
        const float WaterDensityKgPerCubicMetre = 1000f;

        [Header("Плавучесть")]
        [Tooltip("Средняя плотность предмета. Дерево обычно 450–750, вода — 1000, плотный камень — 2200–2800 кг/м³.")]
        [Min(50f)] public float bodyDensity = 650f;

        [Tooltip("Радиус перехода между сухой и полностью погружённой точкой. 0 = автоматически по коллайдерам.")]
        [Min(0f)] public float probeRadius;

        [Tooltip("Сопротивление линейному движению в воде. Больше значение — быстрее предмет теряет скорость.")]
        [Min(0f)] public float waterDrag = 1.8f;

        [Tooltip("Сопротивление вращению в воде.")]
        [Min(0f)] public float waterAngularDrag = 0.8f;

        [Tooltip("Необязательно: собственные точки плавучести в локальных координатах. Если пусто, четыре точки создаются по габаритам коллайдеров.")]
        public Vector3[] localProbePoints;

        Rigidbody body;
        WaterSurface water;
        InfiniteTerrain terrain;
        Vector3[] worldProbePoints;
        WaterSample[] waterSamples;
        float[] waterDepths;
        float submersion;
        float nextTerrainLookup;

        /// <summary>Средняя доля погружения точек плавучести, 0..1.</summary>
        public float Submersion => submersion;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            terrain = FindAnyObjectByType<InfiniteTerrain>();
            BuildProbePoints();
            KAVSWaterInteractor.Ensure(gameObject);
        }

        void FixedUpdate()
        {
            if (body == null)
            {
                submersion = 0f;
                return;
            }

            if (body.isKinematic || !body.useGravity || worldProbePoints == null || worldProbePoints.Length == 0)
            {
                submersion = 0f;
                return;
            }

            // Re-resolve every physics step: a body may leave a finite water surface.
            water = WaterSurface.Find(body.worldCenterOfMass);

            if (water == null || !water.isActiveAndEnabled)
            {
                submersion = 0f;
                return;
            }

            // Buoyancy objects can awaken before the streamed world generator is enabled or created.
            // Retry sparsely instead of permanently losing shallow-water depth sampling.
            if (terrain == null && Time.unscaledTime >= nextTerrainLookup)
            {
                terrain = FindAnyObjectByType<InfiniteTerrain>();
                nextTerrainLookup = Time.unscaledTime + 2f;
            }

            for (int i = 0; i < worldProbePoints.Length; i++)
            {
                Vector3 point = transform.TransformPoint(localProbePoints[i]);
                worldProbePoints[i] = point;

                if (terrain != null)
                {
                    float groundHeight = terrain.SampleHeight(point.x, point.z);
                    waterDepths[i] = Mathf.Max(0f, water.transform.position.y - groundHeight);
                }
            }

            if (terrain != null)
            {
                var query = new SurfaceQuery(body, WaterSurface.ShaderTime);
                water.SampleSurface(worldProbePoints, waterDepths, waterSamples, query);
            }
            else
            {
                water.SampleSurface(worldProbePoints, System.ReadOnlySpan<float>.Empty, waterSamples,
                    new SurfaceQuery(body, WaterSurface.ShaderTime));
            }

            float pointCount = worldProbePoints.Length;
            float volume = body.mass / Mathf.Max(bodyDensity, 50f);
            float volumePerPoint = volume / pointCount;
            float gravity = Physics.gravity.magnitude;
            float submergedTotal = 0f;

            for (int i = 0; i < worldProbePoints.Length; i++)
            {
                Vector3 point = worldProbePoints[i];
                WaterSample sample = waterSamples[i];

                float immersed = Mathf.InverseLerp(-probeRadius, probeRadius, sample.Height - point.y);
                if (immersed <= 0f) continue;

                submergedTotal += immersed;

                float lift = WaterDensityKgPerCubicMetre * gravity * volumePerPoint * immersed;
                Vector3 buoyancyForce = sample.Normal * lift;

                Vector3 waterVelocity = new Vector3(sample.Flow.x, 0f, sample.Flow.y);
                Vector3 relativeVelocity = body.GetPointVelocity(point) - waterVelocity;
                Vector3 dragForce = -relativeVelocity * (body.mass * waterDrag * immersed / pointCount);

                body.AddForceAtPosition(buoyancyForce + dragForce, point, ForceMode.Force);
            }

            submersion = submergedTotal / pointCount;
            if (submersion > 0f && waterAngularDrag > 0f)
            {
                float inertia = body.inertiaTensor.magnitude * 0.57735026f;
                body.AddTorque(-body.angularVelocity * inertia * waterAngularDrag * submersion, ForceMode.Force);
            }
        }

        void BuildProbePoints()
        {
            if (localProbePoints != null && localProbePoints.Length >= 2)
            {
                worldProbePoints = new Vector3[localProbePoints.Length];
                waterSamples = new WaterSample[localProbePoints.Length];
                waterDepths = new float[localProbePoints.Length];
                if (probeRadius <= 0f) probeRadius = 0.2f;
                return;
            }

            Bounds bounds = new Bounds(transform.position, Vector3.one);
            bool hasBounds = false;
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled || c.isTrigger) continue;

                if (!hasBounds)
                {
                    bounds = c.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(c.bounds);
                }
            }

            float y = bounds.center.y;
            Vector3[] world =
            {
                new Vector3(bounds.min.x, y, bounds.min.z),
                new Vector3(bounds.max.x, y, bounds.min.z),
                new Vector3(bounds.min.x, y, bounds.max.z),
                new Vector3(bounds.max.x, y, bounds.max.z)
            };

            localProbePoints = new Vector3[world.Length];
            for (int i = 0; i < world.Length; i++)
                localProbePoints[i] = transform.InverseTransformPoint(world[i]);

            worldProbePoints = new Vector3[localProbePoints.Length];
            waterSamples = new WaterSample[localProbePoints.Length];
            waterDepths = new float[localProbePoints.Length];
            if (probeRadius <= 0f)
                probeRadius = Mathf.Max(bounds.extents.y, 0.18f);
        }

        void OnDisable()
        {
            submersion = 0f;
        }

        void OnValidate()
        {
            bodyDensity = Mathf.Max(50f, bodyDensity);
            probeRadius = Mathf.Max(0f, probeRadius);
            waterDrag = Mathf.Max(0f, waterDrag);
            waterAngularDrag = Mathf.Max(0f, waterAngularDrag);
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            if (localProbePoints == null) return;

            Gizmos.color = new Color(0.15f, 0.75f, 1f, 0.85f);
            float radius = Mathf.Max(0.06f, probeRadius > 0f ? probeRadius * 0.15f : 0.08f);
            for (int i = 0; i < localProbePoints.Length; i++)
                Gizmos.DrawWireSphere(transform.TransformPoint(localProbePoints[i]), radius);
        }
#endif
    }
}