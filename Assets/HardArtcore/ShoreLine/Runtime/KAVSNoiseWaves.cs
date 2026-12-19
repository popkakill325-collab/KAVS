using System;
using UnityEngine;

namespace HardArtcore.ShoreLine
{
    /// <summary>
    /// Optional "alive" motion for the KAVS noise ocean: waves travel with the wind (each layer at its own
    /// deep-water speed and a slightly different heading) and the amplitude breathes in slow gust patches.
    /// Default(KAVSWaveStyle) is the original, non-travelling ocean. Mirror of the float4 style in HAW_Waves.hlsl:
    /// (windX, windZ, drift, gust).
    /// </summary>
    public readonly struct KAVSWaveStyle
    {
        public const float MaxGust = 0.8f;

        public readonly float WindX, WindZ, Drift, Gust;

        public KAVSWaveStyle(float windX, float windZ, float drift, float gust)
        {
            WindX = windX;
            WindZ = windZ;
            Drift = Mathf.Max(drift, 0f);
            Gust = Mathf.Clamp(gust, 0f, MaxGust);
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

        public static float SampleHeight(Vector3 positionWS, ReadOnlySpan<Vector4> layers, float speed, float time,
            float baseHeight, float damping, out Vector2 slope, Vector4 phases = default,
            KAVSWaveStyle style = default)
        {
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
                ValueNoise3(q, out float noise, out Vector3 noiseGradient);

                float amplitude = layer.z;
                displacement += noise * amplitude * gustScale;
                totalSlope.x += amplitude * (gustScale * inverseFeature *
                    (noiseGradient.x * (1f + warpDx.x) + noiseGradient.y * warpDx.y) + gustGradient.x * noise);
                totalSlope.y += amplitude * (gustScale * inverseFeature *
                    (noiseGradient.x * warpDz.x + noiseGradient.y * (1f + warpDz.y)) + gustGradient.y * noise);
            }

            slope = totalSlope * damping;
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
    }
}

