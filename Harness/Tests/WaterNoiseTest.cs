// Checks of the KAVS noise-ocean CPU mirror (KAVSNoiseWaves). Build with the other ShoreLine runtime files excluded:
//   EXCL='(GerstnerWaves|OceanLod|ShoreLineInfo|WaterMeshBuilder|WaterQuality|WaterSurface|WaterTuning|WaveDistance)' \
//     ./build.sh ../Assets/HardArtcore/ShoreLine/Runtime Tests/WaterNoiseTest.cs out/water.dll && dotnet out/water.dll
using System;
using HardArtcore.ShoreLine;
using UnityEngine;

static class WaterNoiseTest
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static readonly Vector4[] Layers =
    {
        new Vector4(-28f, 41f, 0.43f, 18f), new Vector4(53f, -17f, 0.25f, 9f),
        new Vector4(-61f, -34f, 0.13f, 4.5f), new Vector4(12f, 73f, 0.06f, 2.25f),
    };
    static readonly Vector4 Phases = new Vector4(11f, -42f, 63f, -7f);
    const float Speed = 1.4f;

    static float H(float x, float z, float t, KAVSWaveStyle style, out Vector2 slope) =>
        KAVSNoiseWaves.SampleHeight(new Vector3(x, 0f, z), Layers, Speed, t, 0f, 1f, out slope, Phases, style);

    static int Main()
    {
        var calm = default(KAVSWaveStyle);
        var alive = new KAVSWaveStyle(0.8f, 0.6f, 0.18f, 0.45f);

        // The cos/sin literals shared with HAW_Waves.hlsl really are the angles they claim to be.
        double[] angles = { 0.0, 0.5, -0.65, 1.1 };
        bool literals = true;
        for (int i = 0; i < 4; i++)
            literals &= Math.Abs(KAVSNoiseWaves.LayerWindCos[i] - Math.Cos(angles[i])) < 1e-7 &&
                        Math.Abs(KAVSNoiseWaves.LayerWindSin[i] - Math.Sin(angles[i])) < 1e-7;
        Check(literals, "per-layer wind rotation literals match 0, 0.5, -0.65, 1.1 rad");

        // Slope is the derivative of height (central differences), with and without drift and gusts.
        foreach (var (name, style) in new[] { ("calm", calm), ("alive", alive) })
        {
            float worst = 0f;
            for (int k = 0; k < 400; k++)
            {
                float x = -300f + 1.37f * k * 1.9f, z = 250f - 0.91f * k * 2.3f, t = 5f + 0.37f * k;
                H(x, z, t, style, out Vector2 s);
                const float e = 0.01f;
                float dx = (H(x + e, z, t, style, out _) - H(x - e, z, t, style, out _)) / (2f * e);
                float dz = (H(x, z + e, t, style, out _) - H(x, z - e, t, style, out _)) / (2f * e);
                worst = Math.Max(worst, Math.Max(Math.Abs(dx - s.x), Math.Abs(dz - s.y)));
            }
            Check(worst < 0.004f, $"slope matches finite difference ({name}), worst error {worst:F5}");
        }

        // Waves travel: drift moves the pattern downwind. Same field at t, shifted, correlates with the field at t+dt.
        {
            float dt = 4f;
            double same = 0, shifted = 0, norm = 0;
            // layer 0 dominates; its travel speed is Drift * Speed * 1.77 * sqrt(18) m/s along the wind.
            float v = 0.18f * Speed * 1.77f * (float)Math.Sqrt(18.0);
            float sx = 0.8f * v * dt, sz = 0.6f * v * dt;
            for (int k = 0; k < 2000; k++)
            {
                float x = -800f + 0.83f * k, z = 640f - 0.61f * k;
                float a = H(x, z, 20f, alive, out _), b = H(x, z, 20f + dt, alive, out _);
                float c = H(x - sx, z - sz, 20f + dt, alive, out _);
                float aa = a;
                same += aa * b; shifted += aa * H(x + sx, z + sz, 20f + dt, alive, out _); norm += aa * aa;
                _ = c;
            }
            Check(shifted / norm > same / norm, $"pattern travels downwind (corr shifted {shifted / norm:F3} > in place {same / norm:F3})");
        }

        // Gust bound: heights never exceed MaxAmplitude * MaxHeightScale. Zero mean, and the gust really varies the wave height.
        {
            float bound = KAVSNoiseWaves.MaxAmplitude(Layers) * alive.MaxHeightScale;
            float peak = 0f; double sum = 0, sq = 0; int n = 0;
            for (int k = 0; k < 20000; k++)
            {
                float x = -4000f + 0.4f * k, z = 3000f - 0.31f * k;
                float h = H(x, z, 77f, alive, out _);
                peak = Math.Max(peak, Math.Abs(h)); sum += h; sq += h * h; n++;
            }
            Check(peak <= bound, $"height within bound ({peak:F3} <= {bound:F3})");
            Check(Math.Abs(sum / n) < 0.03, $"mean sea level stays at the datum (mean {sum / n:F4})");

            // With drift off, gusts only rescale the heights: the ratio to the calm sea is 1 + gust * noise, inside [1-g, 1+g],
            // and it does vary from place to place.
            var gustOnly = new KAVSWaveStyle(1f, 0f, 0f, 0.8f);
            float rLo = float.MaxValue, rHi = float.MinValue;
            for (int k = 0; k < 4000; k++)
            {
                float x = -9000f + 4.7f * k, z = 2500f - 3.1f * k;
                float c = H(x, z, 40f, calm, out _);
                if (Math.Abs(c) < 0.05f) continue;
                float r = H(x, z, 40f, gustOnly, out _) / c;
                rLo = Math.Min(rLo, r); rHi = Math.Max(rHi, r);
            }
            Check(rLo >= 0.2f - 1e-3f && rHi <= 1.8f + 1e-3f, $"gust factor stays in [1-g, 1+g] ({rLo:F2}..{rHi:F2})");
            Check(rHi - rLo > 0.3f, $"gusts really vary the wave height across the sea (spread {rHi - rLo:F2})");
        }

        // Real slopes are small: the reason the shader exaggerates the shading normal.
        {
            double acc = 0; int n = 0;
            for (int k = 0; k < 20000; k++)
            {
                H(-2000f + 0.37f * k, 900f - 0.29f * k, 33f, calm, out Vector2 s);
                acc += s.x * s.x + s.y * s.y; n++;
            }
            double rms = Math.Sqrt(acc / n);
            Console.WriteLine($"INFO rms slope of the calm ocean {rms:F4} ({Math.Atan(rms) * 180 / Math.PI:F1} deg)");
        }

        // Choppy crests. The sideways offset field must be consistent with its Jacobian, the inverse used for queries must land
        // on the visible surface, and the chop must not fold the surface over (much) at the shipped strengths.
        {
            var chop = new KAVSWaveStyle(0.8f, 0.6f, 0.18f, 0.45f, 1.4f);

            // Jacobian from the analytic Hessian == finite difference of the offset map (grid point -> displaced point).
            var jErrors = new System.Collections.Generic.List<float>();
            for (int k = 0; k < 300; k++)
            {
                float x = -400f + 2.9f * k, z = 300f - 1.7f * k, t = 9f + 0.41f * k;
                KAVSNoiseWaves.Evaluate(new Vector3(x, 0, z), Layers, Speed, t, 0f, 1f, Phases, chop, out _, out _, out float jac);
                const float e = 0.01f;
                Vector2 Map(float px, float pz)
                {
                    KAVSNoiseWaves.Evaluate(new Vector3(px, 0, pz), Layers, Speed, t, 0f, 1f, Phases, chop, out _, out Vector2 o, out _);
                    return new Vector2(px + o.x, pz + o.y);
                }
                Vector2 xp = Map(x + e, z), xm = Map(x - e, z), zp = Map(x, z + e), zm = Map(x, z - e);
                // The Hessian ignores the (tiny) warp and gust gradients, so allow a small difference.
                float jxx = (xp.x - xm.x) / (2 * e), jxz = (zp.x - zm.x) / (2 * e), jzx = (xp.y - xm.y) / (2 * e), jzz = (zp.y - zm.y) / (2 * e);
                float fd = jxx * jzz - jxz * jzx;
                jErrors.Add(Math.Abs(fd - jac));
            }
            // The noise fade is only C1, so its Hessian jumps at cell edges: a finite difference straddling one disagrees there.
            jErrors.Sort();
            float medianJ = jErrors[jErrors.Count / 2], p90J = jErrors[jErrors.Count * 9 / 10];
            Check(medianJ < 0.01f && p90J < 0.06f, $"Jacobian from the Hessian matches the offset map's finite difference (median {medianJ:F4}, p90 {p90J:F4})");

            // Query inversion: the height reported at the displaced position equals the height of the grid point that lands there.
            float worstInv = 0f, worstNaive = 0f; double sumErrInverse = 0, sumErrNoInverse = 0;
            for (int k = 0; k < 500; k++)
            {
                float gx = -600f + 2.3f * k, gz = 500f - 1.1f * k, t = 30f + 0.2f * k;
                float h = KAVSNoiseWaves.Evaluate(new Vector3(gx, 0, gz), Layers, Speed, t, 0f, 1f, Phases, chop, out _, out Vector2 o, out _);
                var visible = new Vector3(gx + o.x, 0, gz + o.y);
                float queried = KAVSNoiseWaves.SampleHeight(visible, Layers, Speed, t, 0f, 1f, out _, Phases, chop);
                float naive = KAVSNoiseWaves.Evaluate(visible, Layers, Speed, t, 0f, 1f, Phases, chop, out _, out _, out _);
                worstInv = Math.Max(worstInv, Math.Abs(queried - h));
                sumErrInverse += Math.Abs(queried - h); worstNaive = Math.Max(worstNaive, Math.Abs(naive - h));
                sumErrNoInverse += Math.Abs(naive - h);
            }
            Check(worstInv < 0.03f, $"CPU query lands on the displaced surface (height error avg {sumErrInverse / 500:F4} / worst {worstInv:F4} m; without inversion avg {sumErrNoInverse / 500:F4} / worst {worstNaive:F4} m)");

            // Folding and whitecap statistics of the shipped strengths.
            foreach (float c in new[] { 1.0f, 1.4f, 2.0f, 3.0f })
            {
                var st = new KAVSWaveStyle(0.8f, 0.6f, 0.18f, 0.45f, c);
                int n = 0, belowFold = 0, whitecap = 0; float minJ = 9f; double offsetMax = 0;
                for (int k = 0; k < 40000; k++)
                {
                    float x = -3000f + 0.77f * k, z = 2000f - 0.43f * k, t = 12f + 0.003f * k;
                    KAVSNoiseWaves.Evaluate(new Vector3(x, 0, z), Layers, Speed, t, 0f, 1f, Phases, st, out _, out Vector2 o, out float jac);
                    n++; minJ = Math.Min(minJ, jac);
                    if (jac < KAVSNoiseWaves.MinJacobian) belowFold++;
                    if (jac < 0.6f) whitecap++;
                    offsetMax = Math.Max(offsetMax, Math.Sqrt(o.x * o.x + o.y * o.y));
                }
                Console.WriteLine($"INFO chop {c:F1}: min jacobian {minJ:F2}, folded {100.0 * belowFold / n:F2}%, pinched (<0.6) {100.0 * whitecap / n:F1}%, max offset {offsetMax:F2} m");
            }

            // Chop 0 is the old surface.
            float h0 = KAVSNoiseWaves.SampleHeight(new Vector3(10, 0, 20), Layers, Speed, 5f, 0f, 1f, out Vector2 s0, Phases, alive);
            float h1 = KAVSNoiseWaves.SampleHeight(new Vector3(10, 0, 20), Layers, Speed, 5f, 0f, 1f, out Vector2 s1, Phases, new KAVSWaveStyle(0.8f, 0.6f, 0.18f, 0.45f, 0f));
            Check(h0 == h1 && s0.x == s1.x && s0.y == s1.y, "chop 0 reproduces the surface without chop");
        }

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
