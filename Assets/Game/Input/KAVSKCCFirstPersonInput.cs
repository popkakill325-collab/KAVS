using System;
using KinematicCharacterController.Examples;
using UnityEngine;
using UnityEngine.InputSystem;
using KAVS.World.Trees.Chopping;

namespace KAVS.Character
{
    /// <summary>
    /// Bridges the project's existing Player action map to the KCC sample controller.
    /// Owns input and first-person view rotation only; locomotion stays in KCC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KAVSKCCFirstPersonInput : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private ExampleCharacterController character;
        [SerializeField] private Transform viewTransform;
        [SerializeField] private InputActionAsset sourceActionsAsset;

        [Header("View")]
        [SerializeField, Min(0.001f)] private float mouseSensitivity = 0.08f;
        [SerializeField, Min(1f)] private float gamepadLookSpeed = 180f;
        [SerializeField] private float minimumPitch = -85f;
        [SerializeField] private float maximumPitch = 85f;

        private InputActionAsset _runtimeActions;
        private InputActionMap _playerMap;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _jumpAction;
        private InputAction _sprintAction;
        private InputAction _interactAction;
        private ChopTool _chopTool;
        private bool _inputSuspended;
        private float _yaw;
        private float _pitch;

        /// <summary>
        /// Supplies runtime-created player references before the inactive player root is enabled.
        /// </summary>
        public void Configure(
            ExampleCharacterController targetCharacter,
            Transform targetView,
            InputActionAsset targetActionsAsset)
        {
            if (gameObject.activeInHierarchy)
                throw new InvalidOperationException(
                    "KAVSKCCFirstPersonInput must be configured before its GameObject is activated.");

            character = targetCharacter;
            viewTransform = targetView;
            sourceActionsAsset = targetActionsAsset;
        }

        private void Awake()
        {
            if (character == null)
                character = GetComponent<ExampleCharacterController>();

            if (character == null)
            {
                DisableWithError("ExampleCharacterController reference is missing.");
                return;
            }

            if (viewTransform == null)
            {
                Camera mainCamera = Camera.main;
                if (mainCamera != null)
                    viewTransform = mainCamera.transform;
            }

            if (viewTransform == null)
            {
                DisableWithError("First-person camera reference is missing.");
                return;
            }

            if (sourceActionsAsset == null)
            {
                DisableWithError("InputSystem_Actions InputActionAsset reference is missing.");
                return;
            }

            try
            {
                // Each local player owns an isolated action asset; no shared editor asset is mutated.
                _runtimeActions = InputActionAsset.FromJson(sourceActionsAsset.ToJson());
                if (_runtimeActions == null)
                    throw new InvalidOperationException("InputActionAsset.FromJson returned null.");

                _playerMap = _runtimeActions.FindActionMap("Player", true);
                _moveAction = _playerMap.FindAction("Move", true);
                _lookAction = _playerMap.FindAction("Look", true);
                _jumpAction = _playerMap.FindAction("Jump", true);
                _sprintAction = _playerMap.FindAction("Sprint", true);
                _interactAction = _playerMap.FindAction("Interact", true);

                Camera viewCamera = viewTransform.GetComponent<Camera>();
                if (viewCamera != null)
                {
                    _chopTool = viewCamera.GetComponent<ChopTool>();
                    if (_chopTool == null)
                        _chopTool = viewCamera.gameObject.AddComponent<ChopTool>();

                    _chopTool.view = viewCamera;
                    _chopTool.useMouse = false;
                    _chopTool.reach = 3f;
                }
            }
            catch (Exception exception)
            {
                if (_runtimeActions != null)
                {
                    Destroy(_runtimeActions);
                    _runtimeActions = null;
                }

                _playerMap = null;
                _moveAction = null;
                _lookAction = null;
                _jumpAction = null;
                _sprintAction = null;
                _interactAction = null;
                _chopTool = null;

                Debug.LogError("[KAVS KCC Input] Failed to create the Player action map.", this);
                Debug.LogException(exception, this);
                enabled = false;
                return;
            }

            _yaw = transform.eulerAngles.y;
            _pitch = 0f;
        }

        private void OnEnable()
        {
            if (_playerMap != null)
                _playerMap.Enable();

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void OnDisable()
        {
            if (_playerMap != null)
                _playerMap.Disable();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnDestroy()
        {
            if (_playerMap != null)
                _playerMap.Disable();

            if (_runtimeActions != null)
            {
                Destroy(_runtimeActions);
                _runtimeActions = null;
            }
        }

        public bool IsInputSuspended => _inputSuspended;

        /// <summary>Temporarily gives movement input exclusively to the development free camera.</summary>
        public void SetInputSuspended(bool suspended)
        {
            if (_inputSuspended == suspended) return;
            _inputSuspended = suspended;

            if (!suspended || character == null) return;

            // Clear the last cached movement/jump/sprint command so KCC does not keep
            // walking while FlyCamera consumes the same keyboard controls.
            PlayerCharacterInputs idleInputs = new PlayerCharacterInputs
            {
                CameraRotation = Quaternion.Euler(0f, _yaw, 0f)
            };
            character.SetInputs(ref idleInputs);
        }

        private void Update()
        {
            if (_inputSuspended || _playerMap == null || character == null || viewTransform == null)
                return;

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            Vector2 lookInput = Cursor.lockState == CursorLockMode.Locked
                ? _lookAction.ReadValue<Vector2>()
                : Vector2.zero;

            bool mouseLook = _lookAction.activeControl != null &&
                             _lookAction.activeControl.device is Mouse;
            float lookScale = mouseLook
                ? mouseSensitivity
                : gamepadLookSpeed * Time.unscaledDeltaTime;

            _yaw += lookInput.x * lookScale;
            _pitch = Mathf.Clamp(_pitch - lookInput.y * lookScale, minimumPitch, maximumPitch);

            // KCC owns player-root yaw; the camera child owns pitch only.
            // Setting world rotation here would fight KCC pose interpolation.
            Quaternion cameraYawRotation = Quaternion.Euler(0f, _yaw, 0f);
            viewTransform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            Vector2 move = Vector2.ClampMagnitude(_moveAction.ReadValue<Vector2>(), 1f);
            PlayerCharacterInputs inputs = new PlayerCharacterInputs
            {
                MoveAxisForward = move.y,
                MoveAxisRight = move.x,
                CameraRotation = cameraYawRotation,
                JumpDown = _jumpAction.WasPressedThisFrame(),
                SprintDown = _sprintAction.IsPressed()
            };

            character.SetInputs(ref inputs);

            if (_interactAction != null && _interactAction.WasPressedThisFrame() && _chopTool != null)
                _chopTool.TryChop(new Ray(viewTransform.position, viewTransform.forward));
        }

        private void DisableWithError(string message)
        {
            Debug.LogError("[KAVS KCC Input] " + message, this);
            enabled = false;
        }
    }
}
