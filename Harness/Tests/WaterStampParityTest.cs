using System;
using KAVS.Water;
using UnityEngine;

static class WaterStampParityTest
{
    static int failures;

    static void Check(bool condition, string name, string detail = "")
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name + (detail.Length == 0 ? "" : " — " + detail));
        if (!condition) failures++;
    }

    static bool IsFinite(Vector3 value) =>
        !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
        !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
        !float.IsNaN(value.z) && !float.IsInfinity(value.z);

    static void TestWaterStrideMath()
    {
        float walkSpacing = KAVSWaterStrideMath.StepSpacing(4f);
        float sprintSpacing = KAVSWaterStrideMath.StepSpacing(7f);
        float midpointSpacing = KAVSWaterStrideMath.StepSpacing(5.5f);
        Check(Math.Abs(walkSpacing - 1.02f) < 1e-5f &&
              Math.Abs(sprintSpacing - 1.40f) < 1e-5f &&
              Math.Abs(midpointSpacing - 1.21f) < 1e-5f,
            "water stride spacing matches walking, sprinting and linear speed blend");

        float fraction = KAVSWaterStrideMath.StepFraction(0.5f, 1f, 1, 2f);
        Check(Math.Abs(fraction - 0.25f) < 1e-5f,
            "water footstep fraction locates threshold crossing along movement segment");

        float remainder = 0.5f;
        int steps = KAVSWaterStrideMath.ConsumeSteps(ref remainder, 2.7f, 1f, 2);
        Check(steps == 2 && Math.Abs(remainder - 0.2f) < 1e-5f,
            "water stride scheduler caps events after a hitch and preserves fractional phase",
            "steps=" + steps + " remainder=" + remainder.ToString("F3"));

        remainder = 0.6f;
        steps = KAVSWaterStrideMath.ConsumeSteps(ref remainder, 0.2f, float.NaN, 2);
        Check(steps == 0 && remainder == 0f,
            "invalid water stride spacing clears stale accumulated distance");
    }


    static float HeightAt(float x, float z, float age, float life, float radius,
        float amplitude, float ringSpeed, float wavelength)
    {
        KAVSWaterStampMath.Evaluate(x, z, age, life, radius, amplitude, ringSpeed, wavelength,
            out float height, out _, out _, out _, out _);
        return height;
    }

    static int Main()
    {
        TestWaterStrideMath();

        const float life = 2.2f;
        const float age = 0.85f;
        const float radius = 6f;
        const float amplitude = 0.042f;
        const float ringSpeed = 1.25f;
        const float wavelength = 0.42f;
        float front = Math.Min(ringSpeed * age, radius * 0.9f);

        // The CPU normal contribution must be the spatial derivative of the exact GPU height packet.
        float worstSlopeError = 0f;
        const float epsilon = 0.001f;
        for (int i = 0; i < 256; i++)
        {
            float angle = (float)(i * (Math.PI * 2.0 / 256.0));
            float radialOffset = ((i % 9) - 4) * 0.018f;
            float distance = front + radialOffset;
            float x = distance * (float)Math.Cos(angle);
            float z = distance * (float)Math.Sin(angle);

            KAVSWaterStampMath.Evaluate(x, z, age, life, radius, amplitude, ringSpeed, wavelength,
                out float height, out float slopeX, out float slopeZ, out _, out _);
            float finiteDifferenceX = (HeightAt(x + epsilon, z, age, life, radius, amplitude, ringSpeed, wavelength) -
                                       HeightAt(x - epsilon, z, age, life, radius, amplitude, ringSpeed, wavelength)) /
                                      (2f * epsilon);
            float finiteDifferenceZ = (HeightAt(x, z + epsilon, age, life, radius, amplitude, ringSpeed, wavelength) -
                                       HeightAt(x, z - epsilon, age, life, radius, amplitude, ringSpeed, wavelength)) /
                                      (2f * epsilon);

            worstSlopeError = Math.Max(worstSlopeError,
                Math.Max(Math.Abs(finiteDifferenceX - slopeX), Math.Abs(finiteDifferenceZ - slopeZ)));
            if (float.IsNaN(height) || float.IsInfinity(height) ||
                float.IsNaN(slopeX) || float.IsInfinity(slopeX) ||
                float.IsNaN(slopeZ) || float.IsInfinity(slopeZ))
                worstSlopeError = float.PositiveInfinity;
        }
        Check(worstSlopeError < 0.002f, "CPU slope matches finite-difference stamp height",
            "worst error " + worstSlopeError.ToString("F6") + " m/m");

        // Match the shader's 0.6..0.95 radius edge fade.
        KAVSWaterStampMath.Evaluate(radius * 0.96f, 0f, age, life, radius, amplitude, ringSpeed, wavelength,
            out float edgeHeight, out float edgeSlopeX, out float edgeSlopeZ, out _, out _);
        Check(edgeHeight == 0f && edgeSlopeX == 0f && edgeSlopeZ == 0f, "stamp has no CPU contribution beyond its fade edge");

        // Expired and future stamps must never affect CPU surface queries.
        KAVSWaterStampMath.Evaluate(0.2f, 0.1f, -0.01f, life, radius, amplitude, ringSpeed, wavelength,
            out float futureHeight, out float futureSlopeX, out float futureSlopeZ, out float futureFlowX, out float futureFlowZ);
        KAVSWaterStampMath.Evaluate(0.2f, 0.1f, life, life, radius, amplitude, ringSpeed, wavelength,
            out float expiredHeight, out float expiredSlopeX, out float expiredSlopeZ, out float expiredFlowX, out float expiredFlowZ);
        Check(futureHeight == 0f && futureSlopeX == 0f && futureSlopeZ == 0f &&
              expiredHeight == 0f && expiredSlopeX == 0f && expiredSlopeZ == 0f &&
              futureFlowX == 0f && futureFlowZ == 0f && expiredFlowX == 0f && expiredFlowZ == 0f,
            "future and expired stamps contribute zero");

        // Surface flow follows the travelling packet: outward on a crest, inward on a trough.
        const float crestDistance = ringSpeed * age;
        KAVSWaterStampMath.Evaluate(crestDistance, 0f, age, life, radius, amplitude, ringSpeed, wavelength,
            out float crestHeight, out _, out _, out float crestFlowX, out float crestFlowZ);
        KAVSWaterStampMath.Evaluate(crestDistance + wavelength * 0.5f, 0f, age, life, radius, amplitude, ringSpeed, wavelength,
            out float troughHeight, out _, out _, out float troughFlowX, out float troughFlowZ);
        Check(crestHeight > 0f && crestFlowX > 0f && Math.Abs(crestFlowZ) < 1e-6f,
            "crest transports water outward along the ring");
        Check(troughHeight < 0f && troughFlowX < 0f && Math.Abs(troughFlowZ) < 1e-6f,
            "trough reverses the local orbital flow");

        const float fluidMass = 60f;
        const float fluidVolume = 0.064f;
        const float fluidDensity = 1000f;
        const float fluidGravity = 15f;
        const float dragArea = 0.08f;

        Vector3 halfSubmerged = KAVSWaterPhysicsMath.CalculateAcceleration(
            Vector3.zero, Vector3.zero, 0.5f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Vector3 fullySubmerged = KAVSWaterPhysicsMath.CalculateAcceleration(
            Vector3.zero, Vector3.zero, 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(Math.Abs(halfSubmerged.y - 8f) < 1e-4f &&
              Math.Abs(fullySubmerged.y - 16f) < 1e-4f,
            "buoyancy scales with submerged fraction for a 60 kg, 64 L body",
            "half=" + halfSubmerged.y.ToString("F3") + " m/s^2, full=" +
            fullySubmerged.y.ToString("F3") + " m/s^2");

        float shallowSubmergedFraction = KAVSWaterPhysicsMath.CalculateSubmergedFraction(0.1f, 1.7f);
        Check(Math.Abs(shallowSubmergedFraction - (0.1f / 1.7f)) < 1e-5f,
            "submerged fraction is proportional to finite partial body depth");
        Check(KAVSWaterPhysicsMath.CalculateSubmergedFraction(float.NaN, 1.7f) == 0f &&
              KAVSWaterPhysicsMath.CalculateSubmergedFraction(float.PositiveInfinity, 1.7f) == 0f &&
              KAVSWaterPhysicsMath.CalculateSubmergedFraction(0.1f, float.NaN) == 0f,
            "invalid submersion depth or body height produces zero submerged fraction");
        Vector3 shallowSubmerged = KAVSWaterPhysicsMath.CalculateAcceleration(
            Vector3.zero, Vector3.zero, shallowSubmergedFraction, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(shallowSubmerged.y > 0f && shallowSubmerged.y < halfSubmerged.y,
            "fluid forces remain active before the swimming-control threshold",
            "10 cm immersion produces " + shallowSubmerged.y.ToString("F3") + " m/s^2 buoyancy");

        Vector3 shallowWaterDrag = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(4f, 0f, 0f), Vector3.zero, shallowSubmergedFraction, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Vector3 fullBodyDrag = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(4f, 0f, 0f), Vector3.zero, 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(shallowWaterDrag.x < 0f &&
              Math.Abs(shallowWaterDrag.x / fullBodyDrag.x - shallowSubmergedFraction) < 1e-4f,
            "quadratic drag area scales with the submerged body fraction",
            "10 cm immersion drag=" + shallowWaterDrag.x.ToString("F3") +
            ", full drag=" + fullBodyDrag.x.ToString("F3") + " m/s^2");

        Vector3 stillWaterDrag = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(2f, 0f, 0f), Vector3.zero, 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Vector3 movingWaterDrag = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(2f, 0f, 0f), new Vector3(1f, 0f, 0f), 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(stillWaterDrag.x < 0f && Math.Abs(movingWaterDrag.x) < Math.Abs(stillWaterDrag.x),
            "quadratic drag uses velocity relative to moving water",
            "still=" + stillWaterDrag.x.ToString("F3") + ", current=" + movingWaterDrag.x.ToString("F3"));

        Vector3 hitchDrag = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(2f, 0f, 0f), Vector3.zero, 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 2f);
        float velocityAfterHitchDrag = 2f + hitchDrag.x * 2f;
        Check(velocityAfterHitchDrag >= -1e-5f && velocityAfterHitchDrag <= 1e-5f,
            "water drag cannot reverse relative velocity during a frame hitch",
            "relative speed after drag=" + velocityAfterHitchDrag.ToString("F4") + " m/s");

        Vector3 doubleMass = KAVSWaterPhysicsMath.CalculateAcceleration(
            Vector3.zero, Vector3.zero, 1f, fluidMass * 2f, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(Math.Abs(doubleMass.y - 8f) < 1e-4f,
            "buoyancy acceleration correctly scales inversely with body mass",
            "120 kg full-submersion acceleration=" + doubleMass.y.ToString("F3") + " m/s^2");

        Vector3 invalidPlayerVelocity = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(float.NaN, 0f, 0f), Vector3.zero, 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Vector3 invalidWaterVelocity = KAVSWaterPhysicsMath.CalculateAcceleration(
            new Vector3(1f, 0f, 0f), new Vector3(float.NaN, 0f, 0f), 1f, fluidMass, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(IsFinite(invalidPlayerVelocity) && IsFinite(invalidWaterVelocity),
            "non-finite player/current velocity cannot poison water acceleration");

        Vector3 invalidMass = KAVSWaterPhysicsMath.CalculateAcceleration(
            Vector3.zero, Vector3.zero, 1f, float.NaN, fluidVolume,
            fluidDensity, dragArea, fluidGravity, 1f / 60f);
        Check(Math.Abs(invalidMass.y - 16f) < 1e-4f,
            "invalid body mass falls back to the 60 kg player profile",
            "fallback acceleration=" + invalidMass.y.ToString("F3") + " m/s^2");

        bool preservedSwimmingState = KAVSWaterPhysicsMath.UpdateSwimmingState(
            true, 1f, float.NaN, 0.9f);
        Check(preservedSwimmingState,
            "invalid swimming thresholds preserve the previous mode instead of forcing a transition");

        bool swimmingState = KAVSWaterPhysicsMath.UpdateSwimmingState(false, 1.14f, 1.15f, 0.9f);
        Check(!swimmingState, "swimming does not enter below the 1.15 m threshold");
        swimmingState = KAVSWaterPhysicsMath.UpdateSwimmingState(swimmingState, 1.16f, 1.15f, 0.9f);
        Check(swimmingState, "swimming enters above the 1.15 m threshold");
        swimmingState = KAVSWaterPhysicsMath.UpdateSwimmingState(swimmingState, 1.0f, 1.15f, 0.9f);
        Check(swimmingState, "swimming remains active inside the 1.15/0.9 m hysteresis band");
        swimmingState = KAVSWaterPhysicsMath.UpdateSwimmingState(swimmingState, 0.9f, 1.15f, 0.9f);
        Check(!swimmingState, "swimming exits at or below the 0.9 m threshold");
        swimmingState = KAVSWaterPhysicsMath.UpdateSwimmingState(swimmingState, 1.0f, 1.15f, 0.9f);
        Check(!swimmingState, "swimming stays inactive inside the hysteresis band after exit");

        float walkSpacing = KAVSWaterStrideMath.StepSpacing(4f);
        float sprintSpacing = KAVSWaterStrideMath.StepSpacing(7f);
        Check(Math.Abs(walkSpacing - 1.02f) < 1e-5f && sprintSpacing > walkSpacing &&
              Math.Abs(sprintSpacing - 1.40f) < 1e-5f,
            "footstep spacing scales from walking to sprint speed");

        float strideRemainder = 0f;
        int firstSteps = KAVSWaterStrideMath.ConsumeSteps(
            ref strideRemainder, walkSpacing * 2.25f, walkSpacing, 2);
        Check(firstSteps == 2 && Math.Abs(strideRemainder - walkSpacing * 0.25f) < 1e-5f,
            "footstep scheduler emits bounded steps and preserves stride phase");

        int nextSteps = KAVSWaterStrideMath.ConsumeSteps(
            ref strideRemainder, walkSpacing * 0.75f, walkSpacing, 2);
        Check(nextSteps == 1 && strideRemainder < 1e-5f,
            "footstep scheduler emits the next contact at the exact accumulated distance");

        float partialPhase = walkSpacing * 0.25f;
        float twoStepDistance = walkSpacing * 2f;
        float firstContactFraction = KAVSWaterStrideMath.StepFraction(
            partialPhase, walkSpacing, 1, twoStepDistance);
        float secondContactFraction = KAVSWaterStrideMath.StepFraction(
            partialPhase, walkSpacing, 2, twoStepDistance);
        Check(Math.Abs(firstContactFraction - 0.375f) < 1e-5f &&
              Math.Abs(secondContactFraction - 0.875f) < 1e-5f,
            "two footfalls are placed at distinct positions along the travelled segment");

        float hitchRemainder = 0f;
        int hitchSteps = KAVSWaterStrideMath.ConsumeSteps(
            ref hitchRemainder, walkSpacing * 4.5f, walkSpacing, 2);
        Check(hitchSteps == 2 && Math.Abs(hitchRemainder - walkSpacing * 0.5f) < 1e-5f,
            "footstep scheduler drops hitch backlog without a burst");
        Check(KAVSWaterStrideMath.StepFraction(0f, walkSpacing, 2, walkSpacing * 4.5f) < 0.45f,
            "hitch-capped contacts remain inside the travelled segment");

        float invalidStrideRemainder = 0.2f;
        int invalidSpacingSteps = KAVSWaterStrideMath.ConsumeSteps(
            ref invalidStrideRemainder, 1f, float.NaN, 2);
        Check(invalidSpacingSteps == 0 && invalidStrideRemainder == 0f,
            "invalid stride spacing resets safely");

        float negativeTravelRemainder = 0.1f;
        int negativeTravelSteps = KAVSWaterStrideMath.ConsumeSteps(
            ref negativeTravelRemainder, -1f, walkSpacing, 2);
        Check(negativeTravelSteps == 0 && Math.Abs(negativeTravelRemainder - 0.1f) < 1e-5f,
            "negative travel produces no contact and preserves valid phase");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
