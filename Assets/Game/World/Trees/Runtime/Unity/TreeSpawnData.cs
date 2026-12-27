using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Deterministic placement emitted by the terrain's Burst props job.
    /// Position is local to the owning 64 m terrain chunk; Id is stable for the world seed and grid cell.
    /// Variant follows the baked kit order: species * 2 + variant seed.
    /// </summary>
    [Serializable]
    public struct TreeSpawnData
    {
        public Vector3 localPosition;
        public float yawDegrees;
        public float scale;
        public int variant;
        public ulong id;
    }
}
