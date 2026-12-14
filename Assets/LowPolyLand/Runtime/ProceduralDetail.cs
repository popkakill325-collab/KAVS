using Unity.Mathematics;
using UnityEngine;

namespace LowPolyLand
{
    /// <summary>
    /// Бесшовная процедурная текстура (RGB = мелкий шум, средний шум, трещины). Шейдер строит из неё
    /// траву, грунт, пласты камня, кору, листву и хвою, накладывая её по мировым координатам.
    /// Свою текстуру можно назначить в поле Detail Texture генератора.
    /// </summary>
    public static class ProceduralDetail
    {
        static float P(float2 uv, float freq) => noise.pnoise(uv * freq, new float2(freq));

        public static Texture2D Create(int size = 128)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "LowPoly Detail",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.HideAndDontSave
            };

            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float2 uv = new float2(x, y) / size;

                    float r = math.saturate(0.5f + 1.5f * (P(uv, 16f) * 0.6f + P(uv, 32f) * 0.4f));
                    float g = math.saturate(0.5f + 1.5f * (P(uv, 6f) * 0.65f + P(uv, 12f) * 0.35f));
                    float ridge = 1f - math.abs(P(uv, 7f));
                    float ridge2 = 1f - math.abs(P(uv + 0.31f, 14f));
                    float b = math.saturate(ridge * ridge * 0.75f + ridge2 * ridge2 * 0.35f);

                    px[y * size + x] = new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }
    }
}
