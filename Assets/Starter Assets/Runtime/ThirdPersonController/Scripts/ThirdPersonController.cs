using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/* Note: animations are called via the controller for both the character and capsule using animator null checks
 */

namespace StarterAssets
{
    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("Move speed of the character in m/s")]
        public float MoveSpeed = 2.0f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 5.335f;

        [Tooltip("How fast the character turns to face movement direction")]
        [Range(0.0f, 0.3f)]
        public float RotationSmoothTime = 0.12f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 10.0f;

        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;
        [Range(0, 1)] public float FootstepAudioVolume = 0.5f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.2f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -15.0f;

        [Space(10)]
        [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
        public float JumpTimeout = 0.50f;

        [Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
        public float FallTimeout = 0.15f;

        [Header("Swimming")]
        [Min(0.5f)] public float SwimSpeed = 2.1f;
        [Min(0.5f)] public float SwimSprintSpeed = 3.1f;
        [Min(0.1f)] public float SwimAcceleration = 4.5f;
        [Min(0.1f)] public float SwimBuoyancy = 8f;
        [Min(0.1f)] public float SwimDamping = 4.2f;
        [Min(0.2f)] public float SwimSurfaceOffset = 0.78f;
        [Min(0.1f)] public float SwimDiveDepth = 1.35f;
        [Min(0.5f)] public float SwimVerticalSpeed = 2.2f;

        [Header("Crouch")]
        [Min(0.5f)] public float CrouchHeight = 1.15f;
        [Min(0.1f)] public float CrouchSpeed = 1.45f;
        [Min(1f)] public float CrouchTransitionSpeed = 4.5f;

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
        private float _cinemachineTargetYaw;
        private float _cinemachineTargetPitch;

        // player
        private float _speed;
        private float _animationBlend;
        private float _targetRotation = 0.0f;
        private float _rotationVelocity;
        private float _verticalVelocity;
        private bool _isSwimming;
        private float _swimSurfaceY;
        private float _swimVerticalVelocity;
        private bool _swimJumpWasPressed;
        private float _terminalVelocity = -53.0f;

        // timeout deltatime
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        // animation IDs
        private int _animIDSpeed;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;
        private int _animIDCrouch;

        private float _standingHeight;
        private Vector3 _standingCenter;
        private Vector3 _standingCameraTargetLocalPosition;
        private bool _hasStandingCameraTargetPosition;

#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
#endif
        private Animator _animator;
        private CharacterController _controller;
        private StarterAssetsInputs _input;
        private GameObject _mainCamera;

        private const float _threshold = 0.01f;

        private bool _hasAnimator;
        private bool _hasCrouchParameter;
        private readonly Collider[] _standUpHits = new Collider[16];

        private bool IsCurrentDeviceMouse
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return _playerInput.currentControlScheme == "KeyboardMouse";
#else
				return false;
#endif
            }
        }


        private void Awake()
        {
            // get a reference to our main camera
            if (_mainCamera == null)
            {
                _mainCamera = GameObject.FindGameObjectWithTag("MainCamera");
            }
        }

        private void Start()
        {
            _cinemachineTargetYaw = CinemachineCameraTarget.transform.rotation.eulerAngles.y;
            
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<StarterAssetsInputs>();
            AssignAnimationIDs();
            CacheAnimator();

            _standingHeight = _controller.height;
            _standingCenter = _controller.center;
            if (CinemachineCameraTarget != null)
            {
                _standingCameraTargetLocalPosition = CinemachineCameraTarget.transform.localPosition;
                _hasStandingCameraTargetPosition = true;
            }
#if ENABLE_INPUT_SYSTEM
            _playerInput = GetComponent<PlayerInput>();
#else
			Debug.LogError( "Starter Assets package is missing dependencies. Please use Tools/Starter Assets/Reinstall Dependencies to fix it");
#endif

            // reset our timeouts on start
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;
        }

        private void Update()
        {
            if (_animator == null) CacheAnimator();

            if (_isSwimming)
            {
                SwimMove();
                return;
            }

            JumpAndGravity();
            GroundedCheck();
            UpdateCrouch();
            Move();
        }

        private void LateUpdate()
        {
            CameraRotation();
        }

        /// <summary>True while the player is moving in deep water.</summary>
        public bool IsSwimming => _isSwimming;

        /// <summary>Updates the sampled wave height and switches the existing controller into swim mode.</summary>
        public void SetSwimming(bool swimming, float waterSurfaceY)
        {
            _swimSurfaceY = waterSurfaceY;
            if (_isSwimming == swimming)
                return;

            _isSwimming = swimming;
            _verticalVelocity = 0f;
            _swimVerticalVelocity = 0f;
            _swimJumpWasPressed = false;
            _speed = 0f;
            _animationBlend = 0f;

            if (_isSwimming)
            {
                if (_controller != null && _standingHeight > 0f)
                {
                    _controller.height = _standingHeight;
                    _controller.center = _standingCenter;
                }

                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                    _animator.SetBool(_animIDGrounded, true);
                }
            }
            else
            {
                _verticalVelocity = -1.25f;
                if (_input != null)
                    _input.jump = false;
            }
        }

        /// <summary>Clears residual movement after a recovery or scripted teleport.</summary>
        public void ResetAfterTeleport()
        {
            _isSwimming = false;
            _swimSurfaceY = 0f;
            _swimVerticalVelocity = 0f;
            _swimJumpWasPressed = false;
            _verticalVelocity = 0f;
            _speed = 0f;
            _animationBlend = 0f;
            _rotationVelocity = 0f;
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;

            if (_input != null)
            {
                _input.move = Vector2.zero;
                _input.look = Vector2.zero;
                _input.jump = false;
                _input.sprint = false;
                _input.crouch = false;
            }
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeed = Animator.StringToHash("Speed");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
            _animIDCrouch = Animator.StringToHash("Crouch");
        }

        private void GroundedCheck()
        {
            // set sphere position, with offset
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset,
                transform.position.z);
            Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers,
                QueryTriggerInteraction.Ignore);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        private void CameraRotation()
        {
            // if there is an input and camera position is not fixed
            if (_input.look.sqrMagnitude >= _threshold && !LockCameraPosition)
            {
                //Don't multiply mouse input by Time.deltaTime;
                float deltaTimeMultiplier = _input.lookFromTouch ? Time.deltaTime : 1.0f;

                _cinemachineTargetYaw += _input.look.x * deltaTimeMultiplier;
                _cinemachineTargetPitch += _input.look.y * deltaTimeMultiplier;
            }

            // clamp our rotations so our values are limited 360 degrees
            _cinemachineTargetYaw = ClampAngle(_cinemachineTargetYaw, float.MinValue, float.MaxValue);
            _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);

            // Cinemachine will follow this target
            CinemachineCameraTarget.transform.rotation = Quaternion.Euler(_cinemachineTargetPitch + CameraAngleOverride,
                _cinemachineTargetYaw, 0.0f);
        }

        private void SwimMove()
        {
            if (_controller == null || _input == null)
                return;

            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            // Swimming always uses the standing capsule. C is a dive input, not a crouch pose.
            if (_standingHeight > 0f && Mathf.Abs(_controller.height - _standingHeight) > 0.01f)
            {
                _controller.height = _standingHeight;
                _controller.center = _standingCenter;
            }

            Transform cameraTransform = _mainCamera != null ? _mainCamera.transform : transform;
            Vector3 cameraForward = cameraTransform.forward.normalized;

            // Keep horizontal steering on the water plane; camera pitch contributes to vertical swimming.
            Vector3 planarForward = Vector3.ProjectOnPlane(cameraForward, Vector3.up);
            if (planarForward.sqrMagnitude < 0.0001f)
                planarForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            planarForward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, planarForward).normalized;

            Vector3 direction = planarForward * _input.move.y + right * _input.move.x;
            direction = Vector3.ClampMagnitude(direction, 1f);

            if (direction.sqrMagnitude > 0.001f)
            {
                _targetRotation = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                float rotation = Mathf.SmoothDampAngle(
                    transform.eulerAngles.y, _targetRotation, ref _rotationVelocity, RotationSmoothTime);
                transform.rotation = Quaternion.Euler(0f, rotation, 0f);
            }

            float inputMagnitude = _input.analogMovement ? Mathf.Clamp01(_input.move.magnitude) : 1f;
            float targetSpeed = _input.move == Vector2.zero
                ? 0f
                : (_input.sprint ? SwimSprintSpeed : SwimSpeed) * inputMagnitude;
            _speed = Mathf.MoveTowards(_speed, targetSpeed, SwimAcceleration * deltaTime);

            // Space rises, C dives. Looking up/down and swimming forward also adds vertical movement.
            float verticalInput = Mathf.Clamp(
                (_input.move.y * cameraForward.y) +
                (_input.jump ? 1f : 0f) -
                (_input.crouch ? 1f : 0f),
                -1f, 1f);

            float surfaceTargetY = _swimSurfaceY - SwimSurfaceOffset;
            float diveLimitY = surfaceTargetY - SwimDiveDepth;

            // Hold the depth limits without fighting the buoyancy spring while the input remains pressed.
            bool holdingDiveLimit = verticalInput < 0f && transform.position.y <= diveLimitY;
            bool holdingRiseLimit = verticalInput > 0f && transform.position.y >= surfaceTargetY + 0.15f;
            if (holdingDiveLimit || holdingRiseLimit)
                verticalInput = 0f;

            if (holdingDiveLimit || holdingRiseLimit)
            {
                _swimVerticalVelocity = 0f;
            }
            else if (Mathf.Abs(verticalInput) > 0.05f)
            {
                float verticalTargetSpeed = verticalInput * SwimVerticalSpeed;
                _swimVerticalVelocity = Mathf.MoveTowards(
                    _swimVerticalVelocity, verticalTargetSpeed, SwimAcceleration * deltaTime);
            }
            else
            {
                // With no vertical input, buoyancy returns the character smoothly to the surface-swim depth.
                float heightError = surfaceTargetY - transform.position.y;
                float verticalAcceleration = Mathf.Clamp(
                    heightError * SwimBuoyancy - _swimVerticalVelocity * SwimDamping,
                    -12f, 12f);
                _swimVerticalVelocity = Mathf.Clamp(
                    _swimVerticalVelocity + verticalAcceleration * deltaTime,
                    -SwimVerticalSpeed, SwimVerticalSpeed);
            }

            Vector3 motion = direction * _speed + Vector3.up * _swimVerticalVelocity;
            CollisionFlags flags = _controller.Move(motion * deltaTime);
            if ((flags & CollisionFlags.Above) != 0 && _swimVerticalVelocity > 0f)
                _swimVerticalVelocity = 0f;
            if ((flags & CollisionFlags.Below) != 0 && _swimVerticalVelocity < 0f)
                _swimVerticalVelocity = 0f;

            // No authored swim clip is present; prevent land locomotion from playing while in water.
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, true);
                _animator.SetBool(_animIDJump, false);
                _animator.SetBool(_animIDFreeFall, false);
                _animator.SetFloat(_animIDSpeed, 0f);
                _animator.SetFloat(_animIDMotionSpeed, 0f);
            }
        }

        private void Move()
        {
            // set target speed based on move speed, sprint speed and if sprint is pressed
            bool isCrouched = _standingHeight > 0f && _controller.height < _standingHeight - 0.05f;
            float targetSpeed = isCrouched ? CrouchSpeed : (_input.sprint ? SprintSpeed : MoveSpeed);

            // a simplistic acceleration and deceleration designed to be easy to remove, replace, or iterate upon

            // note: Vector2's == operator uses approximation so is not floating point error prone, and is cheaper than magnitude
            // if there is no input, set the target speed to 0
            if (_input.move == Vector2.zero) targetSpeed = 0.0f;

            // a reference to the players current horizontal velocity
            float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;

            float speedOffset = 0.1f;
            float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;

            // accelerate or decelerate to target speed
            if (currentHorizontalSpeed < targetSpeed - speedOffset ||
                currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                // creates curved result rather than a linear one giving a more organic speed change
                // note T in Lerp is clamped, so we don't need to clamp our speed
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude,
                    Time.deltaTime * SpeedChangeRate);

                // round speed to 3 decimal places
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, Time.deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f) _animationBlend = 0f;

            // normalise input direction
            Vector3 inputDirection = new Vector3(_input.move.x, 0.0f, _input.move.y).normalized;

            // note: Vector2's != operator uses approximation so is not floating point error prone, and is cheaper than magnitude
            // if there is a move input rotate player when the player is moving
            if (_input.move != Vector2.zero)
            {
                _targetRotation = Mathf.Atan2(inputDirection.x, inputDirection.z) * Mathf.Rad2Deg +
                                  _mainCamera.transform.eulerAngles.y;
                float rotation = Mathf.SmoothDampAngle(transform.eulerAngles.y, _targetRotation, ref _rotationVelocity,
                    RotationSmoothTime);

                // rotate to face input direction relative to camera position
                transform.rotation = Quaternion.Euler(0.0f, rotation, 0.0f);
            }


            Vector3 targetDirection = Quaternion.Euler(0.0f, _targetRotation, 0.0f) * Vector3.forward;

            // move the player
            _controller.Move(targetDirection.normalized * (_speed * Time.deltaTime) +
                             new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, _animationBlend);
                _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
            }
        }

        private void CacheAnimator()
        {
            _animator = GetComponentInChildren<Animator>(true);
            _hasAnimator = _animator != null;
            _hasCrouchParameter = false;

            if (!_hasAnimator) return;

            foreach (AnimatorControllerParameter parameter in _animator.parameters)
            {
                if (parameter.nameHash == _animIDCrouch &&
                    parameter.type == AnimatorControllerParameterType.Bool)
                {
                    _hasCrouchParameter = true;
                    break;
                }
            }
        }

        private void UpdateCrouch()
        {
            if (_controller == null || _standingHeight <= 0f) return;

            bool wantsCrouch = _input != null && _input.crouch && Grounded;
            float targetHeight = wantsCrouch
                ? Mathf.Clamp(CrouchHeight, _controller.radius * 2f, _standingHeight)
                : _standingHeight;

            if (!wantsCrouch && _controller.height < _standingHeight - 0.05f && !CanStandUp())
                targetHeight = _controller.height;

            _controller.height = Mathf.MoveTowards(
                _controller.height,
                targetHeight,
                CrouchTransitionSpeed * Time.deltaTime);

            Vector3 center = _standingCenter;
            center.y -= (_standingHeight - _controller.height) * 0.5f;
            _controller.center = center;

            bool isCrouched = _controller.height < _standingHeight - 0.05f;
            if (_hasCrouchParameter) _animator.SetBool(_animIDCrouch, isCrouched);

            if (_hasStandingCameraTargetPosition && CinemachineCameraTarget != null)
            {
                float crouchRatio = (_standingHeight - _controller.height) / _standingHeight;
                CinemachineCameraTarget.transform.localPosition =
                    _standingCameraTargetLocalPosition + Vector3.down * (0.55f * crouchRatio);
            }
        }

        private bool CanStandUp()
        {
            float radius = Mathf.Max(0.02f, _controller.radius - _controller.skinWidth);
            float segment = Mathf.Max(0f, _standingHeight * 0.5f - radius);
            Vector3 worldCenter = transform.position + _standingCenter;
            Vector3 bottom = worldCenter - Vector3.up * segment + Vector3.up * 0.025f;
            Vector3 top = worldCenter + Vector3.up * segment;

            int overlapCount = Physics.OverlapCapsuleNonAlloc(
                bottom,
                top,
                radius,
                _standUpHits,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore);

            // If the fixed buffer fills, conservatively stay crouched rather than risk clipping through a ceiling.
            bool blocked = overlapCount >= _standUpHits.Length;
            for (int i = 0; i < overlapCount; i++)
            {
                Collider candidate = _standUpHits[i];
                _standUpHits[i] = null;

                if (candidate == null || candidate == _controller || !candidate.enabled) continue;
                if (candidate.transform == transform || candidate.transform.IsChildOf(transform)) continue;

                blocked = true;
            }

            return !blocked;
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
                if (_input.jump && !_input.crouch && _controller.height >= _standingHeight - 0.05f &&
                    _jumpTimeoutDelta <= 0.0f)
                {
                    // the square root of H * -2 * G = how much velocity needed to reach desired height
                    _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);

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

        private void OnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                if (FootstepAudioClips.Length > 0)
                {
                    var index = Random.Range(0, FootstepAudioClips.Length);
                    AudioSource.PlayClipAtPoint(FootstepAudioClips[index], transform.TransformPoint(_controller.center), FootstepAudioVolume);
                }
            }
        }

        private void OnLand(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                AudioSource.PlayClipAtPoint(LandingAudioClip, transform.TransformPoint(_controller.center), FootstepAudioVolume);
            }
        }
    }
}