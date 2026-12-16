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

        [Header("Mouse Cursor Settings")]
        public bool cursorLocked = true;
        public bool cursorInputForLook = true;

        bool uiFocus;

#if ENABLE_INPUT_SYSTEM
        public void OnMove(InputValue value)
        {
            if (!uiFocus) MoveInput(value.Get<Vector2>());
        }

        public void OnLook(InputValue value)
        {
            if (cursorInputForLook && !uiFocus)
            {
                lookFromTouch = false;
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
            }

            SetCursorState(uiFocus ? false : cursorLocked);
        }

        public void MoveInput(Vector2 newMoveDirection)
        {
            if (!uiFocus) move = newMoveDirection;
        }

        public void LookInput(Vector2 newLookDirection)
        {
            if (!uiFocus) look = newLookDirection;
        }

        public void JumpInput(bool newJumpState)
        {
            if (!uiFocus) jump = newJumpState;
        }

        public void SprintInput(bool newSprintState)
        {
            if (!uiFocus) sprint = newSprintState;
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
