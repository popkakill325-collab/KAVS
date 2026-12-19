using HardArtcore.ShoreLine;
using KAVS.World;
using StarterAssets;
using UnityEngine;

namespace KAVS.Water
{
    /// <summary>
    /// Makes a body disturb the water: a splash when it enters, a trail of wake rings and foam while it moves through
    /// it, and a faint ring now and then while it bobs in place. Works from the transform's own movement, so it suits the
    /// character controller as well as floating rigidbodies. Added automatically to the player and to every
    /// <see cref="KAVSBuoyancyBody"/>; add it by hand to anything else that should make ripples.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("KAVS/Water/Взаимодействие с водой")]
    public sealed class KAVSWaterInteractor : MonoBehaviour
    {
        // Enter/leave with a margin so a wave bobbing past the feet doesn't toggle the splash.
        const float EnterMargin = 0.02f;
        const float LeaveMargin = -0.06f;
        const float MinWaterColumn = 0.12f;   // ankle-deep and over only
        const float MaxSubmergedWake = 1.5f;  // no wake from something well below the surface
        const float TeleportDistance = 8f;
        const float SplashCooldown = 0.35f;
        const int MaxWakeStampsPerFrame = 3;

        [Header("Всплеск")]
        [Tooltip("Скорость входа в воду (м/с), ниже которой всплеска нет. Падение считается полностью, горизонтальная скорость — с коэффициентом 0.55.")]
        [Min(0f)] public float splashMinSpeed = 0.75f;

        [Header("След")]
        [Tooltip("Горизонтальная скорость (м/с), с которой за телом начинает тянуться след.")]
        [Min(0f)] public float wakeMinSpeed = 0.35f;

        [Tooltip("Расстояние (м) между звеньями следа.")]
        [Min(0.1f)] public float wakeSpacing = 0.45f;

        [Tooltip("Лёгкая рябь вокруг тела, которое стоит или покачивается на месте.")]
        public bool idleRipples = true;

        [Header("Размер тела")]
        [Tooltip("Половина ширины тела. 0 = автоматически по коллайдерам.")]
        [Min(0f)] public float halfWidth;

        WaterSurface water;
        InfiniteTerrain terrain;
        ThirdPersonController playerMovement;
        CharacterController playerCollider;
        float nextTerrainLookup;

        readonly Vector3[] samplePoint = new Vector3[1];
        readonly float[] sampleDepth = new float[1];
        readonly WaterSample[] sample = new WaterSample[1];

        float bottomOffset;
        Vector3 lastPosition;
        bool hasLastPosition;
        bool inWater;
        float distanceSinceWake;
        float idleTimer;
        float splashReadyAt;

        /// <summary>Adds the component if the object has none.</summary>
        public static void Ensure(GameObject target)
        {
            if (target != null && target.GetComponent<KAVSWaterInteractor>() == null)
                target.AddComponent<KAVSWaterInteractor>();
        }

        void Awake()
        {
            Bounds bounds = default;
            bool hasBounds = false;
            foreach (Collider c in GetComponentsInChildren<Collider>(false))
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (!hasBounds) { bounds = c.bounds; hasBounds = true; }
                else bounds.Encapsulate(c.bounds);
            }

            bottomOffset = hasBounds ? bounds.min.y - transform.position.y : 0f;
            if (halfWidth <= 0f)
                halfWidth = hasBounds ? Mathf.Max(bounds.extents.x, bounds.extents.z) : 0.3f;

            playerMovement = GetComponent<ThirdPersonController>();
            playerCollider = GetComponent<CharacterController>();
        }

        void OnEnable()
        {
            hasLastPosition = false;
            inWater = false;
            distanceSinceWake = 0f;
            idleTimer = 0f;
        }

