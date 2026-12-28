using System;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Deterministic placement emitted by the terrain's Burst props job.
    /// Position is local to the owning Terrain chunk. Id is stable for the world seed and grid cell.
    /// Variant follows the compact Tree Kit layout: one slot per regular species, two for Palm.
    /// </summary>
    [Serializable]
    public struct TreeSpawnData
    {
        public float x, y, z;
        public float yawDegrees;
        public float scale;
        public int variant;
        public ulong id;
    }
}
