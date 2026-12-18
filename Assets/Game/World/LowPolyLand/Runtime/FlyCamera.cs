using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LowPolyLand
{
    /// <summary>Простая камера для теста: WASD + Q/E, Shift — быстрее, правая кнопка мыши — осматриваться.</summary>
    public sealed class FlyCamera : MonoBehaviour
    {
        public float speed = 15f;
        public float fastMultiplier = 4f;
        public float lookSensitivity = 0.15f;

        float yaw, pitch;

        void OnEnable()
        {
            Vector3 e = transform.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        void Update()
        {
            Vector3 move;
            bool fast, look;
            Vector2 delta;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var ms = Mouse.current;
            if (kb == null) return;
            move = new Vector3(
                (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0),
                (kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0),
                (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
            fast = kb.leftShiftKey.isPressed;
            look = ms != null && ms.rightButton.isPressed;
            delta = ms != null ? ms.delta.ReadValue() : Vector2.zero;
#else
            move = new Vector3(
                Input.GetAxisRaw("Horizontal"),
                (Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0),
                Input.GetAxisRaw("Vertical"));
            fast = Input.GetKey(KeyCode.LeftShift);
            look = Input.GetMouseButton(1);
            delta = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
#endif
            if (look)
            {
                yaw += delta.x * lookSensitivity;
                pitch = Mathf.Clamp(pitch - delta.y * lookSensitivity, -89f, 89f);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            // Horizontal travel follows camera yaw, while Q/E always move along world Y.
            // Pitch therefore cannot turn vertical movement into a weak forward/backward vector.
            Quaternion yawRotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 direction =
                yawRotation * Vector3.right * move.x +
                Vector3.up * move.y +
                yawRotation * Vector3.forward * move.z;
            if (direction.sqrMagnitude > 1f) direction.Normalize();

            float s = speed * (fast ? fastMultiplier : 1f) * Time.deltaTime;
            transform.position += direction * s;
        }
    }
}
