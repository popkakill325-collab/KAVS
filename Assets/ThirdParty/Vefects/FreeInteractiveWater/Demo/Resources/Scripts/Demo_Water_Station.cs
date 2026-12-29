using UnityEngine;

namespace Vefects
{
    /// <summary>Demo only: moves one property of a water by itself, so it can be seen without touching anything.</summary>
    public class Demo_Water_Station : MonoBehaviour
    {
        [Tooltip("The water it moves")]
        public Vefects_Water Water;
        [Range(0, 10), Tooltip("Seconds between ripples. 0 = none")]
        public float Ripple_Every = 0;
        [Range(0, 4)] public float Ripple_Size = 1;
        [Tooltip("Goes from Still to Storm and back")]
        public bool Animate_Intensity = false;
        [Range(1, 120), Tooltip("How long the whole trip takes")]
        public float Seconds = 24;
        [Tooltip("Shows the value while it changes")]
        public TextMesh Number;
        float clock;

        void Update()
        {
            clock += Time.deltaTime; if (!Water) return;
            if (Animate_Intensity)
            {
                // Up and down, resting a little at both ends
                float trip = Mathf.Clamp(2.9f - 3.4f * Mathf.Cos(clock * 6.2831853f / Seconds), 0, 5); Water.Set_Intensity(trip, true);
                if (Number) Number.text = "Intensity = " + trip.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (Ripple_Every > 0 && clock > Ripple_Every)
            {
                clock = 0; Water.Add_Ripple(Water.transform.position + new Vector3(Random.Range(-0.3f, 0.3f) * Water.Water_Size.x, 0, Random.Range(-0.3f, 0.3f) * Water.Water_Size.y), Ripple_Size);
            }
        }
    }
}
