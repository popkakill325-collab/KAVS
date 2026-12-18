using UnityEngine;

namespace HardArtcore.ShoreLine
{
    /// <summary>The water at one point, from <see cref="WaterSurface.SampleSurface(System.ReadOnlySpan{Vector3}, System.Span{WaterSample})"/>.
    /// A struct so later versions can add fields.</summary>
    public struct WaterSample
    {
        /// <summary>World height of the surface (m): waves plus every source's height.</summary>
        public float Height;

        /// <summary>Unit surface normal, from the waves' and the sources' slopes.</summary>
        public Vector3 Normal;

        /// <summary>Horizontal water velocity at the surface (m/s, world XZ): the sum of the sources' flow. The waves add none.</summary>
        public Vector2 Flow;
    }
}
