using System;
using UnityEngine;

namespace HardArtcore.ShoreLine
{
    /// <summary>
    /// Optional "alive" motion for the KAVS noise ocean: waves travel with the wind (each layer at its own
    /// deep-water speed and a slightly different heading) and the amplitude breathes in slow gust patches.
    /// Default(KAVSWaveStyle) is the original, non-travelling ocean. Mirror of the float4 style in HAW_Waves.hlsl:
    /// (windX, windZ, drift, gust). Chop > 0 additionally pinches the crests: the surface points are also moved
    /// sideways along the wave slope (see KAVSNoiseWaves.SampleHeight).
    /// </summary>
    public readonly struct KAVSWaveStyle
    {
        public const float MaxGust = 0.8f;
        public const float MaxChop = 3f;

        public readonly float WindX, WindZ, Drift, Gust, Chop;

        public KAVSWaveStyle(float windX, float windZ, float drift, float gust, float chop = 0f)
        {
            WindX = windX;
            WindZ = windZ;
            Drift = Mathf.Max(drift, 0f);
            Gust = Mathf.Clamp(gust, 0f, MaxGust);
            Chop = Mathf.Clamp(chop, 0f, MaxChop);
        }

        /// <summary>Largest factor the gust patches can apply to the wave heights (for bounds).</summary>
        public float MaxHeightScale => 1f + Gust;
    }

    /// <summary>
    /// CPU mirror of HAW_NoiseOceanOffset. The KAVS ocean uses a time-evolving, domain-warped noise field,
    /// not a sum of directional sine waves. Layer = seedOffsetX, seedOffsetZ, amplitude, feature size.
    /// </summary>
    public static class KAVSNoiseWaves
    {
        const float WarpScale = 0.0065f;
        const float WarpAmount = 8f;

        // sqrt(g * 2 / 2pi): deep-water phase speed is DriftSpeedScale * sqrt(feature size) m/s for a wave of two cells.
        const float DriftSpeedScale = 1.77f;

        // Choppy crests: the Jacobian of the sideways mapping never counts below this when the normal is built, so a
        // fold (Jacobian <= 0) cannot flip or blow up the shading. The raw value is what drives the foam.
        public const float MinJacobian = 0.15f;
        const int ChopInverseIterations = 2;

        // Heading of each layer relative to the wind (radians 0, 0.5, -0.65, 1.1): wind-sea spread, so layers
        // never slide along one common line. Literals mirror HAW_LayerWindCos/Sin in HAW_Waves.hlsl.
        internal static readonly float[] LayerWindCos = { 1f, 0.87758256f, 0.79608380f, 0.45359612f };
        internal static readonly float[] LayerWindSin = { 0f, 0.47942554f, -0.60518641f, 0.89120736f };

        public static float MaxAmplitude(ReadOnlySpan<Vector4> layers)
        {
            float maximum = 0f;
            int count = Mathf.Min(layers.Length, 4);
            for (int i = 0; i < count; i++)
                maximum += Mathf.Abs(layers[i].z);
            return maximum;
        }

        /// <summary>
        /// Surface height at a world position. With <see cref="KAVSWaveStyle.Chop"/> the visible surface is displaced
        /// sideways, so the point that ends up at positionWS is found first (two fixed-point steps; measured against
        /// the exact surface the height error averages about a millimetre and stays within a few centimetres at worst,
        /// where leaving the inversion out gives centimetres on average and up to ~20 cm).
        /// <paramref name="slope"/> is the slope of the displaced surface.
        /// </summary>
        public static float SampleHeight(Vector3 positionWS, ReadOnlySpan<Vector4> layers, float speed, float time,
            float baseHeight, float damping, out Vector2 slope, Vector4 phases = default,
            KAVSWaveStyle style = default)
        {
            if (style.Chop <= 0f)
                return Evaluate(positionWS, layers, speed, time, baseHeight, damping, phases, style,
                    out slope, out _, out _);

            Vector3 grid = positionWS;
            for (int i = 0; i < ChopInverseIterations; i++)
            {
                Evaluate(grid, layers, speed, time, baseHeight, damping, phases, style, out _, out Vector2 offset, out _);
                grid = new Vector3(positionWS.x - offset.x, positionWS.y, positionWS.z - offset.y);
            }
            return Evaluate(grid, layers, speed, time, baseHeight, damping, phases, style, out slope, out _, out _);
        }

