namespace LowPolyLand
{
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
