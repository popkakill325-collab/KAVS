using HardArtcore.ShoreLine;
using KAVS.World;
using KAVS.Audio;
using StarterAssets;
using KinematicCharacterController;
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
    public sealed class KAVSWaterInteractor : MonoBehaviour, ICharacterWaterMovement
    {
        // Enter/leave with a margin so a wave bobbing past the feet doesn't toggle the splash.
        const float EnterMargin = 0.02f;
        const float LeaveMargin = -0.06f;
        const float MinWaterColumn = 0.12f;   // ankle-deep and over only
        const float MaxSubmergedWake = 1.5f;  // no wake from something well below the surface
        const float TeleportDistance = 8f;
        const float SplashCooldown = 0.35f;
        const int MaxWakeStampsPerFrame = 3;
        const int MaxFootstepsPerFrame = 2;
        const float MaxFootstepWaterDepth = 0.85f;
        const float BigSplashImpactSpeed = 3.5f;
        const float ReferenceImpactMass = 20f;
        const float MinImpactMassScale = 0.75f;
        const float MaxImpactMassScale = 1.35f;

        [Header("Физика плавания")]
        [Tooltip("Estimated volume at full submersion. 0.064 m^3 gives gentle positive buoyancy for a 60 kg body.")]
        [SerializeField, Min(0.001f)] float fullySubmergedBodyVolume = 0.064f;
        [Tooltip("Fluid density in kg/m^3.")]
        [SerializeField, Min(0f)] float waterDensity = 1000f;
        [Tooltip("Tuned quadratic drag coefficient area (CdA) in m^2.")]
        [SerializeField, Min(0f)] float waterDragArea = 0.08f;
        [Tooltip("Water velocity in m/s. Zero represents still water.")]
        [SerializeField] Vector3 waterVelocity = Vector3.zero;

        [Header("Порог плавания")]
        [Tooltip("Enter swimming when this much of the body height is submerged, measured from the feet.")]
        [SerializeField, Min(0f)] float swimmingEnterDepth = 1.15f;
        [Tooltip("Leave swimming only after the submerged depth falls below this value.")]
        [SerializeField, Min(0f)] float swimmingExitDepth = 0.9f;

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
        Rigidbody effectOwner;
        CharacterController characterController;
        FirstPersonController movementController;
        KinematicCharacterMotor kinematicMotor;
        Collider[] bodyColliders;
        bool autoHalfWidth;
        float nextTerrainLookup;

        readonly Vector3[] samplePoint = new Vector3[1];
        readonly float[] sampleDepth = new float[1];
        readonly WaterSample[] sample = new WaterSample[1];

        float bottomOffset;
        Vector3 lastPosition;
        bool hasLastPosition;
        bool inWater;
        bool swimming;
        KAVSPlayerAudio playerAudio;

        public bool IsInWater => inWater;
        public bool IsSwimming => swimming;

        /// <summary>Velocity of the water itself in m/s; zero represents still water.</summary>
        public Vector3 WaterVelocity
        {
            get => waterVelocity;
            set => waterVelocity = value;
        }
        float distanceSinceWake;
        float distanceSinceFootstep;
        bool nextFootIsLeft = true;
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
            bodyColliders = GetComponentsInChildren<Collider>(false);
            autoHalfWidth = halfWidth <= 0f;
            effectOwner = GetComponent<Rigidbody>();
            characterController = GetComponent<CharacterController>();
            movementController = GetComponent<FirstPersonController>();
            kinematicMotor = GetComponent<KinematicCharacterMotor>();
            playerAudio = GetComponent<KAVSPlayerAudio>();
            RefreshBodyBounds(transform.position, out _);
        }

        // Collider bounds are already world-space AABBs and reflect child offsets and current Rigidbody rotation.
        // The collider array is cached in Awake, so this per-frame refresh creates no managed allocations.
        bool RefreshBodyBounds(Vector3 rootPosition, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            if (bodyColliders != null)
            {
                for (int i = 0; i < bodyColliders.Length; i++)
                {
                    Collider collider = bodyColliders[i];
                    if (collider == null || !collider.enabled || collider.isTrigger)
                        continue;

                    if (!hasBounds)
                    {
                        bounds = collider.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(collider.bounds);
                    }
                }
            }

            if (!hasBounds && characterController != null && characterController.enabled)
            {
                bounds = characterController.bounds;
                hasBounds = true;
            }

            bottomOffset = hasBounds ? bounds.min.y - rootPosition.y : 0f;
            if (autoHalfWidth)
                halfWidth = hasBounds ? Mathf.Max(bounds.extents.x, bounds.extents.z) : 0.3f;

            return hasBounds;
        }

        float ImpactMassScale
        {
            get
            {
                if (effectOwner == null || effectOwner.isKinematic)
                    return 1f;

                float normalizedMass = Mathf.Max(effectOwner.mass, 1f) / ReferenceImpactMass;
                return Mathf.Clamp(Mathf.Sqrt(normalizedMass), MinImpactMassScale, MaxImpactMassScale);
            }
        }

        /// <summary>Returns water acceleration in m/s^2; does not move the body.</summary>
        public Vector3 GetMovementAcceleration(
            Vector3 playerVelocity, float bodyMassKg, float gravityMagnitude, float deltaTime)
        {
            // The movement owner can retain this provider reference after this component
            // is disabled independently, so reject stale calls before sampling the water.
            bool hasCharacterMotor =
                (characterController != null && characterController.enabled) ||
                (kinematicMotor != null && kinematicMotor.enabled);
            if (!isActiveAndEnabled || !IsFinitePositive(deltaTime) || !hasCharacterMotor)
            {
                swimming = false;
                return Vector3.zero;
            }

            Vector3 rootPosition = transform.position;
            if (!RefreshBodyBounds(rootPosition, out Bounds bodyBounds))
            {
                swimming = false;
                return Vector3.zero;
            }

            Vector3 bodyCenter = bodyBounds.center;
            Vector3 lookupPosition = new Vector3(bodyCenter.x, rootPosition.y, bodyCenter.z);
            water = WaterSurface.Find(lookupPosition);
            if (water == null || !water.isActiveAndEnabled)
            {
                swimming = false;
                return Vector3.zero;
            }

            if (terrain == null && Time.unscaledTime >= nextTerrainLookup)
            {
                terrain = FindAnyObjectByType<InfiniteTerrain>();
                nextTerrainLookup = Time.unscaledTime + 2f;
            }

            samplePoint[0] = new Vector3(bodyCenter.x, bodyBounds.min.y, bodyCenter.z);
            float surfaceY;
            if (terrain != null)
            {
                float ground = terrain.SampleHeight(samplePoint[0].x, samplePoint[0].z);
                sampleDepth[0] = Mathf.Max(0f, water.transform.position.y - ground);
                surfaceY = water.SampleHeight(samplePoint[0], sampleDepth[0]);
            }
            else
            {
                surfaceY = water.SampleHeight(samplePoint[0]);
            }

            float submergedDepth = surfaceY - bodyBounds.min.y;
            float bodyHeight = bodyBounds.size.y;
            float submergedFraction = KAVSWaterPhysicsMath.CalculateSubmergedFraction(
                submergedDepth, bodyHeight);
            if (submergedFraction <= 0f)
            {
                swimming = false;
                return Vector3.zero;
            }

            // Fluid forces begin as soon as any part of the body is submerged.
            // Swimming is a separate control mode with its own enter/exit hysteresis.
            swimming = KAVSWaterPhysicsMath.UpdateSwimmingState(
                swimming, submergedDepth, swimmingEnterDepth, swimmingExitDepth);
            return KAVSWaterPhysicsMath.CalculateAcceleration(
                playerVelocity, waterVelocity, submergedFraction, bodyMassKg,
                fullySubmergedBodyVolume, waterDensity, waterDragArea,
                gravityMagnitude, deltaTime);
        }

        static bool IsFinitePositive(float value) =>
            value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);

        void OnEnable()
        {
            hasLastPosition = false;
            inWater = false;
            swimming = false;
            distanceSinceWake = 0f;
            distanceSinceFootstep = 0f;
            nextFootIsLeft = true;
            idleTimer = 0f;
        }

        void OnDisable()
        {
            // Do not leave stale water-state flags for movement/audio consumers
            // if this component is disabled independently of the player GameObject.
            inWater = false;
            swimming = false;
            hasLastPosition = false;
            distanceSinceWake = 0f;
            distanceSinceFootstep = 0f;
            water = null;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (playerAudio == null && characterController != null)
                playerAudio = GetComponent<KAVSPlayerAudio>();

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
                    swimming = false;
                    distanceSinceWake = 0f;
                    distanceSinceFootstep = 0f;
                }
                else
                {
                    velocity = delta / dt;
                }
            }
            lastPosition = position;
            hasLastPosition = true;

            bool hasBodyBounds = RefreshBodyBounds(position, out Bounds bodyBounds);
            Vector3 bodyCenter = hasBodyBounds ? bodyBounds.center : position;
            Vector3 waterLookupPosition = new Vector3(bodyCenter.x, position.y, bodyCenter.z);

            // Do not retain a previous finite pond/ocean after leaving its bounds.
            water = WaterSurface.Find(waterLookupPosition);
            if (water == null || !water.isActiveAndEnabled)
            {
                inWater = false;
                swimming = false;
                distanceSinceFootstep = 0f;
                return;
            }

            if (terrain == null && Time.unscaledTime >= nextTerrainLookup)
            {
                terrain = FindAnyObjectByType<InfiniteTerrain>();
                nextTerrainLookup = Time.unscaledTime + 2f;
            }

            float bottomY = hasBodyBounds ? bodyBounds.min.y : position.y + bottomOffset;
            samplePoint[0] = new Vector3(bodyCenter.x, bottomY, bodyCenter.z);
            float column = float.MaxValue;
            if (terrain != null)
            {
                float ground = terrain.SampleHeight(samplePoint[0].x, samplePoint[0].z);
                sampleDepth[0] = Mathf.Max(0f, water.transform.position.y - ground);
                if (effectOwner != null)
                    water.SampleSurface(samplePoint, sampleDepth, sample, new SurfaceQuery(effectOwner, WaterSurface.ShaderTime));
                else
                    sample[0].Height = water.SampleHeight(samplePoint[0], sampleDepth[0]);
                column = sample[0].Height - ground;
            }
            else
            {
                if (effectOwner != null)
                    water.SampleSurface(samplePoint, System.ReadOnlySpan<float>.Empty, sample,
                        new SurfaceQuery(effectOwner, WaterSurface.ShaderTime));
                else
                    sample[0].Height = water.SampleHeight(samplePoint[0]);
            }

            float surfaceY = sample[0].Height;
            float submerged = surfaceY - bottomY;
            bool wasInWater = inWater;
            inWater = column > MinWaterColumn && submerged > (wasInWater ? LeaveMargin : EnterMargin);
            Vector3 surfacePoint = new Vector3(bodyCenter.x, surfaceY, bodyCenter.z);
            Vector2 horizontal = new Vector2(velocity.x, velocity.z);
            float speed = horizontal.magnitude;

            // A body leaving the surface creates a restrained trailing pulse. Rigidbody bodies also shed a few droplets.
            if (!inWater)
            {
                distanceSinceFootstep = 0f;
                if (wasInWater)
                {
                    float exitSpeed = Mathf.Max(0f, velocity.y) + 0.25f * speed;
                    float exitStrength = Mathf.Clamp01(exitSpeed / 4f * ImpactMassScale);
                    if (exitStrength > 0.04f)
                    {
                        KAVSWaterFx exitFx = KAVSWaterFx.Instance;
                        if (exitFx != null)
                            exitFx.WaterExit(surfacePoint, exitStrength, effectOwner, halfWidth);
                    }
                }
                return;
            }

            // Visual water FX are optional. Their absence must not suppress the
            // independently configured water footsteps and splash audio.
            KAVSWaterFx fx = KAVSWaterFx.Instance;
            float massScale = ImpactMassScale;

            if (inWater && !wasInWater)
            {
                float entry = Mathf.Max(0f, -velocity.y) + 0.55f * speed;
                if (entry > splashMinSpeed && Time.time >= splashReadyAt)
                {
                    float t = Mathf.InverseLerp(splashMinSpeed, splashMinSpeed + 7f, entry);
                    float strength = Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(t * massScale));
                    bool bigSplash = (terrain != null && column > MaxFootstepWaterDepth) ||
                                     entry >= BigSplashImpactSpeed;
                    playerAudio?.PlayWaterSplash(bigSplash, surfacePoint);
                    if (fx != null) fx.Splash(surfacePoint, strength, effectOwner, halfWidth);
                    splashReadyAt = Time.time + SplashCooldown;
                }
                distanceSinceWake = 0f;
                distanceSinceFootstep = 0f;
                nextFootIsLeft = true;
                idleTimer = 0f;
            }

            if (submerged > MaxSubmergedWake)
            {
                distanceSinceFootstep = 0f;
                return;
            }

            bool groundedCharacter;
            if (characterController != null && characterController.enabled)
            {
                groundedCharacter = movementController != null
                    ? movementController.HasGroundContact && !movementController.IsSwimming
                    : characterController.isGrounded;
            }
            else
            {
                groundedCharacter = kinematicMotor != null && kinematicMotor.enabled &&
                                    kinematicMotor.GroundingStatus.IsStableOnGround && !swimming;
            }
            // Unknown ground depth is not treated as shallow water; retain the broad body wake until Terrain is available.
            bool shallowFootContact = groundedCharacter && terrain != null && column <= MaxFootstepWaterDepth;

            if (shallowFootContact)
            {
                // On grounded shallow-water movement, discrete alternating footfalls replace the capsule-centre wake.
                // Deeper water and airborne movement continue to use the broader body wake below.
                distanceSinceWake = 0f;
                if (speed > wakeMinSpeed)
                {
                    float stepSpacing = KAVSWaterStrideMath.StepSpacing(speed);
                    float travelledDistance = speed * dt;
                    float stridePhaseBeforeFrame = distanceSinceFootstep;
                    int steps = KAVSWaterStrideMath.ConsumeSteps(
                        ref distanceSinceFootstep, travelledDistance, stepSpacing, MaxFootstepsPerFrame);
                    if (steps > 0)
                    {
                        Vector3 movementStart = position - velocity * dt;
                        Vector3 right = transform.right;
                        right.y = 0f;
                        right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
                        float lateralOffset = Mathf.Clamp(halfWidth * 0.28f, 0.12f, 0.2f);
                        float depthResponse = terrain == null
                            ? 1f
                            : 1f - 0.45f * Mathf.InverseLerp(0.25f, MaxFootstepWaterDepth, column);
                        float strength = Mathf.Lerp(0.12f, 0.42f,
                            Mathf.Clamp01((speed - wakeMinSpeed) / 3f)) * depthResponse;

                        for (int i = 0; i < steps; i++)
                        {
                            float side = nextFootIsLeft ? -1f : 1f;
                            float stepFraction = KAVSWaterStrideMath.StepFraction(
                                stridePhaseBeforeFrame, stepSpacing, i + 1, travelledDistance);
                            Vector3 contactPoint = Vector3.Lerp(movementStart, position, stepFraction);
                            contactPoint.y = surfacePoint.y;
                            Vector3 at = contactPoint + right * (side * lateralOffset);
                            if (fx != null) fx.Footstep(at, strength, effectOwner);
                            // Visual ripples alternate by foot; the sound remains centered at the contact area.
                            Vector3 audioPoint = new Vector3(contactPoint.x, surfacePoint.y, contactPoint.z);
                            playerAudio?.PlayWaterFootstep(false, audioPoint);
                            nextFootIsLeft = !nextFootIsLeft;
                        }
                    }
                    idleTimer = 0f;
                }
                else if (idleRipples)
                {
                    idleTimer += dt;
                    if (idleTimer >= 1.8f)
                    {
                        idleTimer = 0f;
                        if (fx != null) fx.Ripple(surfacePoint, 0.5f, effectOwner);
                    }
                }
            }
            else
            {
                // In waist-deep water, keep discrete audio footfalls while the existing body wake remains visual-only.
                bool groundedWading = groundedCharacter && terrain != null && column > MaxFootstepWaterDepth;
                if (groundedWading && speed > wakeMinSpeed)
                {
                    float wadingStepSpacing = KAVSWaterStrideMath.StepSpacing(speed) * 1.12f;
                    int wadingSteps = KAVSWaterStrideMath.ConsumeSteps(
                        ref distanceSinceFootstep, speed * dt, wadingStepSpacing, MaxFootstepsPerFrame);
                    Vector3 audioPoint = new Vector3(bodyCenter.x, bottomY, bodyCenter.z);
                    for (int i = 0; i < wadingSteps; i++)
                        playerAudio?.PlayWaterFootstep(true, audioPoint);
                }
                else
                {
                    distanceSinceFootstep = 0f;
                }

                if (speed > wakeMinSpeed)
                {
                    distanceSinceWake += speed * dt;
                    Vector2 back = -horizontal / speed;
                    float strength = Mathf.Clamp01(
                        Mathf.Lerp(0.2f, 1f, Mathf.Clamp01((speed - wakeMinSpeed) / 6f)) * massScale);
                    for (int i = 0; i < MaxWakeStampsPerFrame && distanceSinceWake >= wakeSpacing; i++)
                    {
                        distanceSinceWake -= wakeSpacing;
                        Vector3 at = surfacePoint + new Vector3(back.x, 0f, back.y) * (halfWidth * 0.6f);
                        if (fx != null) fx.Wake(at, strength, halfWidth, effectOwner);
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
                        if (fx != null) fx.Ripple(surfacePoint, 0.5f, effectOwner);
                    }
                }
            }
        }
    }
}
