using System;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>Идентификаторы материалов (в UV0.x вершины). По ним шейдер накладывает текстуру.</summary>
    public static class MatId
    {
        public const float Turf = 0f, Dirt = 1f, Rock = 2f, Sand = 3f, Snow = 4f, Bark = 5f, Birch = 6f, Leaves = 7f, Needles = 8f;
    }

    [Serializable]
    public class TerrainPalette
    {
        [Header("Слои земли (сверху вниз: дёрн → грунт → камень)")]
        public Color seabed = new Color(0.36f, 0.48f, 0.50f);
        public Color sand = new Color(0.93f, 0.85f, 0.60f);
        [Tooltip("Грунт на склонах")]
        public Color dirt = new Color(0.46f, 0.34f, 0.22f);
        [Tooltip("Дёрн в сухих местах")]
        public Color grassDry = new Color(0.70f, 0.74f, 0.36f);
        [Tooltip("Дёрн во влажных местах")]
        public Color grass = new Color(0.45f, 0.74f, 0.30f);
        public Color forest = new Color(0.20f, 0.50f, 0.25f);
        public Color rock = new Color(0.50f, 0.48f, 0.46f);
        public Color snow = new Color(0.96f, 0.98f, 1.00f);

        [Header("Под землёй: сплошной камень")]
        public Color stone = new Color(0.43f, 0.42f, 0.43f);

        [Header("Деревья")]
        public Color trunk = new Color(0.40f, 0.27f, 0.16f);
        public Color birch = new Color(0.90f, 0.89f, 0.84f);
        public Color leaves = new Color(0.36f, 0.64f, 0.20f);
        public Color birchLeaves = new Color(0.58f, 0.76f, 0.26f);
        public Color acacia = new Color(0.55f, 0.62f, 0.22f);
        public Color pine = new Color(0.14f, 0.40f, 0.27f);

        [Header("Высоты (метры)")]
        public float waterLevel = 0f;
        public float sandWidth = 1.5f;
        public float forestFrom = 4f, forestTo = 16f;
        public float rockFrom = 62f;
        public float snowFrom = 88f;
        [Tooltip("Склон, на котором начинается голый камень (грунт появляется раньше)")]
        [Range(0.1f, 0.7f)] public float rockSlope = 0.26f;
        [Range(0f, 0.2f)] public float colorJitter = 0.06f;

        static float3 C(Color c)
        {
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) c = c.linear;
            return new float3(c.r, c.g, c.b);
        }

        public PaletteParams ToParams() => new PaletteParams
        {
            seabed = C(seabed), sand = C(sand), dirt = C(dirt), grassDry = C(grassDry), grass = C(grass),
            forest = C(forest), rock = C(rock), snow = C(snow),
            stone = C(stone),
            trunk = C(trunk), birch = C(birch), leaves = C(leaves), birchLeaves = C(birchLeaves),
            acacia = C(acacia), pine = C(pine),
            waterLevel = waterLevel, sandWidth = sandWidth, forestFrom = forestFrom, forestTo = forestTo,
            rockFrom = rockFrom, snowFrom = snowFrom, rockSlope = rockSlope, jitter = colorJitter
        };
    }

    public struct PaletteParams
    {
        public float3 seabed, sand, dirt, grassDry, grass, forest, rock, snow;
        public float3 stone;
        public float3 trunk, birch, leaves, birchLeaves, acacia, pine;
        public float waterLevel, sandWidth, forestFrom, forestTo, rockFrom, snowFrom, rockSlope, jitter;
    }

    /// <summary>
    /// Коэффициенты lerp-цепочки палитры: влажность дёрна, лес, грунт, пляж, дно, камень, снег.
    /// Один и тот же набор питает цвет вершины и веса слоёв Unity Terrain.
    /// </summary>
    public struct PaletteBlend
    {
        public float wet, forest, dirt, beach, under, rock, snow;
    }

    /// <summary>Слои рельефа: дёрн → грунт → камень → снег, пляж и дно. Общие для мешей, Unity Terrain и превью в редакторе.</summary>
    public static class TerrainColor
    {
        /// <summary>Порядок слоёв Unity Terrain: сухой дёрн, дёрн, лес, грунт, песок, дно, камень, снег.</summary>
        public const int LayerCount = 8;
        public const int LayerGrassDry = 0, LayerGrass = 1, LayerForest = 2, LayerDirt = 3,
                         LayerSand = 4, LayerSeabed = 5, LayerRock = 6, LayerSnow = 7;

        public static float3 LayerColor(int layer, in PaletteParams pal)
        {
            switch (layer)
            {
                case LayerGrassDry: return pal.grassDry;
                case LayerGrass: return pal.grass;
                case LayerForest: return pal.forest;
                case LayerDirt: return pal.dirt;
                case LayerSand: return pal.sand;
                case LayerSeabed: return pal.seabed;
                case LayerRock: return pal.rock;
                default: return pal.snow;
            }
        }

        public static PaletteBlend Blend(float h, float ny, float moisture, in PaletteParams pal)
        {
            float slope = 1f - ny;
            PaletteBlend b;
            b.wet = math.smoothstep(-0.25f, 0.35f, moisture);
            b.forest = math.smoothstep(pal.forestFrom, pal.forestTo, h)
                     * math.smoothstep(0f, 0.5f, moisture)
                     * (1f - math.smoothstep(pal.rockFrom * 0.75f, pal.rockFrom, h));
            b.dirt = math.smoothstep(0.07f, 0.17f, slope);
            b.beach = 1f - math.smoothstep(pal.waterLevel + pal.sandWidth * 0.5f, pal.waterLevel + pal.sandWidth * 1.5f, h);
            b.under = math.saturate((pal.waterLevel - h) / 6f);
            b.rock = math.max(
                math.smoothstep(pal.rockSlope, pal.rockSlope + 0.10f, slope),
                math.smoothstep(pal.rockFrom, pal.rockFrom + 12f, h));
            b.snow = math.smoothstep(pal.snowFrom, pal.snowFrom + 10f, h) * math.smoothstep(0.45f, 0.7f, ny);
            return b;
        }

        /// <summary>
        /// Цвет палитры — цепочка lerp, значит он точно раскладывается в выпуклую комбинацию восьми базовых цветов.
        /// w0 = (сухой дёрн, дёрн, лес, грунт), w1 = (песок, дно, камень, снег); сумма весов равна 1.
        /// </summary>
        public static void Weights(in PaletteBlend b, out float4 w0, out float4 w1)
        {
            float4 a = new float4((1f - b.wet) * (1f - b.forest), b.wet * (1f - b.forest), b.forest, 0f);
            float4 r = float4.zero;

            a *= 1f - b.dirt; a.w += b.dirt;
            float k = 1f - b.beach; a *= k; r *= k; r.x += b.beach;
            k = 1f - b.under; a *= k; r *= k; r.y += b.under;
            k = 1f - b.rock; a *= k; r *= k; r.z += b.rock;
            k = 1f - b.snow; a *= k; r *= k; r.w += b.snow;

            w0 = a;
            w1 = r;
        }

        public static float3 Evaluate(float h, float ny, float2 cxz, float moisture,
                                      in PaletteParams pal, out float mat)
        {
            PaletteBlend b = Blend(h, ny, moisture, pal);

            float3 turf = math.lerp(pal.grassDry, pal.grass, b.wet);
            turf = math.lerp(turf, pal.forest, b.forest);

            float3 c = math.lerp(turf, pal.dirt, b.dirt);
            c = math.lerp(c, pal.sand, b.beach);
            c = math.lerp(c, pal.seabed, b.under);
            c = math.lerp(c, pal.rock, b.rock);
            c = math.lerp(c, pal.snow, b.snow);

            mat = MatId.Turf;
            if (b.dirt > 0.5f) mat = MatId.Dirt;
            if (b.beach > 0.5f || b.under > 0.5f) mat = MatId.Sand;
            if (b.rock > 0.5f) mat = MatId.Rock;
            if (b.snow > 0.5f) mat = MatId.Snow;

            float hsh = math.frac(math.sin(math.dot(cxz, new float2(12.9898f, 78.233f))) * 43758.5453f);
            c *= 1f + (hsh - 0.5f) * 2f * pal.jitter;

            return math.saturate(c);
        }
    }
}
