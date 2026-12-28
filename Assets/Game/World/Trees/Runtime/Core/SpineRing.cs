using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// One ring of the close-up trunk mesh. A vertex at angle a sits at
    /// center + (side cos a + up sin a) * radius * (1 + foot * (0.75 + 0.4 max(0, sin 4a))),
    /// with uv (wraps * a / 2pi, v). Chopping builds stumps and logs from these, so they match the standing tree.
    /// </summary>
    [Serializable]
    public struct SpineRing
    {
        public Vector3 center, side, up;
        public float radius, foot, v, wraps, shade;
    }
}
