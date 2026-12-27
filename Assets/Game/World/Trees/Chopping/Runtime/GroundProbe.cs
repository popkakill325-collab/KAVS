using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Finds static ground, looking through logs, trees, stumps and characters.</summary>
    internal static class GroundProbe
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[24];

        public static bool Find(Vector3 position, out float height, out Vector3 normal)
        {
            height = 0f;
            normal = Vector3.up;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 1.5f, Vector3.down, Hits, 40f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider c = Hits[i].collider;
                if (Hits[i].distance >= best || c.attachedRigidbody != null || c is CharacterController ||
                    c.name == "TrunkCollider" ||   // trees that are not choppable
                    c.GetComponentInParent<ChopTarget>() != null) continue;
                best = Hits[i].distance;
                height = Hits[i].point.y;
                normal = Hits[i].normal;
            }
            return best < float.MaxValue;
        }
    }
}
