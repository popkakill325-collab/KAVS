using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using KAVS.World;

namespace Kavs.Player
{
    /// <summary>
    /// Switches between dedicated Cinemachine first- and third-person rigs.
    /// Both virtual cameras share the same player target and the single Main Camera/Brain.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class PlayerCameraModeController : MonoBehaviour
    {
        public enum ViewMode
        {
            ThirdPerson,
            FirstPerson
        }

        [Header("Virtual camera names")]
        [SerializeField] string thirdPersonCameraName = "PlayerFollowCamera";
        [SerializeField] string firstPersonCameraName = "PlayerFirstPersonCamera";

        [Header("Third person")]
        [SerializeField, Min(0.1f)] float thirdPersonDistance = 4.1f;
        [SerializeField] Vector3 thirdPersonShoulderOffset = new Vector3(0.72f, 0.18f, 0f);
        [SerializeField] float thirdPersonVerticalArmLength = 0.18f;
        [SerializeField, Range(0f, 1f)] float rightShoulderSide = 1f;
        [SerializeField, Range(0f, 1f)] float leftShoulderSide = 0f;
        [SerializeField, Range(40f, 85f)] float thirdPersonFieldOfView = 60f;
        [SerializeField, Range(0f, 1f)] float thirdPersonNoiseAmplitude = 0.12f;

        [Header("First person")]
        [SerializeField, Min(0.01f)] float firstPersonDistance = 0.05f;
        [SerializeField] Vector3 firstPersonShoulderOffset = new Vector3(0f, 0.12f, 0f);
        [SerializeField] float firstPersonVerticalArmLength = 0f;
        [SerializeField, Range(0f, 1f)] float firstPersonCameraSide = 0.5f;
        [SerializeField, Range(55f, 100f)] float firstPersonFieldOfView = 76f;

        [Header("Transitions")]
        [SerializeField, Range(0.1f, 1f)] float blendDuration = 0.45f;
        [SerializeField, Range(0.1f, 1f)] float shoulderSwitchSmoothTime = 0.22f;
        [SerializeField, Range(0f, 1f)] float bodyRestoreDelay = 0.4f;

        CinemachineCamera thirdPersonCamera;
        CinemachineCamera firstPersonCamera;
        CinemachineThirdPersonFollow thirdPersonRig;
        CinemachineThirdPersonFollow firstPersonRig;
        CinemachineBasicMultiChannelPerlin thirdPersonNoise;
        ThirdPersonController character;
        SkinnedMeshRenderer bodyRenderer;
        bool bodyRendererWasEnabled;
        ShadowCastingMode bodyRendererShadowCastingMode;
        bool rightShoulder = true;
        bool initialized;
        float shoulderSideVelocity;
        float bodyRestoreAt = -1f;

        ViewMode currentMode = ViewMode.ThirdPerson;
        public ViewMode CurrentMode => currentMode;
        public bool IsFirstPerson => currentMode == ViewMode.FirstPerson;

        void Start()
        {
            var cameras = FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Exclude);
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i].gameObject.name == thirdPersonCameraName)
                    thirdPersonCamera = cameras[i];
                else if (cameras[i].gameObject.name == firstPersonCameraName)
                    firstPersonCamera = cameras[i];
            }

            character = FindAnyObjectByType<ThirdPersonController>();

            if (thirdPersonCamera == null || firstPersonCamera == null)
            {
                Debug.LogError("[KAVS Camera] Both PlayerFollowCamera and PlayerFirstPersonCamera must be present in the scene.", this);
                enabled = false;
                return;
            }

            thirdPersonRig = thirdPersonCamera.GetComponent<CinemachineThirdPersonFollow>();
            firstPersonRig = firstPersonCamera.GetComponent<CinemachineThirdPersonFollow>();
            if (thirdPersonRig == null || firstPersonRig == null)
            {
                Debug.LogError("[KAVS Camera] Both virtual cameras require CinemachineThirdPersonFollow.", this);
                enabled = false;
                return;
            }

            if (character == null)
            {
                Debug.LogError("[KAVS Camera] ThirdPersonController was not found.", this);
                enabled = false;
                return;
            }

            bodyRenderer = character.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (bodyRenderer != null)
            {
                bodyRendererWasEnabled = bodyRenderer.enabled;
                bodyRendererShadowCastingMode = bodyRenderer.shadowCastingMode;
            }
            else
                Debug.LogWarning("[KAVS Camera] No character SkinnedMeshRenderer found; first-person body hiding is unavailable.", this);

            ConfigureThirdPersonCamera();
            ConfigureFirstPersonCamera();

            thirdPersonCamera.Priority = 20;
            firstPersonCamera.Priority = 10;
            SetBodyVisible(true);
            initialized = true;
        }

        void ConfigureThirdPersonCamera()
        {
            thirdPersonRig.CameraDistance = thirdPersonDistance;
            thirdPersonRig.ShoulderOffset = thirdPersonShoulderOffset;
            thirdPersonRig.VerticalArmLength = thirdPersonVerticalArmLength;
            thirdPersonRig.CameraSide = rightShoulder ? rightShoulderSide : leftShoulderSide;
            thirdPersonRig.Damping = new Vector3(0.12f, 0.16f, 0.2f);

            var lens = thirdPersonCamera.Lens;
            lens.FieldOfView = thirdPersonFieldOfView;
            lens.FarClipPlane = 1200f;
            thirdPersonCamera.Lens = lens;

            thirdPersonNoise = thirdPersonCamera.GetComponent<CinemachineBasicMultiChannelPerlin>();
            if (thirdPersonNoise != null)
                thirdPersonNoise.AmplitudeGain = thirdPersonNoiseAmplitude;
        }

        void ConfigureFirstPersonCamera()
        {
            firstPersonRig.CameraDistance = firstPersonDistance;
            firstPersonRig.ShoulderOffset = firstPersonShoulderOffset;
            firstPersonRig.VerticalArmLength = firstPersonVerticalArmLength;
            firstPersonRig.CameraSide = firstPersonCameraSide;
            firstPersonRig.Damping = new Vector3(0.04f, 0.05f, 0.04f);

            var lens = firstPersonCamera.Lens;
            lens.FieldOfView = firstPersonFieldOfView;
            lens.FarClipPlane = 1200f;
            firstPersonCamera.Lens = lens;

            var noise = firstPersonCamera.GetComponent<CinemachineBasicMultiChannelPerlin>();
            if (noise != null)
                noise.AmplitudeGain = 0f;
        }

        void Update()
        {
            if (!initialized || TerrainRuntimePanel.BlocksWorldInput)
                return;

#if ENABLE_INPUT_SYSTEM
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.vKey.wasPressedThisFrame)
                TogglePerspective();
            if (keyboard.xKey.wasPressedThisFrame)
                ToggleShoulder();
