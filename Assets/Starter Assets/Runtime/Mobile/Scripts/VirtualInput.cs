using StarterAssets;
using UnityEngine;

namespace StarterAssets
{
    public class VirtualInput : MonoBehaviour
    {
        [Header("Output")]
        public StarterAssetsInputs StarterAssetsInputs;

        private StarterAssetsInputs TargetInputs
        {
            get
            {
                if (StarterAssetsInputs == null)
                {
                    GameObject player = GameObject.FindGameObjectWithTag("Player");
                    if (player != null)
                        StarterAssetsInputs = player.GetComponent<StarterAssetsInputs>();
                }

                return StarterAssetsInputs;
            }
        }

        public void VirtualMoveInput(Vector2 virtualMoveDirection)
        {
            TargetInputs?.MoveInput(virtualMoveDirection);
        }

        public void VirtualLookInput(Vector2 virtualLookDirection)
        {
            if (TargetInputs == null) return;
            TargetInputs.lookFromTouch = true;
            TargetInputs.lookFromMouse = false;
            TargetInputs.LookInput(virtualLookDirection);
        }

        public void VirtualJumpInput(bool virtualJumpState)
        {
            TargetInputs?.JumpInput(virtualJumpState);
        }

        public void VirtualSprintInput(bool virtualSprintState)
        {
            TargetInputs?.SprintInput(virtualSprintState);
        }

        public void VirtualCrouchInput(bool virtualCrouchState)
        {
            TargetInputs?.CrouchInput(virtualCrouchState);
        }
    }
}
