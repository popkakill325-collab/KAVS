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

            IChoppable nearestTarget = null;
            RaycastHit nearestHit = default;
            float nearestDistance = float.MaxValue;
            Transform playerRoot = transform.root;

            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = _hits[i];
                Collider collider = candidate.collider;
                if (collider == null || collider.transform.root == playerRoot)
                    continue;

                // Physics can report non-interactive props before the tree behind them.
                // Select the nearest valid chopping target, not merely the nearest collider.
                IChoppable candidateTarget = collider.GetComponentInParent<IChoppable>();
                if (candidateTarget == null || candidate.distance >= nearestDistance)
                    continue;

                nearestDistance = candidate.distance;
                nearestHit = candidate;
                nearestTarget = candidateTarget;
            }

            if (nearestTarget == null ||
                !nearestTarget.Chop(new HitInfo(nearestHit.point, ray.direction, damage)))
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