        /// <summary>
        /// The surface at one grid point (the point before the sideways choppy offset): height, the slope of the
        /// displaced surface, the sideways offset and the Jacobian of the sideways mapping (1 = undisturbed, below 1 =
        /// points bunched up, i.e. a pinched crest, 0 and below = folded over).
        /// </summary>
        internal static float Evaluate(Vector3 positionWS, ReadOnlySpan<Vector4> layers, float speed, float time,
            float baseHeight, float damping, Vector4 phases, KAVSWaveStyle style,
            out Vector2 slope, out Vector2 offsetXZ, out float jacobian)
        {
            offsetXZ = Vector2.zero;
            jacobian = 1f;
            int count = Mathf.Min(layers.Length, 4);
            if (count == 0)
            {
                slope = Vector2.zero;
                return baseHeight;
            }

            Vector4 first = layers[0];
            float warpTime = time * speed / 120f;
            ValueNoise3(new Vector3(positionWS.x * WarpScale + first.x + 17.17f,
                positionWS.z * WarpScale + first.y - 31.7f, warpTime + phases.x * 0.1f),
                out float warpX, out Vector3 warpGradX);
            ValueNoise3(new Vector3(positionWS.x * WarpScale + first.x - 53.1f,
                positionWS.z * WarpScale + first.y + 79.3f, warpTime + phases.x * 0.1f + 19.7f),
                out float warpZ, out Vector3 warpGradZ);

            Vector2 warp = new Vector2(warpX, warpZ) * WarpAmount;

            // Gust patches: the (already evaluated) low-frequency warp noise also scales the wave height.
            float gustScale = 1f + style.Gust * warpX;
            Vector2 gustGradient = new Vector2(warpGradX.x, warpGradX.y) * (style.Gust * WarpScale);

            float windLength = Mathf.Sqrt(style.WindX * style.WindX + style.WindZ * style.WindZ);
            float windX = windLength > 1e-4f ? style.WindX / windLength : 0f;
            float windZ = windLength > 1e-4f ? style.WindZ / windLength : 0f;
            Vector2 warpDx = new Vector2(warpGradX.x, warpGradZ.x) * (WarpScale * WarpAmount);
            Vector2 warpDz = new Vector2(warpGradX.y, warpGradZ.y) * (WarpScale * WarpAmount);

            float displacement = 0f;
            Vector2 totalSlope = Vector2.zero;
            Vector2 chopOffset = Vector2.zero;
            float chopXX = 0f, chopXZ = 0f, chopZZ = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector4 layer = layers[i];
                float featureSize = Mathf.Max(Mathf.Abs(layer.w), 0.25f);
                float inverseFeature = 1f / featureSize;

                // The layer's pattern travels downwind at a fraction of its deep-water speed, on top of its
                // in-place evolution along the time axis.
                float cs = LayerWindCos[i], sn = LayerWindSin[i];
                float travel = style.Drift * speed * DriftSpeedScale * Mathf.Sqrt(featureSize) * time;
                float advectX = (windX * cs - windZ * sn) * travel;
                float advectZ = (windX * sn + windZ * cs) * travel;

                Vector3 q = new Vector3((positionWS.x + warp.x - advectX) * inverseFeature + layer.x,
                    (positionWS.z + warp.y - advectZ) * inverseFeature + layer.y,
                    time * speed * inverseFeature + phases[i]);
                float noise;
                Vector3 noiseGradient;
                float amplitude = layer.z;
                if (style.Chop > 0f)
                {
                    ValueNoise3Hessian(q, out noise, out noiseGradient, out Vector3 noiseHessian);

                    // Each layer moves points along its own slope: offset = chop * height scale * dh/dq. Its
                    // derivative (the layer's Hessian, scaled by 1/feature size) builds the Jacobian.
                    float k = style.Chop * amplitude * gustScale;
                    chopOffset.x += k * noiseGradient.x;
                    chopOffset.y += k * noiseGradient.y;
                    float ki = k * inverseFeature;
                    chopXX += ki * noiseHessian.x;
                    chopXZ += ki * noiseHessian.y;
                    chopZZ += ki * noiseHessian.z;
                }
                else
                {
                    ValueNoise3(q, out noise, out noiseGradient);
                }

                displacement += noise * amplitude * gustScale;
                totalSlope.x += amplitude * (gustScale * inverseFeature *
                    (noiseGradient.x * (1f + warpDx.x) + noiseGradient.y * warpDx.y) + gustGradient.x * noise);
                totalSlope.y += amplitude * (gustScale * inverseFeature *
                    (noiseGradient.x * warpDz.x + noiseGradient.y * (1f + warpDz.y)) + gustGradient.y * noise);
            }

            slope = totalSlope * damping;
            if (style.Chop > 0f)
            {
                offsetXZ = chopOffset * damping;
                float mxx = 1f + chopXX * damping, mxz = chopXZ * damping, mzz = 1f + chopZZ * damping;
                jacobian = mxx * mzz - mxz * mxz;

                // Slope of the displaced surface = M^-1 * (slope of the height field), M clamped away from singular.
                float inverseDet = 1f / Mathf.Max(jacobian, MinJacobian);
                slope = new Vector2((mzz * slope.x - mxz * slope.y) * inverseDet,
                    (mxx * slope.y - mxz * slope.x) * inverseDet);
            }
            return baseHeight + displacement * damping;
        }

