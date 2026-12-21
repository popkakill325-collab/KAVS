using System;
using Unity.Mathematics;
using UnityEngine;

namespace KAVS.World
{
    /// <summary>Идентификаторы материалов в UV0.x вершин процедурных объектов окружения.</summary>
    public static class MatId
    {
        public const float Rock = 2f, Bark = 5f, Birch = 6f, Leaves = 7f, Needles = 8f;
    }

    [Serializable]
    public class TerrainPalette
    {
        [Header("Слои земли (сверху вниз: дёрн → грунт → камень)")]
        public Color seabed = new Color(0.36f, 0.48f, 0.50f);
        public Color sand = new Color(0.93f, 0.85f, 0.60f);
        [Tooltip("Сухой грунт на склонах")]
        public Color dirt = new Color(0.46f, 0.34f, 0.22f);
        [Tooltip("Влажный грунт в низинах")]
        public Color lowlandSoil = new Color(0.36f, 0.30f, 0.23f);
        [Tooltip("Дёрн в сухих местах")]
        public Color grassDry = new Color(0.70f, 0.74f, 0.36f);
        [Tooltip("Дёрн во влажных местах")]
        public Color grass = new Color(0.45f, 0.74f, 0.30f);
        public Color forest = new Color(0.20f, 0.50f, 0.25f);
        public Color rock = new Color(0.50f, 0.48f, 0.46f);
        public Color snow = new Color(0.96f, 0.98f, 1.00f);

        [Header("Деревья")]
        public Color trunk = new Color(0.40f, 0.27f, 0.16f);
        public Color birch = new Color(0.90f, 0.89f, 0.84f);
        public Color leaves = new Color(0.36f, 0.64f, 0.20f);
        public Color birchLeaves = new Color(0.58f, 0.76f, 0.26f);
        public Color acacia = new Color(0.55f, 0.62f, 0.22f);
        public Color pine = new Color(0.14f, 0.40f, 0.27f);

        [Header("Высоты (метры)")]
        [Tooltip("Средний уровень открытого моря. Спокойные озёра и пруды задают свою высоту отдельно через KAVSCalmWaterBody.")]
        public float waterLevel = 0f;
        public float sandWidth = 1.5f;
        public float forestFrom = 4f, forestTo = 16f;
        public float rockFrom = 62f;
        public float snowFrom = 88f;
        [Tooltip("Склон, на котором начинается голый камень (грунт появляется раньше)")]
        [Range(0.1f, 0.7f)] public float rockSlope = 0.26f;

        static float3 C(Color c)
        {
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) c = c.linear;
            return new float3(c.r, c.g, c.b);
        }

