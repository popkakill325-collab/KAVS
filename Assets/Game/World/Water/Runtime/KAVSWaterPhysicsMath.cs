using UnityEngine;

namespace KAVS.Water
{
    /// <summary>
    /// Pure fluid-force calculation used by the CharacterController movement owner.
    /// Inputs and output use SI units; the returned value is acceleration in m/s^2.
    /// </summary>
    internal static class KAVSWaterPhysicsMath
    {
        public static bool UpdateSwimmingState(
            bool wasSwimming, float submergedDepth, float enterDepth, float exitDepth)
        {
            if (float.IsNaN(submergedDepth) || float.IsInfinity(submergedDepth))
                return false;

            float enterThreshold = Mathf.Max(0f, enterDepth);
            float exitThreshold = Mathf.Clamp(exitDepth, 0f, enterThreshold);
            float threshold = wasSwimming ? exitThreshold : enterThreshold;
            return submergedDepth > threshold;
        }

        public static Vector3 CalculateAcceleration(
            Vector3 playerVelocity,
            Vector3 waterVelocity,
            float submergedFraction,
            float bodyMassKg,
            float fullySubmergedVolume,
            float waterDensity,
            float dragArea,
            float gravityMagnitude,
            float deltaTime)
        {
            float mass = IsFinitePositive(bodyMassKg) ? bodyMassKg : 1f;
            float density = IsFinitePositive(waterDensity) ? waterDensity : 0f;
            float volume = IsFinitePositive(fullySubmergedVolume) ? fullySubmergedVolume : 0f;
            float fraction = IsFinite(submergedFraction) ? Mathf.Clamp01(submergedFraction) : 0f;
            float gravity = IsFinitePositive(gravityMagnitude) ? gravityMagnitude : 0f;

            // Archimedes: displaced-water weight divided by the character mass.
            float buoyancyAcceleration = density * gravity * volume * fraction / mass;

            Vector3 relativeVelocity = playerVelocity - waterVelocity;
            float relativeSpeed = relativeVelocity.magnitude;
            float dragRate = 0f;

            if (relativeSpeed > 1e-5f && IsFinitePositive(deltaTime) &&
                IsFinitePositive(dragArea) && density > 0f)
            {
                // F_drag = -0.5 * rho * CdA * v_rel * |v_rel|.
                // Dividing by mass turns force into acceleration. The effective
                // drag rate is capped so drag alone cannot reverse relative velocity
                // during a long frame or a hitch.
                float dragCoefficient = 0.5f * density * dragArea / mass;
                dragRate = dragCoefficient * relativeSpeed;
                float maximumNonReversingRate = 1f / deltaTime;
                if (dragRate > maximumNonReversingRate)
                    dragRate = maximumNonReversingRate;
            }

            return new Vector3(
                -relativeVelocity.x * dragRate,
                buoyancyAcceleration - relativeVelocity.y * dragRate,
                -relativeVelocity.z * dragRate);
        }

        static bool IsFinitePositive(float value)
        {
            return value > 0f && IsFinite(value);
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