        static void ValueNoise3(Vector3 p, out float value, out Vector3 gradient)
        {
            int ix = Mathf.FloorToInt(p.x), iy = Mathf.FloorToInt(p.y), iz = Mathf.FloorToInt(p.z);
            float fx = p.x - ix, fy = p.y - iy, fz = p.z - iz;
            float ux = Fade(fx), uy = Fade(fy), uz = Fade(fz);

            float c000 = Hash(ix, iy, iz), c100 = Hash(ix + 1, iy, iz);
            float c010 = Hash(ix, iy + 1, iz), c110 = Hash(ix + 1, iy + 1, iz);
            float c001 = Hash(ix, iy, iz + 1), c101 = Hash(ix + 1, iy, iz + 1);
            float c011 = Hash(ix, iy + 1, iz + 1), c111 = Hash(ix + 1, iy + 1, iz + 1);

            float x00 = Mathf.Lerp(c000, c100, ux), x10 = Mathf.Lerp(c010, c110, ux);
            float x01 = Mathf.Lerp(c001, c101, ux), x11 = Mathf.Lerp(c011, c111, ux);
            float y0 = Mathf.Lerp(x00, x10, uy), y1 = Mathf.Lerp(x01, x11, uy);
            value = Mathf.Lerp(y0, y1, uz);

            float dx0 = Mathf.Lerp(c100 - c000, c110 - c010, uy);
            float dx1 = Mathf.Lerp(c101 - c001, c111 - c011, uy);
            gradient.x = Mathf.Lerp(dx0, dx1, uz) * FadeDerivative(fx);
            gradient.y = Mathf.Lerp(x10 - x00, x11 - x01, uz) * FadeDerivative(fy);
            gradient.z = (y1 - y0) * FadeDerivative(fz);
        }

        // Same noise as ValueNoise3, plus the Hessian of its XZ plane (xx, xz, zz) for the choppy Jacobian.
        static void ValueNoise3Hessian(Vector3 p, out float value, out Vector3 gradient, out Vector3 hessian)
        {
            int ix = Mathf.FloorToInt(p.x), iy = Mathf.FloorToInt(p.y), iz = Mathf.FloorToInt(p.z);
            float fx = p.x - ix, fy = p.y - iy, fz = p.z - iz;
            float ux = Fade(fx), uy = Fade(fy), uz = Fade(fz);

            float c000 = Hash(ix, iy, iz), c100 = Hash(ix + 1, iy, iz);
            float c010 = Hash(ix, iy + 1, iz), c110 = Hash(ix + 1, iy + 1, iz);
            float c001 = Hash(ix, iy, iz + 1), c101 = Hash(ix + 1, iy, iz + 1);
            float c011 = Hash(ix, iy + 1, iz + 1), c111 = Hash(ix + 1, iy + 1, iz + 1);

            float x00 = Mathf.Lerp(c000, c100, ux), x10 = Mathf.Lerp(c010, c110, ux);
            float x01 = Mathf.Lerp(c001, c101, ux), x11 = Mathf.Lerp(c011, c111, ux);
            float y0 = Mathf.Lerp(x00, x10, uy), y1 = Mathf.Lerp(x01, x11, uy);
            value = Mathf.Lerp(y0, y1, uz);

            float dx00 = c100 - c000, dx10 = c110 - c010, dx01 = c101 - c001, dx11 = c111 - c011;
            float ax = Mathf.Lerp(Mathf.Lerp(dx00, dx10, uy), Mathf.Lerp(dx01, dx11, uy), uz);
            float ay = Mathf.Lerp(x10 - x00, x11 - x01, uz);
            float dfx = FadeDerivative(fx), dfy = FadeDerivative(fy);
            gradient.x = ax * dfx;
            gradient.y = ay * dfy;
            gradient.z = (y1 - y0) * FadeDerivative(fz);

            hessian.x = ax * FadeSecondDerivative(fx);
            hessian.y = dfx * dfy * Mathf.Lerp(dx10 - dx00, dx11 - dx01, uz);
            hessian.z = ay * FadeSecondDerivative(fy);
        }

        static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 2147483647u;
                h ^= 0x9E3779B9u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00ffffffu) * (2f / 16777215f) - 1f;
            }
        }

        static float Fade(float t) => t * t * (3f - 2f * t);
        static float FadeDerivative(float t) => 6f * t * (1f - t);
        static float FadeSecondDerivative(float t) => 6f - 12f * t;
    }
}

