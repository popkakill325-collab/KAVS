namespace LowPolyLand
{
    /// <summary>
    /// Canonical integer coordinate mapping shared by streamed Unity Terrain tiles.
    /// </summary>
    public static class WorldGrid
    {
        public const int DefaultChunkSize = 64;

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
    /// Единственный источник высоты поверхности мира для Terrain, окружения и запросов высоты.
    /// </summary>
    public static class WorldField
    {
        public static float Height(float x, float z, in NoiseParams noise)
        {
            return LowPolyNoise.NaturalHeight(x, z, noise);
        }
    }
}
