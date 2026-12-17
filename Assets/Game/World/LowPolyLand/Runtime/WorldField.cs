using System;

namespace LowPolyLand
{
    /// <summary>
    /// Canonical one-metre lattice in the terrain generator's local coordinate frame.
    /// Convert integer sample coordinates to float only at the noise/mesh boundary.
    /// </summary>
    public static class WorldGrid
    {
        public const int CellSize = 1;
        public const int DefaultChunkSize = 64;
        public const int MinSurfaceResolution = 16;
        public const int MaxSurfaceResolution = 96;

        /// <summary>
        /// Selects the closest integer cell step that divides the chunk and keeps
        /// all five LOD resolutions nested (base resolution is a multiple of 16).
        /// </summary>
        public static int ResolveSurfaceResolution(int chunkSize, float requestedCellSize, out int sampleStep)
        {
            if (chunkSize < DefaultChunkSize || chunkSize % CellSize != 0)
                throw new ArgumentOutOfRangeException(nameof(chunkSize), chunkSize, "Chunk size must be an integer number of metres.");

            if (float.IsNaN(requestedCellSize) || float.IsInfinity(requestedCellSize) || requestedCellSize <= 0f)
                requestedCellSize = CellSize;

            int bestResolution = 0;
            int bestStep = 0;
            float bestError = float.MaxValue;
            for (int resolution = MinSurfaceResolution; resolution <= MaxSurfaceResolution; resolution += 16)
            {
                if (chunkSize % resolution != 0) continue;
                int step = chunkSize / resolution;
                if (step < CellSize || step % CellSize != 0) continue;

                float error = Math.Abs(requestedCellSize - step);
                if (error < bestError ||
                    (Math.Abs(error - bestError) <= 0.000001f && (bestStep == 0 || step < bestStep)))
                {
                    bestResolution = resolution;
                    bestStep = step;
                    bestError = error;
                }
            }

            if (bestResolution == 0)
                throw new ArgumentOutOfRangeException(nameof(chunkSize), chunkSize,
                    "No integer grid step supports five nested LOD levels for this chunk size.");

            sampleStep = bestStep;
            return bestResolution;
        }

        public static long ChunkOrigin(int chunkCoordinate, int chunkSize)
        {
            return (long)chunkCoordinate * chunkSize;
        }

        public static long SampleCoordinate(int chunkCoordinate, int chunkSize, int sampleIndex, int sampleStep)
        {
            return ChunkOrigin(chunkCoordinate, chunkSize) + (long)sampleIndex * sampleStep;
        }
    }

    /// <summary>
    /// Единственный источник высоты поверхности мира. Все LOD-чанки, подземные блоки,
    /// раскопки и запросы высоты используют одну и ту же функцию.
    /// </summary>
    public static class WorldField
    {
        public static float Height(float x, float z, in NoiseParams noise)
        {
            return LowPolyNoise.NaturalHeight(x, z, noise);
        }
    }
}