        void OnDisable()
        {
            if (playerMovement != null)
                playerMovement.SetSwimming(false, 0f);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 position = transform.position;
            if (dt <= 1e-5f)
                return;

            Vector3 velocity = Vector3.zero;
            if (hasLastPosition)
            {
                Vector3 delta = position - lastPosition;
                if (delta.sqrMagnitude > TeleportDistance * TeleportDistance)
                {
                    inWater = false; // respawned: start over
                    distanceSinceWake = 0f;
                }
                else
                {
                    velocity = delta / dt;
                }
            }
            lastPosition = position;
            hasLastPosition = true;

            // Do not retain a previous finite pond/ocean after leaving its bounds.
            water = WaterSurface.Find(position);
            if (water == null || !water.isActiveAndEnabled)
            {
                inWater = false;
                if (playerMovement != null)
                    playerMovement.SetSwimming(false, 0f);
                return;
            }

            if (terrain == null && Time.unscaledTime >= nextTerrainLookup)
            {
                terrain = FindFirstObjectByType<InfiniteTerrain>();
                nextTerrainLookup = Time.unscaledTime + 2f;
            }

            float bottomY = position.y + bottomOffset;
            samplePoint[0] = new Vector3(position.x, bottomY, position.z);
            float column = float.MaxValue;
            if (terrain != null)
            {
                float ground = terrain.SampleHeight(position.x, position.z);
                sampleDepth[0] = Mathf.Max(0f, water.transform.position.y - ground);
                water.SampleSurface(samplePoint, sampleDepth, sample, new SurfaceQuery(null, WaterSurface.ShaderTime));
                column = sample[0].Height - ground;
            }
            else
            {
                water.SampleSurface(samplePoint, sample);
            }

            float surfaceY = sample[0].Height;
            float submerged = surfaceY - bottomY;
            bool wasInWater = inWater;
            inWater = column > MinWaterColumn && submerged > (wasInWater ? LeaveMargin : EnterMargin);

            if (playerMovement != null)
            {
                const float SwimEnterWaterDepth = 1.2f;
                const float SwimExitWaterDepth = 0.9f;
                const float EnterBodySubmersion = 0.05f;
                const float ExitBodySubmersion = -0.2f;

                // Use the capsule centre (torso), not its feet. Hysteresis prevents state flicker on waves.
                float bodyCentreY = position.y + (playerCollider != null ? playerCollider.center.y : 0.9f);
                float bodySubmersion = surfaceY - bodyCentreY;
                bool wasSwimming = playerMovement.IsSwimming;
                bool deepEnough = terrain != null &&
                    column > (wasSwimming ? SwimExitWaterDepth : SwimEnterWaterDepth);
                bool torsoInWater = bodySubmersion > (wasSwimming ? ExitBodySubmersion : EnterBodySubmersion);

                playerMovement.SetSwimming(deepEnough && torsoInWater, surfaceY);
            }

            // Do not allocate the shared splash/particle system while the player is still on dry land.
            if (!inWater)
                return;

            KAVSWaterFx fx = KAVSWaterFx.Instance;
            if (fx == null) return;

            var surfacePoint = new Vector3(position.x, surfaceY, position.z);
            var horizontal = new Vector2(velocity.x, velocity.z);
            float speed = horizontal.magnitude;

            if (inWater && !wasInWater)
            {
                float entry = Mathf.Max(0f, -velocity.y) + 0.55f * speed;
                if (entry > splashMinSpeed && Time.time >= splashReadyAt)
                {
                    float t = Mathf.InverseLerp(splashMinSpeed, splashMinSpeed + 7f, entry);
                    fx.Splash(surfacePoint, Mathf.Lerp(0.15f, 1f, t));
                    splashReadyAt = Time.time + SplashCooldown;
                }
                distanceSinceWake = 0f;
                idleTimer = 0f;
            }

            if (submerged > MaxSubmergedWake)
                return;

            if (speed > wakeMinSpeed)
            {
                distanceSinceWake += speed * dt;
                Vector2 back = -horizontal / speed;
                float strength = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01((speed - wakeMinSpeed) / 6f));
                for (int i = 0; i < MaxWakeStampsPerFrame && distanceSinceWake >= wakeSpacing; i++)
                {
                    distanceSinceWake -= wakeSpacing;
                    Vector3 at = surfacePoint + new Vector3(back.x, 0f, back.y) * (halfWidth * 0.6f);
                    fx.Wake(at, strength, halfWidth);
                }
                if (distanceSinceWake > wakeSpacing) distanceSinceWake = 0f; // don't carry a backlog
                idleTimer = 0f;
            }
            else if (idleRipples)
            {
                idleTimer += dt;
                if (idleTimer >= 1.8f)
                {
                    idleTimer = 0f;
                    fx.Ripple(surfacePoint, 0.5f);
                }
            }
        }
    }
}
