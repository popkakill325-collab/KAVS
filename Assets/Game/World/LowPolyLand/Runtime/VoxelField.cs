using System;
using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    [Serializable]
    public class CaveSettings
    {
        public bool enabled = true;
        [Tooltip("Размер больших пещер-залов, метры")]
        [Min(10f)] public float cavernSize = 38f;
        [Tooltip("Больше = больше и шире залы")]
        [Range(0.35f, 0.8f)] public float cavernThreshold = 0.55f;
        [Tooltip("Размер петель туннелей, метры")]
        [Min(10f)] public float tunnelSize = 46f;
        [Tooltip("Радиус туннелей, метры (0 = без туннелей)")]
        [Range(0f, 7f)] public float tunnelRadius = 3.2f;
        [Tooltip("Дно мира: ниже только сплошной камень")]
        public float bedrockY = -90f;

        public CaveParams ToParams(NoiseParams n)
        {
            return new CaveParams
            {
                enabled = enabled ? 1 : 0,
                offset = new float3(n.offset.x * 0.61f, 17.5f, n.offset.y * 0.73f),
                cavernFreq = 1f / Mathf.Max(5f, cavernSize),
                cavernThr = cavernThreshold,
                cavernScale = Mathf.Max(5f, cavernSize) / 1.2f,
                tubeFreq = 1f / Mathf.Max(5f, tunnelSize),
                tubeRadius = tunnelRadius,
                tubeScale = Mathf.Max(5f, tunnelSize) / 1.2f,
                yStretch = 1.35f,
                floorY = bedrockY
            };
        }
    }

    public struct CaveParams
    {
        public int enabled;
        public float3 offset;
        public float cavernFreq, cavernThr, cavernScale;
        public float tubeFreq, tubeRadius, tubeScale;
        public float yStretch, floorY;
    }

    public struct OreParams
    {
        public float3 offset;
        public float ironW, copperThr, silverW1, silverW2, goldThr;

        public static OreParams Make(NoiseParams n, float amount)
        {
            float a = Mathf.Max(0f, amount);
            return new OreParams
            {
                offset = new float3(n.offset.x, n.offset.y, n.offset.x * 0.37f + n.offset.y * 0.11f),
                ironW = 0.016f * a,
                copperThr = 0.62f - 0.07f * (a - 1f),
                silverW1 = 0.025f * a,
                silverW2 = 0.035f * a,
                goldThr = a <= 0.001f ? 2f : 0.72f - 0.05f * (a - 1f)
            };
        }
    }

    /// <summary>Объёмное поле грунта: плотность (&gt;0 = твёрдое), пещеры, слои и руды.</summary>
    public static class VoxelField
    {
        /// <summary>
        /// Плотность в метрах до поверхности. surfH — высота поверхности в этой колонке (с руслами рек).
        /// Залы и туннели вырезаются под землёй и плавно «затухают» у поверхности.
        /// </summary>
        public static float Density(float3 p, float surfH, in NoiseParams n, in CaveParams c)
        {
            float depth = surfH - p.y;
            float d = depth;

            if (c.enabled != 0 && depth > 5f)
            {
                float3 q = new float3(p.x, p.y * c.yStretch, p.z);
                float n1 = noise.snoise(q * c.cavernFreq + c.offset);
                float thr = c.cavernThr - 0.10f * math.smoothstep(20f, 70f, depth);
                float dCavern = (thr - n1) * c.cavernScale;

                float dTube = 100f;
                if (c.tubeRadius > 0.01f)
                {
                    float a = noise.snoise(q * c.tubeFreq + c.offset + 31.7f) * c.tubeScale;
                    float b = noise.snoise(q * c.tubeFreq + c.offset - 53.1f) * c.tubeScale;
                    dTube = math.sqrt(a * a + b * b) - c.tubeRadius;
                }

                float cave = math.min(dCavern, dTube);
                cave = math.lerp(100f, cave, math.smoothstep(5f, 16f, depth));
                d = math.min(d, cave);
            }

            return math.max(d, c.floorY - p.y);
        }

        /// <summary>Какая руда в точке: Iron / Copper / Silver / Gold или −1. Железо — пласты, медь — жилы-конкреции, серебро — тонкие жилы, золото — редкие самородки.</summary>
        public static float OreAt(float3 p, float depth, in OreParams o)
        {
            if (depth < 5f) return -1f;
            float3 off = o.offset;
            if (depth > 26f && noise.snoise(p * 0.16f + off + 11.1f) > o.goldThr) return MatId.Gold;
            if (depth > 14f)
            {
                if (math.abs(noise.snoise(p * 0.03f + off + 23.3f)) < o.silverW1 &&
                    math.abs(noise.snoise(p * 0.03f + off - 37.9f)) < o.silverW2) return MatId.Silver;
            }
            if (noise.snoise(p * 0.10f + off + 5.5f) > o.copperThr) return MatId.Copper;
            if (math.abs(noise.snoise(p * 0.011f + off - 9.9f)) < o.ironW) return MatId.Iron;
            return -1f;
        }

        public static float3 OreColor(float id, in PaletteParams pal)
        {
            if (id == MatId.Iron) return pal.iron;
            if (id == MatId.Copper) return pal.copper;
            if (id == MatId.Silver) return pal.silver;
            return pal.gold;
        }

        /// <summary>
        /// Цвет и материал грани подземного меша. Слои от поверхности вниз: дёрн (по правилам поверхности)
        /// → грунт/песок ~3 м → камень с рудами. Для каждой грани depth считается от исходной поверхности.
        /// </summary>
        public static float3 Shade(float3 w, float3 n, float surfH, float rm, float moist,
                                   in PaletteParams pal, in NoiseParams np, in OreParams ore,
                                   out float mat, out float dark)
        {
            float depth = surfH - w.y;
            dark = math.smoothstep(2f, 14f, depth);
            float hsh = math.frac(math.sin(math.dot(w.xz + w.y * 1.7f, new float2(12.9898f, 78.233f))) * 43758.5453f);
            float jit = 1f + (hsh - 0.5f) * 0.12f;

            if (depth > -0.5f && depth < 0.9f)
                return TerrainColor.Evaluate(surfH, n.y, w.xz, moist, rm, pal, out mat);

            if (depth <= -0.5f)
            {
                mat = MatId.Rock;
                return math.saturate(pal.stone * jit);
            }

            TerrainColor.Evaluate(surfH, 1f, w.xz, moist, rm, pal, out float fMat);
            bool sandy = fMat == MatId.Sand;
            bool rocky = fMat == MatId.Rock || fMat == MatId.Snow;
            float dirtDepth = 3f + 1.8f * noise.snoise(w.xz / 14f + np.offset);

            float3 c;
            if (!rocky && depth < (sandy ? 4.5f : dirtDepth))
            {
                mat = sandy ? MatId.Sand : MatId.Dirt;
                c = sandy ? pal.sand * 0.9f : pal.dirt;
            }
            else
            {
                mat = MatId.Rock;
                c = pal.stone;
                float o = OreAt(w, depth, ore);
                if (o >= 0f)
                {
                    mat = o;
                    c = math.lerp(c, OreColor(o, pal), 0.92f);
                }
            }
            return math.saturate(c * jit);
        }

        /// <summary>Что получает игрок, выкопав точку: 1 грунт, 2 камень, 3 песок, 9–12 руды.</summary>
        public static int MinedMaterial(float3 p, float surfH, float moist, float rm,
                                        in PaletteParams pal, in NoiseParams np, in OreParams ore)
        {
            float depth = surfH - p.y;
            if (depth <= -0.5f) return (int)MatId.Rock;
            TerrainColor.Evaluate(surfH, 1f, p.xz, moist, rm, pal, out float fMat);
            bool sandy = fMat == MatId.Sand;
            bool rocky = fMat == MatId.Rock || fMat == MatId.Snow;
            float dirtDepth = 3f + 1.8f * noise.snoise(p.xz / 14f + np.offset);
            if (depth < 0.9f && !rocky) return sandy ? (int)MatId.Sand : (int)MatId.Dirt;
            if (!rocky && depth < (sandy ? 4.5f : dirtDepth)) return sandy ? (int)MatId.Sand : (int)MatId.Dirt;
            float o = OreAt(p, depth, ore);
            return o >= 0f ? (int)o : (int)MatId.Rock;
        }
    }
}
