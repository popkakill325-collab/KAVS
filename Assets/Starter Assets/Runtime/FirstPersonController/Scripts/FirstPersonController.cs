using System;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/* Animation hooks remain optional so the same controller can run the capsule-only first-person player. */

namespace StarterAssets
{
    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class FirstPersonController : MonoBehaviour
    {
        public event Action JumpStarted;
        public event Action Landed;
        public bool IsSprinting => _input != null && _input.sprint;
        public bool IsSliding => _isSliding;
        public bool CanPlayFootsteps =>
            _controller != null && _controller.enabled && !_isSliding &&
            _verticalVelocity <= 0.1f && (Grounded || _controller.isGrounded);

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

        [Header("Slope Movement")]
        [Tooltip("Acceleration applied downhill on surfaces steeper than the CharacterController slope limit.")]
        [Min(0f)] public float SlopeSlideAcceleration = 8f;

        [Tooltip("Maximum downhill speed while sliding.")]
        [Min(0f)] public float SlopeSlideMaxSpeed = 8f;

        [Tooltip("Deceleration after leaving a steep slope.")]
        [Min(0f)] public float SlopeSlideStopDeceleration = 16f;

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
        private float _verticalVelocity;
        private float _terminalVelocity = -53.0f;
        private Vector3 _slopeSlideVelocity;
        private Vector3 _steepSlopeNormal;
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

        private const float _threshold = 0.01f;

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

            JumpAndGravity();
            GroundedCheck();
            Move();
        }

        private void LateUpdate()
        {
            CameraRotation();
        }

        /// <summary>Clears residual movement after a recovery or scripted teleport.</summary>
        public void ResetAfterTeleport()
        {
            _verticalVelocity = 0f;
            _slopeSlideVelocity = Vector3.zero;
            _steepSlopeNormal = Vector3.zero;
            _hasSteepSlopeContact = false;
            _isSliding = false;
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
            // set sphere position, with offset
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset,
                transform.position.z);
            bool wasGrounded = Grounded;
            Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers,
                QueryTriggerInteraction.Ignore);
            if (!wasGrounded && Grounded)
            {
                if (_suppressNextLandingEvent)
                    _suppressNextLandingEvent = false;
                else
                    Landed?.Invoke();
            }

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_controller == null || hit.normal.y <= 0.05f)
                return;

            float angle = Vector3.Angle(Vector3.up, hit.normal);
            if (angle <= _controller.slopeLimit || angle >= 88f)
                return;

            // Ignore steep contacts high on the capsule; sliding is for supporting ground,
            // not for brushing against a wall at chest height.
            float contactHeight = hit.point.y - _controller.bounds.min.y;
            if (contactHeight > _controller.radius * 1.25f)
                return;

            if (!_hasSteepSlopeContact || hit.normal.y < _steepSlopeNormal.y)
            {
                _steepSlopeNormal = hit.normal;
                _hasSteepSlopeContact = true;
            }

            if (_verticalVelocity <= 0.1f)
                _isSliding = true;
        }

        private void UpdateSlopeSlide()
        {
            bool hasContact = _hasSteepSlopeContact;
            Vector3 normal = _steepSlopeNormal;
            _hasSteepSlopeContact = false;
            _isSliding = false;

            float deltaTime = Time.deltaTime;
            if (hasContact && _verticalVelocity <= 0.1f)
            {
                Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal);
                if (downhill.sqrMagnitude > 0.0001f)
                {
                    float angle = Vector3.Angle(Vector3.up, normal);
                    float gravityAlongSlope = Mathf.Abs(Gravity) * Mathf.Sin(angle * Mathf.Deg2Rad);
                    float acceleration = Mathf.Min(Mathf.Max(0f, SlopeSlideAcceleration), gravityAlongSlope);

                    _slopeSlideVelocity = Vector3.ProjectOnPlane(_slopeSlideVelocity, normal);
                    _slopeSlideVelocity = Vector3.ClampMagnitude(
                        _slopeSlideVelocity + downhill.normalized * acceleration * deltaTime,
                        Mathf.Max(0f, SlopeSlideMaxSpeed));

                    _isSliding = _slopeSlideVelocity.sqrMagnitude > 0.01f;
                    return;
                }
            }

            _slopeSlideVelocity = Vector3.MoveTowards(
                _slopeSlideVelocity,
                Vector3.zero,
                Mathf.Max(0f, SlopeSlideStopDeceleration) * deltaTime);
            _isSliding = _slopeSlideVelocity.sqrMagnitude > 0.25f;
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

        private void Move()
        {
            float targetSpeed = _input.sprint ? SprintSpeed : MoveSpeed;
            if (_input.move == Vector2.zero)
                targetSpeed = 0f;

            float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;
            float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;
            const float speedOffset = 0.1f;

            if (currentHorizontalSpeed < targetSpeed - speedOffset ||
                currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude,
                    Time.deltaTime * SpeedChangeRate);
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, Time.deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f)
                _animationBlend = 0f;

            // Mouse controls yaw; WASD moves relative to that heading without turning the capsule.
            Vector3 direction = transform.right * _input.move.x + transform.forward * _input.move.y;
            if (direction.sqrMagnitude > 1f)
                direction.Normalize();

            UpdateSlopeSlide();
            Vector3 movementVelocity = direction * _speed +
                                       Vector3.up * _verticalVelocity +
                                       _slopeSlideVelocity;
            _controller.Move(movementVelocity * Time.deltaTime);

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
            if (Grounded)
            {
                // reset the fall timeout timer
                _fallTimeoutDelta = FallTimeout;

                // update animator if using character
                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                // stop our velocity dropping infinitely when grounded
                if (_verticalVelocity < 0.0f)
                {
                    _verticalVelocity = -2f;
                }

                // Jump
                if (_input.jump && _jumpTimeoutDelta <= 0.0f)
                {
                    // the square root of H * -2 * G = how much velocity needed to reach desired height
                    _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);
                    _suppressNextLandingEvent = false;
                    JumpStarted?.Invoke();

                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDJump, true);
                    }
                }

                // jump timeout
                if (_jumpTimeoutDelta >= 0.0f)
                {
                    _jumpTimeoutDelta -= Time.deltaTime;
                }
            }
            else
            {
                // reset the jump timeout timer
                _jumpTimeoutDelta = JumpTimeout;

                // fall timeout
                if (_fallTimeoutDelta >= 0.0f)
                {
                    _fallTimeoutDelta -= Time.deltaTime;
                }
                else
                {
                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDFreeFall, true);
                    }
                }

                // if we are not grounded, do not jump
                _input.jump = false;
            }

            // apply gravity over time if above terminal (multiply by delta time twice to linearly speed up over time)
            if (_verticalVelocity > _terminalVelocity)
            {
                _verticalVelocity += Gravity * Time.deltaTime;
            }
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
