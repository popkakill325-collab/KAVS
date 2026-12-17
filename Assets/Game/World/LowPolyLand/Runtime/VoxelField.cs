using Unity.Mathematics;

namespace LowPolyLand
{
    /// <summary>
    /// Поле полностью заполненной породы. Ниже поверхности плотность всегда положительная:
    /// пещеры и рудные включения не генерируются.
    /// </summary>
    public static class VoxelField
    {
        /// <summary>Плотность: положительное значение — сплошной материал, отрицательное — воздух над поверхностью.</summary>
        public static float Density(float3 p, float surfaceHeight)
        {
            return surfaceHeight - p.y;
        }

        /// <summary>
        /// Цвет грани объёмного меша: только тонкая поверхностная кромка наследует цвет ландшафта,
        /// вся порода под поверхностью имеет единый каменный материал.
        /// </summary>
        public static float3 Shade(float3 worldPosition, float3 normal, float surfaceHeight, float moisture,
                                   in PaletteParams palette, out float material, out float darkness)
        {
            float depth = surfaceHeight - worldPosition.y;
            darkness = math.smoothstep(2f, 14f, depth);

            if (depth > -0.5f && depth < 0.9f)
                return TerrainColor.Evaluate(surfaceHeight, normal.y, worldPosition.xz, moisture, palette, out material);

            material = MatId.Rock;
            float hash = math.frac(math.sin(math.dot(
                worldPosition.xz + worldPosition.y * 1.7f,
                new float2(12.9898f, 78.233f))) * 43758.5453f);
            float variation = 1f + (hash - 0.5f) * 0.12f;
            return math.saturate(palette.stone * variation);
        }

        /// <summary>Материал при копании: верхняя кромка — грунт/песок, вся глубина — камень.</summary>
        public static int MinedMaterial(float3 position, float surfaceHeight, float moisture, in PaletteParams palette)
        {
            float depth = surfaceHeight - position.y;
            if (depth <= -0.5f || depth >= 0.9f)
                return (int)MatId.Rock;

            TerrainColor.Evaluate(surfaceHeight, 1f, position.xz, moisture, palette, out float surfaceMaterial);
            if (surfaceMaterial == MatId.Sand) return (int)MatId.Sand;
            if (surfaceMaterial == MatId.Rock || surfaceMaterial == MatId.Snow) return (int)MatId.Rock;
            return (int)MatId.Dirt;
        }
    }
}