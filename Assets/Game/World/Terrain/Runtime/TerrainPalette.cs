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
        [Header("Пять поверхностей Terrain")]
        public Color grass = new Color(0.45f, 0.74f, 0.30f);
        public Color soil = new Color(0.42f, 0.33f, 0.24f);
        public Color rock = new Color(0.50f, 0.48f, 0.46f);
        public Color sand = new Color(0.93f, 0.85f, 0.60f);
        public Color snow = new Color(0.96f, 0.98f, 1.00f);
        public Color forest = new Color(0.20f, 0.50f, 0.25f);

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
        [Min(0.1f)] public float sandWidth = 1.5f;
        public float forestFrom = 4f, forestTo = 16f;
        public float rockFrom = 62f;
        public float snowFrom = 88f;
        [Tooltip("Склон, на котором начинается голый камень (грунт появляется раньше)")]
        [Range(0.1f, 0.7f)] public float rockSlope = 0.26f;

        static float FiniteOr(float value, float fallback)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) ? value : fallback;
        }

        static float3 C(Color c)
        {
            c.r = FiniteOr(c.r, 0f);
            c.g = FiniteOr(c.g, 0f);
            c.b = FiniteOr(c.b, 0f);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) c = c.linear;
            return new float3(c.r, c.g, c.b);
        }

        public PaletteParams ToParams()
        {
            float safeWaterLevel = FiniteOr(waterLevel, 0f);
            float safeSandWidth = Mathf.Max(0.1f, FiniteOr(sandWidth, 1.5f));
            float safeForestFrom = FiniteOr(forestFrom, 4f);
            float safeForestTo = Mathf.Max(
                FiniteOr(forestTo, 16f),
                Mathf.Max(safeForestFrom + 0.1f, safeWaterLevel + safeSandWidth * 0.25f + 0.1f));
            float safeRockFrom = FiniteOr(rockFrom, 62f);

            return new PaletteParams
            {
                grass = C(grass), soil = C(soil), rock = C(rock), sand = C(sand), snow = C(snow),
                forest = C(forest),
                trunk = C(trunk), birch = C(birch), leaves = C(leaves), birchLeaves = C(birchLeaves),
                acacia = C(acacia), pine = C(pine),
                waterLevel = safeWaterLevel, sandWidth = safeSandWidth,
                forestFrom = safeForestFrom, forestTo = safeForestTo,
                rockFrom = safeRockFrom,
                snowFrom = Mathf.Max(FiniteOr(snowFrom, 88f), safeRockFrom),
                rockSlope = Mathf.Clamp(FiniteOr(rockSlope, 0.26f), 0.1f, 0.7f)
            };
        }
    }

    public struct PaletteParams
    {
        public float3 grass, soil, rock, sand, snow, forest;
        public float3 trunk, birch, leaves, birchLeaves, acacia, pine;
        public float waterLevel, sandWidth, forestFrom, forestTo, rockFrom, snowFrom, rockSlope;
    }

    /// <summary>Переходы между пятью Terrain-слоями.</summary>
    public struct PaletteBlend
    {
        public float soil, sand, rock, snow;
    }

    /// <summary>Палитра Terrain и предпросмотра; отдельные mesh-пропы используют только свои цвета материалов.</summary>
    public static class TerrainColor
    {
        /// <summary>Единственный порядок Unity Terrain: GRAS, SOIL, LIMESTONE, SAND, SNOW.</summary>
        public const int LayerCount = 5;
        public const int LayerGrass = 0, LayerSoil = 1, LayerLimestone = 2, LayerSand = 3, LayerSnow = 4;

        public static float3 LayerColor(int layer, in PaletteParams pal)
        {
            switch (layer)
            {
                case LayerGrass: return pal.grass;
                case LayerSoil: return pal.soil;
                case LayerLimestone: return pal.rock;
                case LayerSand: return pal.sand;
                case LayerSnow: return pal.snow;
                default: return pal.grass;
            }
        }

        public static PaletteBlend Blend(float height, float normalY, float surfaceNoise, in PaletteParams pal)
        {
            float breakup = math.clamp(surfaceNoise, -1f, 1f);
            float slope = 1f - normalY;
            PaletteBlend blend;

            // One SOIL layer replaces both former dry and lowland soil layers.
            float soilShift = breakup * 0.012f;
            blend.soil = math.smoothstep(0.08f + soilShift, 0.30f + soilShift, slope);

            // Coastal sand and submerged seabed now share one Terrain layer.
            float beachShift = breakup * 0.12f;
            float beach = 1f - math.smoothstep(
                pal.waterLevel + pal.sandWidth * 0.5f + beachShift,
                pal.waterLevel + pal.sandWidth * 1.5f + beachShift,
                height);
            float underwater = math.saturate((pal.waterLevel - height) / 6f);
            blend.sand = 1f - (1f - beach) * (1f - underwater);

            // Keep the existing broad limestone altitude band and slope response.
            float rockSlopeShift = breakup * 0.012f;
            float rockHeightShift = breakup * 0.9f;
            float slopeRock = math.smoothstep(
                pal.rockSlope + rockSlopeShift,
                pal.rockSlope + 0.28f + rockSlopeShift,
                slope);
            float altitudeRock = math.smoothstep(
                pal.rockFrom - 6f + rockHeightShift,
                pal.rockFrom + 30f + rockHeightShift,
                height);
            blend.rock = math.max(slopeRock, altitudeRock);

            float snowShift = breakup * 0.9f;
            blend.snow = math.smoothstep(pal.snowFrom + snowShift, pal.snowFrom + 12f + snowShift, height)
                       * math.smoothstep(0.45f, 0.7f, normalY);
            return blend;
        }

        /// <summary>
        /// w0 maps Terrain layers 0..3 (grass, soil, limestone, sand).
        /// w1.x maps layer 4 (snow); w1.yzw are always zero.
        /// </summary>
        public static void Weights(in PaletteBlend blend, out float4 w0, out float4 w1)
        {
            float4 weights = new float4(1f, 0f, 0f, 0f);

            weights.x *= 1f - blend.soil;
            weights.y += blend.soil;

            float remaining = 1f - blend.sand;
            weights *= remaining;
            weights.w += blend.sand;

            remaining = 1f - blend.rock;
            weights *= remaining;
            weights.z += blend.rock;

            remaining = 1f - blend.snow;
            weights *= remaining;

            w0 = weights;
            w1 = new float4(blend.snow, 0f, 0f, 0f);
        }

        public static float3 Evaluate(float height, float normalY, float surfaceNoise, in PaletteParams pal)
        {
            PaletteBlend blend = Blend(height, normalY, surfaceNoise, pal);
            float3 color = math.lerp(pal.grass, pal.soil, blend.soil);
            color = math.lerp(color, pal.sand, blend.sand);
            color = math.lerp(color, pal.rock, blend.rock);
            color = math.lerp(color, pal.snow, blend.snow);
            return math.saturate(color);
        }
    }
}

