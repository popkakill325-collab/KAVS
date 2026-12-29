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
        private readonly RaycastHit[] _hits = new RaycastHit[32];

        private void Update()
        {
            if (!useMouse || Time.time < _ready) return;
            if (!Pressed(out Vector2 screen)) return;
            var cam = view != null ? view : Camera.main;
            if (cam == null) return;
            var ray = Cursor.lockState == CursorLockMode.Locked
                ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : cam.ScreenPointToRay(screen);
            TryChop(ray);
        }

        public bool TryChop(Ray ray)
        {
            if (Time.time < _ready)
                return false;

            int count = Physics.SphereCastNonAlloc(
                ray,
                0.15f,
                _hits,
                reach,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int nearest = -1;
            float nearestDistance = float.MaxValue;
            Transform playerRoot = transform.root;

            for (int i = 0; i < count; i++)
            {
                Collider collider = _hits[i].collider;
                if (collider == null || collider.transform.root == playerRoot)
                    continue;

                if (_hits[i].distance < nearestDistance)
                {
                    nearestDistance = _hits[i].distance;
                    nearest = i;
                }
            }

            if (nearest < 0)
                return false;

            // The first physical hit blocks the swing even when it is not choppable.
            RaycastHit hit = _hits[nearest];
            var target = hit.collider.GetComponentInParent<IChoppable>();
            if (target == null || !target.Chop(new HitInfo(hit.point, ray.direction, damage)))
                return false;

            _ready = Time.time + Mathf.Max(0.05f, cooldown);
            return true;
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
