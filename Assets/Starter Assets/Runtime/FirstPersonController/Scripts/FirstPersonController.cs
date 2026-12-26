using System;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/* Animation hooks remain optional so the same controller can run the capsule-only first-person player. */

namespace StarterAssets
{
    /// <summary>
    /// Contract between the Starter Assets controller and optional game-specific fluid movement.
    /// The provider returns acceleration in m/s^2 and never moves the character.
    /// </summary>
    public interface ICharacterWaterMovement
    {
        bool IsSwimming { get; }
        Vector3 WaterVelocity { get; }
        Vector3 GetMovementAcceleration(
            Vector3 playerVelocity, float bodyMassKg, float gravityMagnitude, float deltaTime);
    }

    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class FirstPersonController : MonoBehaviour
    {
        public event Action JumpStarted;
        public event Action Landed;
        // Sprint is a ground/swimming locomotion mode, not an airborne speed multiplier.
        public bool IsSprinting => _input != null && _input.sprint && (Grounded || IsSwimming);
        public bool IsSliding => _isSliding;
        public bool HasGroundContact => _hasCurrentGroundContact;
        public bool IsSwimming => _waterMovement != null && _waterMovement.IsSwimming;
        public bool CanPlayFootsteps =>
            _hasCurrentGroundContact && !_isSliding && !IsSwimming && _physicsVelocity.y <= 0.1f;

        [Header("Physical Profile")]
        [Tooltip("Reference body mass in kilograms. CharacterController is kinematic and does not use mass for locomotion.")]
        [Min(1f)] public float BodyMassKg = 60f;

        [Header("Player")]
        [Tooltip("Move speed of the character in m/s")]
        public float MoveSpeed = 4f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 7f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 10.0f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.5f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -15.0f;

        [Space(10)]
        [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
        public float JumpTimeout = 0.50f;

        [Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
        public float FallTimeout = 0.15f;

        [Header("Swimming Movement")]
        [Tooltip("Target horizontal speed while swimming without sprint.")]
        [Min(0f)] public float SwimmingMoveSpeed = 2.4f;

        [Tooltip("Target horizontal speed while sprinting in water.")]
        [Min(0f)] public float SwimmingSprintSpeed = 3.6f;

        [Tooltip("Maximum acceleration available from swimming input.")]
        [Min(0f)] public float SwimmingAcceleration = 12f;

        [Header("Slope Movement")]
        [Tooltip("Acceleration applied downhill on surfaces steeper than the CharacterController slope limit.")]
        [Min(0f)] public float SlopeSlideAcceleration = 8f;

        [Tooltip("Maximum downhill speed while sliding.")]
        [Min(0f)] public float SlopeSlideMaxSpeed = 8f;

        [Tooltip("Deceleration after leaving a steep slope.")]
        [Min(0f)] public float SlopeSlideStopDeceleration = 16f;

        [Tooltip("Hysteresis below the Slope Limit before an active slide stops.")]
        [Min(0f)] public float SlopeSlideStopHysteresisDegrees = 3f;

        [Header("Ground Contact")]
        [Tooltip("Short contact grace used to stay attached to uneven slopes and steps.")]
        [Min(0f)] public float GroundContactGrace = 0.08f;

        [Tooltip("Late jump allowance after the last real ground contact.")]
        [Min(0f)] public float CoyoteTime = 0.12f;

        [Tooltip("Downward speed used to keep contact while walking down uneven ground.")]
        [Min(0f)] public float GroundStickSpeed = 2f;

        [Tooltip("Ground deceleration for residual environmental velocity after leaving water.")]
        [Min(0f)] public float GroundExternalFriction = 14f;

        [Tooltip("Air deceleration for residual environmental velocity after leaving water.")]
        [Min(0f)] public float AirExternalFriction = 0.8f;

        [Header("Player Grounded")]
        [Tooltip("If the character is grounded or not. Not part of the CharacterController built in grounded check")]
        public bool Grounded = true;

        [Tooltip("Useful for rough ground")]
        public float GroundedOffset = -0.14f;

        [Tooltip("The radius of the grounded check. Should match the radius of the CharacterController")]
        public float GroundedRadius = 0.28f;

        [Tooltip("What layers the character uses as ground")]
        public LayerMask GroundLayers;

        [Header("Cinemachine")]
        [Tooltip("Sensitivity multiplier for first-person mouse and gamepad look.")]
        [Min(0.1f)] public float RotationSpeed = 1.0f;
        [Tooltip("The follow target set in the Cinemachine Virtual Camera that the camera will follow")]
        public GameObject CinemachineCameraTarget;

        [Tooltip("How far in degrees can you move the camera up")]
        public float TopClamp = 70.0f;

        [Tooltip("How far in degrees can you move the camera down")]
        public float BottomClamp = -30.0f;

        [Tooltip("Additional degress to override the camera. Useful for fine tuning camera position when locked")]
        public float CameraAngleOverride = 0.0f;

        [Tooltip("For locking the camera position on all axis")]
        public bool LockCameraPosition = false;

        // cinemachine
        private float _cinemachineTargetPitch;

        // player
        private float _speed;
        private float _animationBlend;
        private const float TerminalVelocity = -53f;
        private Vector3 _physicsVelocity;
        private Vector3 _steepSlopeNormal;
        private Vector3 _lastSlideNormal;
        private float _steepSlopeAngle;
        private float _timeSinceGrounded = 1f;
        private bool _hasCurrentGroundContact;
        private bool _groundContactFromLastMove;
        private bool _hasBeenGrounded;
        private bool _hasBeenAirborne;
        private bool _hasSteepSlopeContact;
        private bool _isSliding;

        // timeout deltatime
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        // animation IDs
        private int _animIDSpeed;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;


#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
#endif
        private Animator _animator;
        private CharacterController _controller;
        private StarterAssetsInputs _input;
        private ICharacterWaterMovement _waterMovement;

        private const float _threshold = 0.01f;

        // Gravity is serialized as a negative acceleration. Sanitize inspector/runtime
        // edits so a positive or non-finite value can never invert gravity or NaN a jump.
        private float EffectiveGravity
        {
            get
            {
                float magnitude = Mathf.Abs(Gravity);
                if (float.IsNaN(magnitude) || float.IsInfinity(magnitude))
                    magnitude = 15f;
                return -Mathf.Max(0.01f, magnitude);
            }
        }

        private bool _hasAnimator;
        private bool _animatorSearchCompleted;
        private bool _suppressNextLandingEvent;


        private void Awake()
        {
            // The original Starter Assets capsule stays available for shadows, but must not cover the first-person view.
            MeshRenderer capsuleRenderer = GetComponentInChildren<MeshRenderer>(true);
            if (capsuleRenderer != null)
                capsuleRenderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        private void Start()
        {
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<StarterAssetsInputs>();
            MonoBehaviour[] movementComponents = GetComponents<MonoBehaviour>();
            for (int i = 0; i < movementComponents.Length; i++)
            {
                if (movementComponents[i] is ICharacterWaterMovement waterMovement)
                {
                    _waterMovement = waterMovement;
                    break;
                }
            }
            _timeSinceGrounded = GroundContactGrace + 1f;

            if (_controller == null || _input == null || CinemachineCameraTarget == null)
            {
                Debug.LogError("[KAVS First Person] Player requires CharacterController, StarterAssetsInputs and PlayerCameraRoot.", this);
                enabled = false;
                return;
            }

#if ENABLE_INPUT_SYSTEM
            _playerInput = GetComponent<PlayerInput>();
            if (_playerInput == null)
            {
                Debug.LogError("[KAVS First Person] PlayerInput is missing. Restore the Starter Assets input component.", this);
                enabled = false;
                return;
            }
#else
            Debug.LogError("Starter Assets package is missing the Input System dependency.", this);
            enabled = false;
            return;
#endif
            AssignAnimationIDs();
            CacheAnimator();

            _cinemachineTargetPitch = Mathf.DeltaAngle(0f, CinemachineCameraTarget.transform.localEulerAngles.x);

            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;
        }

        private void Update()
        {
            if (!_animatorSearchCompleted) CacheAnimator();

            GroundedCheck();
            JumpAndGravity();
            Move();
        }

        private void LateUpdate()
        {
            CameraRotation();
        }

        /// <summary>Clears residual movement after a recovery or scripted teleport.</summary>
        public void ResetAfterTeleport()
        {
            _physicsVelocity = Vector3.zero;
            _steepSlopeNormal = Vector3.zero;
            _lastSlideNormal = Vector3.zero;
            _steepSlopeAngle = 0f;
            _timeSinceGrounded = GroundContactGrace + 1f;
            _hasCurrentGroundContact = false;
            _groundContactFromLastMove = false;
            _hasBeenGrounded = false;
            _hasBeenAirborne = false;
            _hasSteepSlopeContact = false;
            _isSliding = false;
            Grounded = false;
            _speed = 0f;
            _animationBlend = 0f;
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;
            _suppressNextLandingEvent = true;

            if (_input != null)
            {
                _input.move = Vector2.zero;
                _input.look = Vector2.zero;
                _input.jump = false;
                _input.sprint = false;
            }
        }

        /// <summary>
        /// Applies an instantaneous external impulse in newton-seconds.
        /// The resulting velocity change is impulse / BodyMassKg and is integrated
        /// by this controller on its next movement update.
        /// </summary>
        public void AddImpulse(Vector3 impulseNewtonSeconds)
        {
            if (!IsFinite(impulseNewtonSeconds))
                return;

            float mass = BodyMassKg;
            if (float.IsNaN(mass) || float.IsInfinity(mass) || mass < 1f)
                mass = 60f;

            _physicsVelocity += impulseNewtonSeconds / mass;

            if (_physicsVelocity.y > 0.1f)
            {
                _groundContactFromLastMove = false;
                _hasCurrentGroundContact = false;
                _hasBeenGrounded = true;
                _hasBeenAirborne = true;
                _timeSinceGrounded = CoyoteTime + 1f;
                Grounded = false;
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeed = Animator.StringToHash("Speed");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
        }

        private void GroundedCheck()
        {
            Vector3 spherePosition = new Vector3(
                transform.position.x,
                transform.position.y - GroundedOffset,
                transform.position.z);

            bool hasGroundContact = Physics.CheckSphere(
                spherePosition, GroundedRadius, GroundLayers, QueryTriggerInteraction.Ignore);

            if (_controller != null && _controller.enabled && _controller.isGrounded)
                hasGroundContact = true;

            // CharacterController callbacks arrive during Move(), after this check.
            // Carry that contact into the next frame instead of losing it when the
            // sphere probe briefly misses an uneven slope or terrain seam.
            hasGroundContact |= _groundContactFromLastMove;
            _groundContactFromLastMove = false;

            // A positive vertical velocity means the character has left the surface.
            // Ignore the probe's small overlap while jumping or being launched upward.
            if (_physicsVelocity.y > 0.1f)
                hasGroundContact = false;

            bool landedThisFrame = hasGroundContact && _hasBeenAirborne;
            _hasCurrentGroundContact = hasGroundContact;

            if (hasGroundContact)
            {
                _timeSinceGrounded = 0f;
                _hasBeenGrounded = true;
            }
            else
            {
                _timeSinceGrounded += Time.deltaTime;
                if (_hasBeenGrounded && _timeSinceGrounded > GroundContactGrace)
                    _hasBeenAirborne = true;
            }

            Grounded = hasGroundContact || _timeSinceGrounded <= GroundContactGrace;

            if (hasGroundContact)
            {
                if (_suppressNextLandingEvent)
                    _suppressNextLandingEvent = false;
                else if (landedThisFrame)
                    Landed?.Invoke();

                _hasBeenAirborne = false;
            }

            if (_hasAnimator)
                _animator.SetBool(_animIDGrounded, Grounded);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_controller == null || hit.normal.y <= 0.05f)
                return;

            float angle = Vector3.Angle(Vector3.up, hit.normal);
            if (angle >= 88f)
                return;

            // Only contacts close to the capsule base can support the character or start a slide.
            float contactHeight = hit.point.y - _controller.bounds.min.y;
            if (contactHeight > _controller.radius * 1.25f)
                return;

            // This callback runs inside CharacterController.Move(). Latch the
            // contact for the next GroundedCheck; do not emit landing events here.
            _groundContactFromLastMove = true;
            _hasCurrentGroundContact = true;
            _timeSinceGrounded = 0f;
            Grounded = true;

            // Keep the contact latch for the next GroundedCheck, but do not classify
            // an upward jump/impulse collision as an active downhill slide.
            if (_physicsVelocity.y > 0.1f)
                return;

            float startAngle = _controller.slopeLimit;
            float stopAngle = Mathf.Max(0f, startAngle - SlopeSlideStopHysteresisDegrees);
            bool wasSliding = _isSliding ||
                              (_lastSlideNormal.sqrMagnitude > 0.0001f && _physicsVelocity.sqrMagnitude > 0.25f);
            float threshold = wasSliding ? stopAngle : startAngle;
            if (angle <= threshold)
                return;

            if (!_hasSteepSlopeContact || angle > _steepSlopeAngle)
            {
                _steepSlopeNormal = hit.normal;
                _steepSlopeAngle = angle;
                _hasSteepSlopeContact = true;
            }
            _lastSlideNormal = hit.normal;
            _isSliding = true;
        }

        private Vector3 GetSlopeAcceleration(float deltaTime)
        {
            bool wasSliding = _isSliding;
            bool hasContact = _hasSteepSlopeContact;
            Vector3 normal = _steepSlopeNormal;
            float angle = _steepSlopeAngle;
            _hasSteepSlopeContact = false;
            _steepSlopeAngle = 0f;

            deltaTime = Mathf.Max(deltaTime, 1e-5f);
            if (IsSwimming || _physicsVelocity.y > 0.1f)
            {
                // A rising character must not inherit or start a downhill slide from
                // the ground probe/collision callbacks during a jump or upward impulse.
                _isSliding = false;
                _lastSlideNormal = Vector3.zero;
                return Vector3.zero;
            }

            // Slide friction is a ground-contact force. Do not keep applying it after
            // walking/falling off the slope; preserve horizontal momentum in the air.
            if (!_hasCurrentGroundContact)
            {
                _isSliding = false;
                _lastSlideNormal = Vector3.zero;
                return Vector3.zero;
            }

            if (hasContact)
            {
                float startAngle = _controller != null ? _controller.slopeLimit : 55f;
                float stopAngle = Mathf.Max(0f, startAngle - SlopeSlideStopHysteresisDegrees);
                float threshold = wasSliding ? stopAngle : startAngle;
                if (angle > threshold)
                {
                    Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal);
                    if (downhill.sqrMagnitude > 0.0001f)
                    {
                        float gravityAlongSlope = -EffectiveGravity * Mathf.Sin(angle * Mathf.Deg2Rad);
                        float acceleration = Mathf.Min(Mathf.Max(0f, SlopeSlideAcceleration), gravityAlongSlope);
                        _lastSlideNormal = normal;
                        _isSliding = true;
                        return downhill.normalized * acceleration;
                    }
                }
            }

            if (wasSliding && _lastSlideNormal.sqrMagnitude > 0.0001f)
            {
                Vector3 tangentVelocity = Vector3.ProjectOnPlane(_physicsVelocity, _lastSlideNormal);
                float tangentSpeed = tangentVelocity.magnitude;
                if (tangentSpeed > 0.01f)
                {
                    _isSliding = true;
                    float deceleration = Mathf.Min(Mathf.Max(0f, SlopeSlideStopDeceleration), tangentSpeed / deltaTime);
                    return -tangentVelocity.normalized * deceleration;
                }
            }

            _isSliding = false;
            _lastSlideNormal = Vector3.zero;
            return Vector3.zero;
        }

        private void CameraRotation()
        {
            if (_input == null || CinemachineCameraTarget == null)
                return;

            if (LockCameraPosition)
            {
                if (_input.lookFromMouse)
                    _input.look = Vector2.zero;
                return;
            }

            if (_input.look.sqrMagnitude >= _threshold)
            {
                // Mouse delta is a per-frame displacement; gamepad stick input is a rate.
                float deltaTimeMultiplier = _input.lookFromMouse ? 1.0f : Time.deltaTime;
                float yawDelta = _input.look.x * RotationSpeed * deltaTimeMultiplier;
                _cinemachineTargetPitch += _input.look.y * RotationSpeed * deltaTimeMultiplier;

                // In first person, yaw belongs to the player capsule; pitch belongs to the camera target.
                if (Mathf.Abs(yawDelta) > 0.0001f)
                    transform.Rotate(Vector3.up * yawDelta, Space.World);
            }

            _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);
            CinemachineCameraTarget.transform.localRotation =
                Quaternion.Euler(_cinemachineTargetPitch + CameraAngleOverride, 0f, 0f);

            // Consume mouse displacement once; gamepad values remain active until released.
            if (_input.lookFromMouse)
                _input.look = Vector2.zero;
        }

        private const float MaxPhysicsDeltaTime = 0.05f;

        private void Move()
        {
            // Keep the single CharacterController.Move integration bounded after a frame hitch.
            // Timers still use real Time.deltaTime; only velocity/acceleration integration is capped.
            float deltaTime = Mathf.Clamp(Time.deltaTime, 1e-5f, MaxPhysicsDeltaTime);
            Vector3 direction = transform.right * _input.move.x + transform.forward * _input.move.y;
            if (direction.sqrMagnitude > 1f)
                direction.Normalize();

            bool wasSwimming = IsSwimming;
            Vector3 actualVelocity = _controller.velocity;
            Vector3 waterProbeVelocity = wasSwimming ? _physicsVelocity : actualVelocity;
            Vector3 waterAcceleration = _waterMovement != null
                ? _waterMovement.GetMovementAcceleration(
                    waterProbeVelocity, BodyMassKg, -EffectiveGravity, deltaTime)
                : Vector3.zero;
            bool swimming = IsSwimming;

            bool sprinting = _input.sprint && (Grounded || swimming);
            float targetSpeed = sprinting
                ? (swimming ? SwimmingSprintSpeed : SprintSpeed)
                : (swimming ? SwimmingMoveSpeed : MoveSpeed);
            if (_input.move == Vector2.zero)
                targetSpeed = 0f;

            float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0f, _controller.velocity.z).magnitude;
            float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;
            const float speedOffset = 0.1f;
            if (currentHorizontalSpeed < targetSpeed - speedOffset ||
                currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude,
                    deltaTime * SpeedChangeRate);
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f)
                _animationBlend = 0f;

            Vector3 controlledVelocity = direction * _speed;

            // Preserve actual momentum when crossing between direct ground control
            // and force-integrated swimming control. This avoids a velocity snap.
            if (!wasSwimming && swimming)
            {
                _physicsVelocity.x = actualVelocity.x;
                _physicsVelocity.z = actualVelocity.z;
            }
            else if (wasSwimming && !swimming)
            {
                _physicsVelocity.x = actualVelocity.x - controlledVelocity.x;
                _physicsVelocity.z = actualVelocity.z - controlledVelocity.z;
            }

            Vector3 swimPropulsionAcceleration = Vector3.zero;
            if (swimming)
            {
                // Swimming input is propulsion, while water drag still opposes the body's
                // actual velocity. MoveTowards bounds the available thrust in m/s^2.
                Vector3 currentSwimVelocity = new Vector3(_physicsVelocity.x, 0f, _physicsVelocity.z);
                Vector3 currentWaterVelocity = _waterMovement != null
                    ? _waterMovement.WaterVelocity
                    : Vector3.zero;
                Vector3 targetSwimVelocity = new Vector3(
                    currentWaterVelocity.x + controlledVelocity.x,
                    0f,
                    currentWaterVelocity.z + controlledVelocity.z);
                Vector3 nextSwimVelocity = Vector3.MoveTowards(
                    currentSwimVelocity, targetSwimVelocity,
                    Mathf.Max(0f, SwimmingAcceleration) * deltaTime);
                swimPropulsionAcceleration = (nextSwimVelocity - currentSwimVelocity) / deltaTime;
            }

            Vector3 slopeAcceleration = GetSlopeAcceleration(deltaTime);
            Vector3 totalAcceleration = Vector3.up * EffectiveGravity + waterAcceleration +
                                        slopeAcceleration + swimPropulsionAcceleration;

            if (_hasCurrentGroundContact && swimming && _physicsVelocity.y < 0f)
                _physicsVelocity.y = 0f;
            else if (_hasCurrentGroundContact && !swimming && _physicsVelocity.y < 0f)
                _physicsVelocity.y = -Mathf.Max(0f, GroundStickSpeed);

            _physicsVelocity += totalAcceleration * deltaTime;
            _physicsVelocity.y = Mathf.Max(TerminalVelocity, _physicsVelocity.y);

            if (_isSliding && _lastSlideNormal.sqrMagnitude > 0.0001f)
            {
                Vector3 normalVelocity = Vector3.Project(_physicsVelocity, _lastSlideNormal);
                Vector3 tangentVelocity = Vector3.ProjectOnPlane(_physicsVelocity, _lastSlideNormal);
                float maxSlideSpeed = Mathf.Max(0f, SlopeSlideMaxSpeed);
                if (tangentVelocity.magnitude > maxSlideSpeed)
                    _physicsVelocity = normalVelocity + tangentVelocity.normalized * maxSlideSpeed;
            }

            if (!swimming && !_isSliding)
            {
                float friction = _hasCurrentGroundContact
                    ? Mathf.Max(0f, GroundExternalFriction)
                    : Mathf.Max(0f, AirExternalFriction);
                Vector3 horizontalVelocity = new Vector3(_physicsVelocity.x, 0f, _physicsVelocity.z);
                float horizontalSpeed = horizontalVelocity.magnitude;
                if (horizontalSpeed > 1e-5f && friction > 0f)
                {
                    float remainingSpeed = Mathf.Max(0f, horizontalSpeed - friction * deltaTime);
                    float scale = remainingSpeed / horizontalSpeed;
                    _physicsVelocity.x *= scale;
                    _physicsVelocity.z *= scale;
                }
            }

            Vector3 movementVelocity = swimming ? _physicsVelocity : controlledVelocity + _physicsVelocity;
            _controller.Move(movementVelocity * deltaTime);

            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, _animationBlend);
                _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
            }
        }

        private void CacheAnimator()
        {
            if (_animatorSearchCompleted)
                return;

            _animator = GetComponentInChildren<Animator>(true);
            _hasAnimator = _animator != null;
            _animatorSearchCompleted = true;
        }

        private void JumpAndGravity()
        {
            float deltaTime = Time.deltaTime;
            if (Grounded)
            {
                _fallTimeoutDelta = FallTimeout;
                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                if (_physicsVelocity.y < 0f)
                    _physicsVelocity.y = IsSwimming ? 0f : -Mathf.Max(0f, GroundStickSpeed);
            }
            else
            {
                if (_fallTimeoutDelta >= 0f)
                    _fallTimeoutDelta -= deltaTime;
                else if (_hasAnimator)
                    _animator.SetBool(_animIDFreeFall, true);
            }

            bool jumped = false;
            bool canCoyoteJump = _timeSinceGrounded <= CoyoteTime;
            if (_input.jump && canCoyoteJump && _jumpTimeoutDelta <= 0f)
            {
                float jumpHeight = JumpHeight;
                if (float.IsNaN(jumpHeight) || float.IsInfinity(jumpHeight) || jumpHeight < 0f)
                    jumpHeight = 0f;
                _physicsVelocity.y = Mathf.Sqrt(jumpHeight * -2f * EffectiveGravity);
                _timeSinceGrounded = CoyoteTime + 1f;
                _hasCurrentGroundContact = false;
                _hasBeenGrounded = true;
                _hasBeenAirborne = true;
                Grounded = false;
                _jumpTimeoutDelta = JumpTimeout;
                _suppressNextLandingEvent = false;
                JumpStarted?.Invoke();
                jumped = true;

                if (_hasAnimator)
                    _animator.SetBool(_animIDJump, true);
            }

            if (_jumpTimeoutDelta > 0f)
                _jumpTimeoutDelta = Mathf.Max(0f, _jumpTimeoutDelta - deltaTime);

            if (!Grounded && !jumped && !canCoyoteJump)
                _input.jump = false;
        }

        private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
        {
            if (lfAngle < -360f) lfAngle += 360f;
            if (lfAngle > 360f) lfAngle -= 360f;
            return Mathf.Clamp(lfAngle, lfMin, lfMax);
        }

        private void OnDrawGizmosSelected()
        {
            Color transparentGreen = new Color(0.0f, 1.0f, 0.0f, 0.35f);
            Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

            if (Grounded) Gizmos.color = transparentGreen;
            else Gizmos.color = transparentRed;

            // when selected, draw a gizmo in the position of, and matching radius of, the grounded collider
            Gizmos.DrawSphere(
                new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z),
                GroundedRadius);
        }

    }
}
