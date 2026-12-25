using System;

namespace KAVS.Water
{
    /// <summary>
    /// CPU mirror of KAVS/Water/Stamp's expanding ring packet. Keep this formula in sync with
    /// Assets/Game/World/Water/Shaders/KAVSWaterStamp.shader.
    /// </summary>
    internal static class KAVSWaterStampMath
    {
        const float TwoPi = 6.2831853f;
        const float MinRadius = 1e-4f;
        const float MinWavelength = 0.05f;

        public static void Evaluate(
            float localX,
            float localZ,
            float age,
            float life,
            float radius,
            float amplitude,
            float ringSpeed,
            float wavelength,
            out float height,
            out float slopeX,
            out float slopeZ,
            out float flowX,
            out float flowZ)
        {
            height = 0f;
            slopeX = 0f;
            slopeZ = 0f;
            flowX = 0f;
            flowZ = 0f;

            if (life <= 0f || radius <= 0f || age < 0f || age >= life)
                return;

            float distanceSquared = localX * localX + localZ * localZ;
            float outerRadius = 0.95f * radius;
            if (distanceSquared >= outerRadius * outerRadius)
                return;

            float distance = (float)Math.Sqrt(distanceSquared);
            float edge = 1f - SmoothStep(0.6f * radius, outerRadius, distance);
            if (edge <= 0f)
                return;

            float normalizedAge = Clamp01(age / life);
            float safeWavelength = Math.Max(wavelength, MinWavelength);
            float waveNumber = TwoPi / safeWavelength;
            float front = Math.Min(ringSpeed * age, 0.9f * radius);
            float d = distance - front;
            float width = safeWavelength * 1.3f;
            float widthSquared = width * width;

            float envelope = (float)Math.Exp(-(d * d) / widthSquared);
            float spread = (float)Math.Sqrt(0.2f / Math.Max(front, 0.2f));
            float fade = (float)Math.Pow(1f - normalizedAge, 1.25f) * SmoothStep(0f, 0.12f, age);
            float packetAmplitude = amplitude * fade * spread * envelope * edge;
            float phase = waveNumber * d;
            float cosine = (float)Math.Cos(phase);
            float sine = (float)Math.Sin(phase);

            height = packetAmplitude * cosine;

            // Derivative of the same packet used by the GPU stamp shader.
            // The edge-fade derivative is intentionally omitted, matching the shader's normal field.
            float slopeRadius = amplitude * fade * spread * edge * envelope *
                (-2f * d / widthSquared * cosine - waveNumber * sine);

            float inverseDistance = 1f / Math.Max(distance, MinRadius);
            float directionX = localX * inverseDistance;
            float directionZ = localZ * inverseDistance;
            slopeX = slopeRadius * directionX;
            slopeZ = slopeRadius * directionZ;

            // Approximate the horizontal orbital velocity of this outward-travelling surface packet.
            // This is a deliberately restrained gameplay coupling, not a full fluid solver.
            const float SurfaceFlowScale = 0.12f;
            const float MaxStampFlow = 0.18f;
            float radialFlow = ringSpeed * waveNumber * height * SurfaceFlowScale;
            radialFlow = Math.Max(-MaxStampFlow, Math.Min(MaxStampFlow, radialFlow));
            flowX = radialFlow * directionX;
            flowZ = radialFlow * directionZ;
        }

        static float SmoothStep(float min, float max, float value)
        {
            float t = Clamp01((value - min) / Math.Max(max - min, MinRadius));
            return t * t * (3f - 2f * t);
        }

        static float Clamp01(float value)
        {
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }
    }
}
