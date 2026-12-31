using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Cubic curve with a taper. Sampled by each LOD at its own resolution.</summary>
    public sealed class Limb
    {
        public Vector3 a, b, c, d;
        public float r0, r1;
        public float bend0, bend1;   // wind weight at both ends
        public float phase;
        public int level;            // 0 trunk, 1 main limb, 2 branch
        /// <summary>Index of the limb this one grows from; -1 for the trunk.</summary>
        public int parentIndex = -1;
        /// <summary>Attachment position on the parent Bezier curve, in the range 0..1.</summary>
        public float parentT;

        public Vector3 Point(float t) => TreeMath.Bezier(a, b, c, d, t);
        public float Radius(float t) => Mathf.Lerp(r0, r1, t);
        public float Bend(float t) => Mathf.Lerp(bend0, bend1, t * t);
    }

    /// <summary>One rounded mass of leaves: an ellipsoid.</summary>
    public struct Puff
    {
        public Vector3 center;
        public Vector3 radii;
        public float phase;
        public float tone;   // -1..1, small per mass colour shift

        /// <summary>Below 1 the point is inside.</summary>
        public float Distance(Vector3 p)
        {
            float x = (p.x - center.x) / radii.x, y = (p.y - center.y) / radii.y, z = (p.z - center.z) / radii.z;
            return Mathf.Sqrt(x * x + y * y + z * z);
        }
    }

    /// <summary>Skeleton and crown of one tree, independent of any LOD.</summary>
    public sealed class TreeShape
    {
        public TreeSettings settings;
        public readonly List<Limb> limbs = new List<Limb>(32);
        public readonly List<Puff> puffs = new List<Puff>(40);
        /// <summary>Palm only: midrib of every frond (r0 = longest leaflet, level = tier from the top).</summary>
        public readonly List<Limb> fronds = new List<Limb>();
        /// <summary>Palm only: coconuts and the crown bulb.</summary>
        public readonly List<Puff> nuts = new List<Puff>();
        public float height, crownRadius, trunkRadius;
        public float crownBottom, crownTop;
        public Vector3 crownCenter;
    }
}
