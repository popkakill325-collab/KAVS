using UnityEngine;

namespace KAVS.Water
{
    /// <summary>
    /// Pure fluid-force calculation used by the KCC movement owner.
    /// Inputs and output use SI units; the returned value is acceleration in m/s^2.
    /// </summary>
    internal static class KAVSWaterPhysicsMath
    {
        public static float CalculateSubmergedFraction(float submergedDepth, float bodyHeight)
        {
            if (!IsFinite(submergedDepth) || submergedDepth <= 0f || !IsFinitePositive(bodyHeight))
                return 0f;

            return Mathf.Clamp01(submergedDepth / bodyHeight);
        }

        public static bool UpdateSwimmingState(
            bool wasSwimming, float submergedDepth, float enterDepth, float exitDepth)
        {
            if (!IsFinite(submergedDepth))
                return false;
            if (!IsFinite(enterDepth) || !IsFinite(exitDepth))
                return wasSwimming;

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
            // The player profile is 60 kg. Match the impulse API's fallback rather than
            // turning a bad mass value into a 1 kg body with extreme buoyancy acceleration.
            float mass = IsFinitePositive(bodyMassKg) ? bodyMassKg : 60f;
            float density = IsFinitePositive(waterDensity) ? waterDensity : 0f;
            float volume = IsFinitePositive(fullySubmergedVolume) ? fullySubmergedVolume : 0f;
            float fraction = IsFinite(submergedFraction) ? Mathf.Clamp01(submergedFraction) : 0f;
            float gravity = IsFinitePositive(gravityMagnitude) ? gravityMagnitude : 0f;

            // Archimedes: displaced-water weight divided by the character mass.
            float buoyancyAcceleration = density * gravity * volume * fraction / mass;
            if (!IsFinite(buoyancyAcceleration))
                buoyancyAcceleration = 0f;

            // This acceleration is integrated directly into KCC velocity by ExampleCharacterController.UpdateVelocity.
            // A non-finite current or velocity must never poison the controller state.
            playerVelocity = FiniteOrZero(playerVelocity);
            waterVelocity = FiniteOrZero(waterVelocity);
            Vector3 relativeVelocity = playerVelocity - waterVelocity;
            float relativeSpeed = relativeVelocity.magnitude;
            if (!IsFinite(relativeSpeed))
            {
                relativeVelocity = Vector3.zero;
                relativeSpeed = 0f;
            }
            float dragRate = 0f;

            float submergedDragArea = dragArea * fraction;
            if (relativeSpeed > 1e-5f && IsFinitePositive(deltaTime) &&
                IsFinitePositive(submergedDragArea) && density > 0f)
            {
                // F_drag = -0.5 * rho * CdA * v_rel * |v_rel|.
                // Scale the effective area with immersion so a small amount of water
                // around the feet does not apply the full-body drag force.
                // Dividing by mass turns force into acceleration. The effective
                // drag rate is capped so drag alone cannot reverse relative velocity
                // during a long frame or a hitch.
                float dragCoefficient = 0.5f * density * submergedDragArea / mass;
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

        static Vector3 FiniteOrZero(Vector3 value)
        {
            return new Vector3(
                IsFinite(value.x) ? value.x : 0f,
                IsFinite(value.y) ? value.y : 0f,
                IsFinite(value.z) ? value.z : 0f);
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
