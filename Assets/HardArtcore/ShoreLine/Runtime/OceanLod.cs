using UnityEngine;

namespace HardArtcore.ShoreLine
{
    /// <summary>
    /// Ring layout of a generated ocean mesh: a centre grid plus square rings, each ring twice as coarse as the one inside it.
    /// <see cref="HalfSizes"/>[0] is the centre grid's half-size and [k] ring k's outer half-size, in metres.
    /// </summary>
    public sealed class OceanLayout
    {
        /// <summary>Vertex spacing of the centre grid (ring 0), in metres.</summary>
        public float FineSpacing;
        public float[] HalfSizes;

        public int Rings => HalfSizes.Length - 1;

        public float Spacing(int ring) => FineSpacing * (1 << ring);

        /// <summary>Furthest the mesh centre can sit from the camera once snapped to the coarsest spacing.</summary>
        public float MaxOffset => Spacing(Rings) * Mathf.Sqrt(2f) / 2f;
    }

    /// <summary>
    /// CPU mirror of the HAW_Ocean* functions in HAW_Waves.hlsl: how much of each wave a vertex of a generated ocean mesh
    /// keeps, so a wave fades out before its ring is too coarse to show it. Any change here must be mirrored in the shader.
    /// </summary>
    public static class OceanLod
    {
        const float MinWavelength = 0.01f;

        /// <summary>0 at the ring's inner edge, 1 at its outer edge, for any snap offset; odd vertices move by this toward the coarser lattice.</summary>
        /// <param name="cameraDistance">Horizontal Chebyshev distance (max of |dx|, |dz|) from the camera to the vertex.</param>
        public static float Morph(int ring, float cameraDistance, OceanLayout l)
        {
            float outer = l.HalfSizes[ring];
            float band = 0.25f * (outer - (ring > 0 ? l.HalfSizes[ring - 1] : 0f));
            return Mathf.Clamp01((cameraDistance - (outer - l.MaxOffset - band)) / band);
        }

        /// <summary>Weight 0..1 of a wave for a vertex in <paramref name="ring"/>, blending to the next ring's spacing across the morph band.</summary>
        public static float WaveWeight(float wavelength, int ring, float cameraDistance, OceanLayout l)
        {
            // Beyond the last ring the next spacing counts as infinite.
            float next = ring < l.Rings ? Weight(wavelength, l.Spacing(ring + 1)) : 0f;
            return Mathf.Lerp(Weight(wavelength, l.Spacing(ring)), next, Morph(ring, cameraDistance, l));
        }

        /// <summary>The weight at <paramref name="distance"/> from the camera, for a mesh centred exactly on it (no snap offset).</summary>
        public static float WeightAt(float wavelength, float distance, OceanLayout l)
        {
            int ring = 0;
            while (ring < l.Rings && distance > l.HalfSizes[ring]) ring++;
            return distance > l.HalfSizes[ring] ? 0f : WaveWeight(wavelength, ring, distance, l);
        }

        // 1 while the spacing is under a third of the wavelength, 0 from half the wavelength (too coarse to show it).
        static float Weight(float wavelength, float spacing)
        {
            wavelength = Mathf.Max(wavelength, MinWavelength);
            float t = Mathf.Clamp01((spacing - wavelength / 3f) / (wavelength / 6f)); // = HLSL smoothstep(wavelength / 3, wavelength / 2, spacing)
            return 1f - t * t * (3f - 2f * t);
        }
    }
}
