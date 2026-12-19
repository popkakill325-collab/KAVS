using System;

namespace HardArtcore.ShoreLine
{
    /// <summary>How far a generated ocean mesh carries waves. Auto is Short on mobile and Long elsewhere.</summary>
    public enum WaveDistance { Auto, Short, Medium, Long, LongCompact }

    /// <summary>Where a WaterSurface's mesh comes from: the assigned asset, or generated from its Wave Distance.</summary>
    public enum MeshSource { Asset, Generated }

    /// <summary>Ring layout of the generated ocean mesh for each Wave Distance level.</summary>
    public static class OceanLevels
    {
        /// <summary>Spacing of every level's centre grid, in metres.</summary>
        public const float FineSpacing = 0.75f;

        /// <summary>A new layout for <paramref name="level"/>; resolve Auto first with <see cref="Resolve"/>.</summary>
        // Vertex counts with the radial skirt: Short 26 561, Medium 42 217, LongCompact 104 097, Long 226 441.
        // LongCompact keeps the same 3 m outer ring as Long and reaches 432 m, covering the full outer edges of a 6-chunk (64 m) terrain radius with snap margin.
        // Long keeps the 3 m ring through 678 m for larger desktop streaming radii.
        public static OceanLayout Layout(WaveDistance level) => level switch
        {
            WaveDistance.Short => new OceanLayout { FineSpacing = FineSpacing, HalfSizes = new[] { 60f } }, // today's 120 m / 160-quad grid
            WaveDistance.Medium => new OceanLayout { FineSpacing = FineSpacing, HalfSizes = new[] { 48f, 72f, 222f } },
            WaveDistance.LongCompact => new OceanLayout { FineSpacing = FineSpacing, HalfSizes = new[] { 48f, 72f, 432f } },
            WaveDistance.Long => new OceanLayout { FineSpacing = FineSpacing, HalfSizes = new[] { 48f, 72f, 678f } },
            _ => throw new ArgumentException("Resolve Auto to a level first.", nameof(level)),
        };

        public static WaveDistance Resolve(WaveDistance level, bool mobile) =>
            level != WaveDistance.Auto ? level : mobile ? WaveDistance.Short : WaveDistance.Long;
    }
}
