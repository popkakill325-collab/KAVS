using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StarterAssets
{
    public class StarterAssetsInputs : MonoBehaviour
    {
        [Header("Character Input Values")]
        public Vector2 move;
        public Vector2 look;
        public bool jump;
        public bool sprint;
        public bool crouch;

        [Header("Movement Settings")]
        public bool analogMovement;
        public bool lookFromTouch;
        public bool lookFromMouse;

        [Header("Mouse Cursor Settings")]
        public bool cursorLocked = true;
        public bool cursorInputForLook = true;

        bool uiFocus;

#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;

        private void Awake()
        {
            _playerInput = GetComponent<PlayerInput>();
        }

        public void OnMove(InputValue value)
        {
            if (!uiFocus) MoveInput(value.Get<Vector2>());
        }

        public void OnLook(InputValue value)
        {
            if (cursorInputForLook && !uiFocus)
            {
                lookFromTouch = false;
                InputAction lookAction = _playerInput != null && _playerInput.currentActionMap != null
                    ? _playerInput.currentActionMap.FindAction("Look")
                    : null;
                lookFromMouse = lookAction != null && lookAction.activeControl != null &&
                                lookAction.activeControl.device is Mouse;
                LookInput(value.Get<Vector2>());
            }
        }

        public void OnJump(InputValue value)
        {
            if (!uiFocus) JumpInput(value.isPressed);
        }

        public void OnSprint(InputValue value)
        {
            if (!uiFocus) SprintInput(value.isPressed);
        }

        public void OnCrouch(InputValue value)
        {
            if (!uiFocus) CrouchInput(value.isPressed);
        }
#endif

        public void SetUiFocus(bool focused)
        {
            uiFocus = focused;
            if (uiFocus)
            {
                move = Vector2.zero;
                look = Vector2.zero;
                jump = false;
                sprint = false;
                crouch = false;
                lookFromTouch = false;
                lookFromMouse = false;
            }

            SetCursorState(uiFocus ? false : cursorLocked);
        }

        public void MoveInput(Vector2 newMoveDirection)
        {
            if (!uiFocus) move = newMoveDirection;
        }

        public void LookInput(Vector2 newLookDirection)
        {
            if (uiFocus) return;

            int sensitivityIndex = Mathf.Clamp(PlayerPrefs.GetInt("kavs.sens", 2), 0, 4);
            float sensitivity = 0.4f + sensitivityIndex * 0.4f;

            // TouchscreenInput applies the same preference before forwarding its joystick delta.
            if (!lookFromTouch && PlayerPrefs.GetInt("kavs.invertY", 0) != 0)
                newLookDirection.y = -newLookDirection.y;

            look = newLookDirection * sensitivity;
        }

        public void JumpInput(bool newJumpState)
        {
            if (!uiFocus) jump = newJumpState;
        }

        public void SprintInput(bool newSprintState)
        {
            if (uiFocus) return;

            if (PlayerPrefs.GetInt("kavs.sprint", 0) == 1)
            {
                if (newSprintState) sprint = !sprint;
            }
            else
            {
                sprint = newSprintState;
            }
        }

        public void CrouchInput(bool newCrouchState)
        {
            if (!uiFocus) crouch = newCrouchState;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            SetCursorState(uiFocus ? false : cursorLocked);
        }

        private void SetCursorState(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
