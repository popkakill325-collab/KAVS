using System;
using KAVS.Water;

static class WaterStampParityTest
{
    static int failures;

    static void Check(bool condition, string name, string detail = "")
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name + (detail.Length == 0 ? "" : " — " + detail));
        if (!condition) failures++;
    }

    static float HeightAt(float x, float z, float age, float life, float radius,
        float amplitude, float ringSpeed, float wavelength)
    {
        KAVSWaterStampMath.Evaluate(x, z, age, life, radius, amplitude, ringSpeed, wavelength,
            out float height, out _, out _);
        return height;
    }

    static int Main()
    {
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
                out float height, out float slopeX, out float slopeZ);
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
        Check(worstSlopeError < 0.002f, "CPU slope matches finite-difference GPU packet height",
            "worst error " + worstSlopeError.ToString("F6") + " m/m");

        // Match the shader's 0.6..0.95 radius edge fade.
        KAVSWaterStampMath.Evaluate(radius * 0.96f, 0f, age, life, radius, amplitude, ringSpeed, wavelength,
            out float edgeHeight, out float edgeSlopeX, out float edgeSlopeZ);
        Check(edgeHeight == 0f && edgeSlopeX == 0f && edgeSlopeZ == 0f, "stamp has no CPU contribution beyond its fade edge");

        // Expired and future stamps must never affect CPU surface queries.
        KAVSWaterStampMath.Evaluate(0.2f, 0.1f, -0.01f, life, radius, amplitude, ringSpeed, wavelength,
            out float futureHeight, out float futureSlopeX, out float futureSlopeZ);
        KAVSWaterStampMath.Evaluate(0.2f, 0.1f, life, life, radius, amplitude, ringSpeed, wavelength,
            out float expiredHeight, out float expiredSlopeX, out float expiredSlopeZ);
        Check(futureHeight == 0f && futureSlopeX == 0f && futureSlopeZ == 0f &&
              expiredHeight == 0f && expiredSlopeX == 0f && expiredSlopeZ == 0f,
            "future and expired stamps contribute zero");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
