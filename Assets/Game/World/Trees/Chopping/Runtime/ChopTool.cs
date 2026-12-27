using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace KAVS.World.Trees.Chopping
{
    /// <summary>
    /// Demo axe: hold the left mouse button on a tree, log or stump. A game with its own player can
    /// call TryChop from an animation event and turn useMouse off.
    /// </summary>
    [RequireComponent(typeof(WoodInventory))]
    public sealed class ChopTool : MonoBehaviour
    {
        public Camera view;
        public bool useMouse = true;
        [Tooltip("Metres. About 3 for a character; larger for a free camera demo.")]
        public float reach = 40f;
        public float cooldown = 0.35f;
        public int damage = 1;

        private float _ready;

        private void Update()
        {
            if (!useMouse || Time.time < _ready) return;
            if (!Pressed(out Vector2 screen)) return;
            var cam = view != null ? view : Camera.main;
            if (cam == null) return;
            var ray = Cursor.lockState == CursorLockMode.Locked
                ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : cam.ScreenPointToRay(screen);
            if (TryChop(ray)) _ready = Time.time + cooldown;
        }

        public bool TryChop(Ray ray)
        {
            if (!Physics.SphereCast(ray, 0.15f, out RaycastHit hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;
            var target = hit.collider.GetComponentInParent<IChoppable>();
            return target != null && target.Chop(new HitInfo(hit.point, ray.direction, damage));
        }

        private static bool Pressed(out Vector2 screen)
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            screen = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            return mouse != null && mouse.leftButton.isPressed;
#else
            screen = Input.mousePosition;
            return Input.GetMouseButton(0);
#endif
        }
    }
}
