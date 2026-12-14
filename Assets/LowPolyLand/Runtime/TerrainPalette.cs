using System;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>Идентификаторы материалов (в UV0.x вершины). По ним шейдер накладывает текстуру.</summary>
    public static class MatId
    {
        public const float Turf = 0f, Dirt = 1f, Rock = 2f, Sand = 3f, Snow = 4f, Bark = 5f, Birch = 6f, Leaves = 7f, Needles = 8f,
                                    Iron = 9f, Copper = 10f, Silver = 11f, Gold = 12f;
    }

    [Serializable]
    public class TerrainPalette
    {
        [Header("Слои земли (сверху вниз: дёрн → грунт → камень)")]
        public Color seabed = new Color(0.36f, 0.48f, 0.50f);
        public Color sand = new Color(0.93f, 0.85f, 0.60f);
        [Tooltip("Грунт на склонах и берегах рек")]
        public Color dirt = new Color(0.46f, 0.34f, 0.22f);
        [Tooltip("Дёрн в сухих местах")]
        public Color grassDry = new Color(0.70f, 0.74f, 0.36f);
        [Tooltip("Дёрн во влажных местах")]
        public Color grass = new Color(0.45f, 0.74f, 0.30f);
        public Color forest = new Color(0.20f, 0.50f, 0.25f);
        public Color rock = new Color(0.50f, 0.48f, 0.46f);
        public Color snow = new Color(0.96f, 0.98f, 1.00f);

        [Header("Под землёй: камень и руды")]
        public Color stone = new Color(0.43f, 0.42f, 0.43f);
        public Color iron = new Color(0.72f, 0.40f, 0.30f);
        public Color copper = new Color(0.86f, 0.50f, 0.24f);
        public Color silver = new Color(0.80f, 0.84f, 0.90f);
        public Color gold = new Color(1.00f, 0.82f, 0.22f);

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
            stone = C(stone), iron = C(iron), copper = C(copper), silver = C(silver), gold = C(gold),
            trunk = C(trunk), birch = C(birch), leaves = C(leaves), birchLeaves = C(birchLeaves),
            acacia = C(acacia), pine = C(pine),
            waterLevel = waterLevel, sandWidth = sandWidth, forestFrom = forestFrom, forestTo = forestTo,
            rockFrom = rockFrom, snowFrom = snowFrom, rockSlope = rockSlope, jitter = colorJitter
        };
    }

    public struct PaletteParams
    {
        public float3 seabed, sand, dirt, grassDry, grass, forest, rock, snow;
        public float3 stone, iron, copper, silver, gold;
        public float3 trunk, birch, leaves, birchLeaves, acacia, pine;
        public float waterLevel, sandWidth, forestFrom, forestTo, rockFrom, snowFrom, rockSlope, jitter;
    }

    /// <summary>Слои рельефа: дёрн → грунт → камень → снег, пляж и дно. Общие для мешей и превью в редакторе.</summary>
    public static class TerrainColor
    {
        public static float3 Evaluate(float h, float ny, float2 cxz, float moisture, float riverMask,
                                      in PaletteParams pal, out float mat)
        {
            float slope = 1f - ny;

            float3 turf = math.lerp(pal.grassDry, pal.grass, math.smoothstep(-0.25f, 0.35f, moisture));
            float forestT = math.smoothstep(pal.forestFrom, pal.forestTo, h)
                          * math.smoothstep(0f, 0.5f, moisture)
                          * (1f - math.smoothstep(pal.rockFrom * 0.75f, pal.rockFrom, h));
            turf = math.lerp(turf, pal.forest, forestT);

            float dirtT = math.max(math.smoothstep(0.07f, 0.17f, slope), math.smoothstep(0.45f, 0.95f, riverMask) * 0.9f);
            float beach = 1f - math.smoothstep(pal.waterLevel + pal.sandWidth * 0.5f, pal.waterLevel + pal.sandWidth * 1.5f, h);
            float under = math.saturate((pal.waterLevel - h) / 6f);
            float rockT = math.max(
                math.smoothstep(pal.rockSlope, pal.rockSlope + 0.10f, slope),
                math.smoothstep(pal.rockFrom, pal.rockFrom + 12f, h));
            float snowT = math.smoothstep(pal.snowFrom, pal.snowFrom + 10f, h) * math.smoothstep(0.45f, 0.7f, ny);

            float3 c = math.lerp(turf, pal.dirt, dirtT);
            c = math.lerp(c, pal.sand, beach);
            c = math.lerp(c, pal.seabed, under);
            c = math.lerp(c, pal.rock, rockT);
            c = math.lerp(c, pal.snow, snowT);

            mat = MatId.Turf;
            if (dirtT > 0.5f) mat = MatId.Dirt;
            if (beach > 0.5f || under > 0.5f) mat = MatId.Sand;
            if (rockT > 0.5f) mat = MatId.Rock;
            if (snowT > 0.5f) mat = MatId.Snow;

            float hsh = math.frac(math.sin(math.dot(cxz, new float2(12.9898f, 78.233f))) * 43758.5453f);
            c *= 1f + (hsh - 0.5f) * 2f * pal.jitter;

            return math.saturate(c);
        }
    }
}