#else
            if (Input.GetKeyDown(KeyCode.V))
                TogglePerspective();
            if (Input.GetKeyDown(KeyCode.X))
                ToggleShoulder();
#endif
        }

        void LateUpdate()
        {
            if (!initialized)
                return;

            if (currentMode == ViewMode.ThirdPerson)
            {
                float targetSide = rightShoulder ? rightShoulderSide : leftShoulderSide;
                thirdPersonRig.CameraSide = Mathf.SmoothDamp(
                    thirdPersonRig.CameraSide, targetSide, ref shoulderSideVelocity,
                    shoulderSwitchSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);

                if (bodyRestoreAt >= 0f && Time.unscaledTime >= bodyRestoreAt)
                {
                    SetBodyVisible(true);
                    bodyRestoreAt = -1f;
                }
            }
        }

        public void TogglePerspective()
        {
            SetPerspective(currentMode == ViewMode.ThirdPerson
                ? ViewMode.FirstPerson
                : ViewMode.ThirdPerson);
        }

        public void SetPerspective(ViewMode mode)
        {
            if (!initialized || currentMode == mode)
                return;

            currentMode = mode;
            if (mode == ViewMode.FirstPerson)
            {
                bodyRestoreAt = -1f;
                SetBodyVisible(false);
                firstPersonCamera.Priority = 20;
                thirdPersonCamera.Priority = 10;
            }
            else
            {
                thirdPersonCamera.Priority = 20;
                firstPersonCamera.Priority = 10;
                bodyRestoreAt = Time.unscaledTime + Mathf.Max(blendDuration, bodyRestoreDelay);
            }
        }

        public void ToggleShoulder()
        {
            if (!initialized || currentMode != ViewMode.ThirdPerson)
                return;

            rightShoulder = !rightShoulder;
        }

        void SetBodyVisible(bool visible)
        {
            if (bodyRenderer == null)
                return;

            // Keep the character's ground shadow in first person while suppressing the body render pass.
            bodyRenderer.enabled = bodyRendererWasEnabled;
            bodyRenderer.shadowCastingMode = visible
                ? bodyRendererShadowCastingMode
                : bodyRendererShadowCastingMode == ShadowCastingMode.Off
                    ? ShadowCastingMode.Off
                    : ShadowCastingMode.ShadowsOnly;
        }

        void OnDisable()
        {
            if (bodyRenderer != null)
            {
                bodyRenderer.enabled = bodyRendererWasEnabled;
                bodyRenderer.shadowCastingMode = bodyRendererShadowCastingMode;
            }

            // Do not leave the camera stack in first-person priority after this controller is disabled.
            if (thirdPersonCamera != null)
                thirdPersonCamera.Priority = 20;
            if (firstPersonCamera != null)
                firstPersonCamera.Priority = 10;

            currentMode = ViewMode.ThirdPerson;
            bodyRestoreAt = -1f;
        }
    }
}
