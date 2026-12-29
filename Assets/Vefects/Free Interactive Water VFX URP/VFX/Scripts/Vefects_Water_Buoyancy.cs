using UnityEngine;

namespace Vefects
{
    /// <summary>Add it to any object and it floats. With a Rigidbody it gets real forces; without one, it follows the surface.</summary>
    [AddComponentMenu("Vefects/Vefects Water Buoyancy")]
    public class Vefects_Water_Buoyancy : MonoBehaviour
    {
        [Header("Buoyancy")]
        [Tooltip("The water to float in. Empty = it finds the one it falls into")]
        public Vefects_Water Water;
        [Tooltip("Off = the object only makes ripples")]
        public bool Floats = true;
        [Range(0.05f, 1), Tooltip("Rigidbody: how much of it is under the water at rest. 0.2 cork, 0.5 plastic, 0.95 wood soaked in water")]
        public float Submerged = 0.5f;
        [Range(0, 10), Tooltip("Rigidbody: how much the water slows it down")]
        public float Damping = 2.5f;
        [Tooltip("No Rigidbody: metres above the surface")]
        public float Height_Offset = 0;
        [Range(0, 20), Tooltip("No Rigidbody: how closely it follows the surface")]
        public float Follow_Speed = 5;

        [Header("Ripples")]
        [Tooltip("When it falls in and when it moves")]
        public bool Makes_Ripples = true;
        [Range(0, 4), Tooltip("Multiplies its ripples")]
        public float Ripple_Size = 1;

        /// <summary>True while it touches the water.</summary>
        public bool In_Water { get; private set; }

        static readonly Vector3[] Corners = { new Vector3(1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, 1), new Vector3(-1, 0, -1) };
        Rigidbody body; Vector3 extent = Vector3.one * 0.5f, last_place, water_normal = Vector3.up; float water_height, wake_time, search_time; bool search;

        void Start()
        {
            body = GetComponent<Rigidbody>(); if (!Water) { search = true; Find_Water(); }
            // Size without the rotation of the object
            Quaternion turn = transform.rotation; transform.rotation = Quaternion.identity; Physics.SyncTransforms();
            var shape = GetComponentInChildren<Collider>(); var look = GetComponentInChildren<Renderer>(); if (shape) extent = shape.bounds.extents; else if (look) extent = look.bounds.extents;
            transform.rotation = turn; Physics.SyncTransforms(); last_place = transform.position;
        }

        bool Has_Physics => body && !body.isKinematic;

        void FixedUpdate()
        {
            // Out of the water: which one is below now?
            search_time += Time.fixedDeltaTime; if (search && !In_Water && search_time > 0.2f) { search_time = 0; Find_Water(); }
            if (!Water) return;
            Vector3 place = transform.position; water_height = Water.Get_Water_Height(place, out water_normal);
            Make_Ripples(place, Water.Is_Inside(place) && water_height > place.y - extent.y && water_height < place.y + Water.Water_Depth, Time.fixedDeltaTime);
            if (Floats && In_Water && Has_Physics) Float_With_Physics();
        }

        void Update() { if (Water && Floats && In_Water && !Has_Physics) Follow_Surface(Time.deltaTime); }

        /// <summary>The water under the object. If there is none, the last one stays.</summary>
        void Find_Water() { var below = Vefects_Water.At(transform.position); if (below) Water = below; else if (!Water) Water = Vefects_Water.Instance; }

        /// <summary>Four corners pushed up by the water they displace, along the slope of the wave.</summary>
        void Float_With_Physics()
        {
            Vector3 center = transform.position; float gravity = Physics.gravity.magnitude;
            foreach (Vector3 c in Corners)
            {
                Vector3 corner = center + transform.rotation * (Vector3.Scale(c, extent) * 0.7f); float level = water_height - ((corner.x - center.x) * water_normal.x + (corner.z - center.z) * water_normal.z) / water_normal.y, wet = Mathf.Clamp01((level - corner.y) / (extent.y * 2) + 0.5f);
                body.AddForceAtPosition((water_normal * (gravity / Submerged) - body.GetPointVelocity(corner) * Damping) * (body.mass * 0.25f * wet), corner);
            }
        }

        /// <summary>No physics: the object rides the surface, height and tilt eased.</summary>
        void Follow_Surface(float delta)
        {
            Vector3 place = transform.position; place.y = Mathf.Lerp(place.y, water_height + Height_Offset, 1 - Mathf.Exp(-Follow_Speed * delta));
            Quaternion tilt = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, water_normal), water_normal); transform.SetPositionAndRotation(place, Quaternion.Slerp(transform.rotation, tilt, 1 - Mathf.Exp(-Follow_Speed * 0.6f * delta)));
        }

        /// <summary>A splash when it falls in and a wake when it moves.</summary>
        void Make_Ripples(Vector3 place, bool touching, float delta)
        {
            Vector3 speed = (place - last_place) / Mathf.Max(delta, 0.001f); last_place = place; wake_time += delta;
            if (Makes_Ripples && touching && !In_Water && speed.y < -0.6f) { Water.Add_Ripple(place, Mathf.Lerp(0.3f, 1.2f, Mathf.InverseLerp(-0.6f, -9, speed.y)) * Ripple_Size); wake_time = 0; }
            In_Water = touching;
            if (Makes_Ripples && In_Water && wake_time > 0.7f && speed.x * speed.x + speed.z * speed.z > 0.8f) { Water.Add_Ripple(place, 0.25f * Ripple_Size); wake_time = 0; }
        }
    }
}
