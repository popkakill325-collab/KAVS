using System;

namespace KAVS.Water
{
    /// <summary>Deterministic distance-domain scheduler for alternating CharacterController foot contacts.</summary>
    internal static class KAVSWaterStrideMath
    {
        const float WalkingSpeed = 4f;
        const float SprintSpeed = 7f;
        const float WalkingStepSpacing = 1.02f;
        const float SprintStepSpacing = 1.40f;

        public static float StepSpacing(float horizontalSpeed)
        {
            if (float.IsNaN(horizontalSpeed) || float.IsInfinity(horizontalSpeed))
                return WalkingStepSpacing;

            float blend = (float)Math.Max(0.0, Math.Min(1.0,
                (horizontalSpeed - WalkingSpeed) / (SprintSpeed - WalkingSpeed)));
            return WalkingStepSpacing + (SprintStepSpacing - WalkingStepSpacing) * blend;
        }

        /// <summary>Normalized position of one threshold crossing along this frame's travelled segment.</summary>
        public static float StepFraction(float previousRemainder, float stepSpacing, int stepNumber, float travelledDistance)
        {
            if (float.IsNaN(previousRemainder) || float.IsInfinity(previousRemainder) ||
                float.IsNaN(stepSpacing) || float.IsInfinity(stepSpacing) || stepSpacing <= 0f ||
                float.IsNaN(travelledDistance) || float.IsInfinity(travelledDistance) || travelledDistance <= 0f ||
                stepNumber <= 0)
                return 0f;

            float requiredDistance = stepNumber * stepSpacing - previousRemainder;
            if (requiredDistance <= 0f) return 0f;
            if (requiredDistance >= travelledDistance) return 1f;
            return requiredDistance / travelledDistance;
        }

        /// <summary>
        /// Consumes distance into step events without producing a burst after a hitch. Any excess full steps
        /// beyond maxEvents are discarded while the fractional stride phase is preserved.
        /// </summary>
        public static int ConsumeSteps(ref float distanceRemainder, float travelledDistance, float stepSpacing, int maxEvents)
        {
            if (float.IsNaN(stepSpacing) || float.IsInfinity(stepSpacing) || stepSpacing <= 0f || maxEvents <= 0)
            {
                distanceRemainder = 0f;
                return 0;
            }

            if (float.IsNaN(distanceRemainder) || float.IsInfinity(distanceRemainder) || distanceRemainder < 0f)
                distanceRemainder = 0f;

            if (float.IsNaN(travelledDistance) || float.IsInfinity(travelledDistance) || travelledDistance <= 0f)
                return 0;

            double totalDistance = distanceRemainder + (double)travelledDistance;
            double due = Math.Floor(totalDistance / stepSpacing);
            double remainder = totalDistance - due * stepSpacing;

            if (remainder < 0.0)
                remainder = 0.0;
            else if (remainder >= stepSpacing)
                remainder %= stepSpacing;

            distanceRemainder = (float)remainder;
            if (due <= 0.0)
                return 0;

            return due >= maxEvents ? maxEvents : (int)due;
        }
    }
}