        public PaletteParams ToParams() => new PaletteParams
        {
            seabed = C(seabed), sand = C(sand), dirt = C(dirt), lowlandSoil = C(lowlandSoil),
            grassDry = C(grassDry), grass = C(grass),
            forest = C(forest), rock = C(rock), snow = C(snow),
            trunk = C(trunk), birch = C(birch), leaves = C(leaves), birchLeaves = C(birchLeaves),
            acacia = C(acacia), pine = C(pine),
            waterLevel = waterLevel, sandWidth = sandWidth, forestFrom = forestFrom, forestTo = forestTo,
            rockFrom = rockFrom, snowFrom = snowFrom, rockSlope = rockSlope
        };
    }

    public struct PaletteParams
    {
        public float3 seabed, sand, dirt, lowlandSoil, grassDry, grass, forest, rock, snow;
        public float3 trunk, birch, leaves, birchLeaves, acacia, pine;
        public float waterLevel, sandWidth, forestFrom, forestTo, rockFrom, snowFrom, rockSlope;
    }

    /// <summary>
    /// Веса слоёв палитры. darkGrass — локальная маска затенённой травы,
    /// остальные коэффициенты отвечают за грунт, берег, дно, камень и снег.
    /// </summary>
    public struct PaletteBlend
    {
        public float darkGrass, dirt, lowlandSoil, beach, under, rock, limestone, snow;
    }

    /// <summary>Палитра Terrain и предпросмотра; отдельные mesh-пропы используют только свои цвета материалов.</summary>
    public static class TerrainColor
    {
        /// <summary>Порядок слоёв Unity Terrain: две травы, известняк, сухой грунт, песок, дно, гранит, снег и влажный низинный грунт.</summary>
        public const int LayerCount = 9;
        public const int LayerGrassDry = 0, LayerGrass = 1, LayerLimestone = 2, LayerDirt = 3,
                         LayerSand = 4, LayerSeabed = 5, LayerGranite = 6, LayerSnow = 7,
                         LayerLowlandSoil = 8;

        public static float3 LayerColor(int layer, in PaletteParams pal)
        {
            switch (layer)
            {
                case LayerGrassDry: return pal.grassDry;
                case LayerGrass: return pal.grass;
                case LayerLimestone: return pal.rock;
                case LayerDirt: return pal.dirt;
                case LayerSand: return pal.sand;
                case LayerSeabed: return pal.seabed;
                case LayerGranite: return pal.rock;
                case LayerLowlandSoil: return pal.lowlandSoil;
                default: return pal.snow;
            }
        }

        public static PaletteBlend Blend(float h, float ny, float moisture, in PaletteParams pal)
        {
            return Blend(h, ny, moisture, 0f, pal);
        }

        public static PaletteBlend Blend(float h, float ny, float moisture, float darkGrass, in PaletteParams pal)
        {
            float slope = 1f - ny;
            PaletteBlend b;
            b.darkGrass = math.saturate(darkGrass);
            b.dirt = math.smoothstep(0.07f, 0.17f, slope);
            // Split existing dirt coverage by moisture and elevation without changing its total weight.
            b.lowlandSoil = math.saturate(
                math.smoothstep(-0.15f, 0.55f, moisture) *
                (1f - math.smoothstep(pal.forestTo, pal.forestTo + 16f, h)));
            b.beach = 1f - math.smoothstep(pal.waterLevel + pal.sandWidth * 0.5f, pal.waterLevel + pal.sandWidth * 1.5f, h);
            b.under = math.saturate((pal.waterLevel - h) / 6f);
            b.rock = math.max(
                math.smoothstep(pal.rockSlope, pal.rockSlope + 0.10f, slope),
                math.smoothstep(pal.rockFrom, pal.rockFrom + 12f, h));
            // Flat/weathered exposures lean limestone; steep and drier faces lean granite.
            b.limestone = math.saturate(
                0.72f * (1f - math.smoothstep(0.14f, 0.42f, slope))
                + 0.28f * math.smoothstep(-0.15f, 0.65f, moisture));
            b.snow = math.smoothstep(pal.snowFrom, pal.snowFrom + 10f, h) * math.smoothstep(0.45f, 0.7f, ny);
            return b;
        }

        /// <summary>
        /// Цвет палитры — цепочка lerp, значит он точно раскладывается в выпуклую комбинацию восьми базовых цветов.
        /// w0 = (яркая трава, тёмная трава, известняк, грунт), w1 = (песок, дно, гранит, снег).
        /// </summary>
        public static void Weights(in PaletteBlend b, out float4 w0, out float4 w1, out float4 w2)
        {
            float darkGrass = math.saturate(b.darkGrass);
            float lowlandSoil = math.saturate(b.lowlandSoil);
            float4 a = new float4(1f - darkGrass, darkGrass, 0f, 0f);
            float4 r = float4.zero;
            float4 c = float4.zero;

            a *= 1f - b.dirt;
            a.w += b.dirt * (1f - lowlandSoil);
            c.x += b.dirt * lowlandSoil;

            float k = 1f - b.beach; a *= k; r *= k; c *= k; r.x += b.beach;
            k = 1f - b.under; a *= k; r *= k; c *= k; r.y += b.under;
            k = 1f - b.rock; a *= k; r *= k; c *= k;
            float limestone = math.saturate(b.limestone);
            a.z += b.rock * limestone;
            r.z += b.rock * (1f - limestone);
            k = 1f - b.snow; a *= k; r *= k; c *= k; r.w += b.snow;

            w0 = a;
            w1 = r;
            w2 = c;
        }

        public static float3 Evaluate(float h, float ny, float moisture, in PaletteParams pal)
        {
            return Evaluate(h, ny, moisture, 0f, pal);
        }

        public static float3 Evaluate(float h, float ny, float moisture, float darkGrass, in PaletteParams pal)
        {
            PaletteBlend b = Blend(h, ny, moisture, darkGrass, pal);
            float3 turf = math.lerp(pal.grassDry, pal.grass, b.darkGrass);

            float3 soil = math.lerp(pal.dirt, pal.lowlandSoil, b.lowlandSoil);
            float3 c = math.lerp(turf, soil, b.dirt);
            c = math.lerp(c, pal.sand, b.beach);
            c = math.lerp(c, pal.seabed, b.under);
            c = math.lerp(c, pal.rock, b.rock);
            c = math.lerp(c, pal.snow, b.snow);

            return math.saturate(c);
        }
    }
}
