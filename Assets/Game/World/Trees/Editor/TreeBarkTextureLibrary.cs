using System;
using UnityEditor;
using UnityEngine;

namespace KAVS.World.Trees.Editor
{
    internal sealed class BarkTextureData
    {
        public int size;
        public Color32[][] albedo;
        public Color32[][] surface;
    }

    /// <summary>
    /// Canonical source for all seven authored bark sets. Each build reads these imported Assets,
    /// packs normal.xy + metallic + smoothness into one surface array, and bakes a full-colour albedo array.
    /// The arrays are copied into every new TreeKit generation, so runtime never depends on source PNG reads.
    /// </summary>
    internal static class TreeBarkTextureLibrary
    {
        public const int ArraySize = 1024;
        private const string Root = "Assets/Game/World/Trees/Resources/WatercolorBark";
        private static readonly string[] Species =
            { "Oak", "Birch", "Pine", "Spruce", "Acacia", "Sakura", "Palm" };

        public static BarkTextureData Load()
        {
            var result = new BarkTextureData
            {
                size = ArraySize,
                albedo = new Color32[Species.Length][],
                surface = new Color32[Species.Length][]
            };

            for (int layer = 0; layer < Species.Length; layer++)
            {
                string species = Species[layer];
                string prefix = Root + "/" + species + "/WC_Bark_" + species;
                Texture2D albedo = LoadTexture(prefix + "_Albedo.png", species, "albedo");
                Texture2D normal = LoadTexture(prefix + "_Normal.png", species, "normal");
                Texture2D mask = LoadTexture(prefix + "_MetallicSmoothness.png", species, "metallic/smoothness");

                Color32[] albedoPixels = Resample(albedo, ArraySize);
                Color32[] normalPixels = Resample(normal, ArraySize);
                Color32[] maskPixels = Resample(mask, ArraySize);
                var surfacePixels = new Color32[ArraySize * ArraySize];
                for (int i = 0; i < surfacePixels.Length; i++)
                    // RG = tangent-space normal XY, B = metallic, A = smoothness.
                    surfacePixels[i] = new Color32(normalPixels[i].r, normalPixels[i].g,
                        maskPixels[i].r, maskPixels[i].a);

                result.albedo[layer] = albedoPixels;
                result.surface[layer] = surfacePixels;
            }
            return result;
        }

        public static Texture2DArray BuildAlbedoArray(BarkTextureData data, bool compress, bool mobile) =>
            BuildArray(data, data.albedo, "BarkAlbedo", compress, mobile);

        public static Texture2DArray BuildSurfaceArray(BarkTextureData data, bool compress, bool mobile) =>
            BuildArray(data, data.surface, "BarkSurface", compress, mobile);

        private static Texture2DArray BuildArray(
            BarkTextureData data, Color32[][] layers, string name, bool compress, bool mobile)
        {
            Texture2DArray array = null;
            TextureFormat compressedFormat = mobile ? TextureFormat.ASTC_4x4 : TextureFormat.BC7;
            for (int i = 0; i < layers.Length; i++)
            {
                var one = new Texture2D(data.size, data.size, TextureFormat.RGBA32, true, name != "BarkAlbedo")
                {
                    name = name + "_" + Species[i],
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 4
                };
                one.SetPixels32(layers[i]);
                one.Apply(true, false);
                if (compress)
                    EditorUtility.CompressTexture(one, compressedFormat, TextureCompressionQuality.Normal);

                if (array == null)
                {
                    array = new Texture2DArray(one.width, one.height, layers.Length, one.format,
                        one.mipmapCount > 1, true)
                    {
                        name = name,
                        wrapMode = TextureWrapMode.Repeat,
                        filterMode = FilterMode.Trilinear,
                        anisoLevel = 4
                    };
                }
                else if (array.format != one.format || array.mipmapCount != one.mipmapCount)
                {
                    UnityEngine.Object.DestroyImmediate(one);
                    UnityEngine.Object.DestroyImmediate(array);
                    throw new InvalidOperationException("Bark texture layers did not produce matching GPU formats.");
                }

                for (int mip = 0; mip < one.mipmapCount; mip++)
                    array.SetPixelData(one.GetPixelData<byte>(mip), mip, i);
                UnityEngine.Object.DestroyImmediate(one);
            }

            if (array == null)
                throw new InvalidOperationException("No bark texture layers were loaded.");
            array.Apply(false, false);
            return array;
        }

        private static Texture2D LoadTexture(string path, string species, string map)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                throw new InvalidOperationException("Missing " + map + " texture for " + species + ": " + path);
            if (!texture.isReadable)
                throw new InvalidOperationException("Bark source texture must be readable for Tree Kit baking: " + path);
            return texture;
        }

        // All authored maps are resampled to one fixed POT array size. This accepts source maps
        // with different resolutions while preserving their full tileable UV domain.
        private static Color32[] Resample(Texture2D texture, int size)
        {
            Color32[] source = texture.GetPixels32();
            int sw = texture.width, sh = texture.height;
            if (source == null || source.Length != sw * sh || sw < 1 || sh < 1)
                throw new InvalidOperationException("Invalid readable bark texture: " + texture.name);

            var output = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float sy = (y + 0.5f) * sh / size - 0.5f;
                int y0 = Mathf.Clamp(Mathf.FloorToInt(sy), 0, sh - 1);
                int y1 = Mathf.Min(y0 + 1, sh - 1);
                float fy = Mathf.Clamp01(sy - Mathf.Floor(sy));
                for (int x = 0; x < size; x++)
                {
                    float sx = (x + 0.5f) * sw / size - 0.5f;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(sx), 0, sw - 1);
                    int x1 = Mathf.Min(x0 + 1, sw - 1);
                    float fx = Mathf.Clamp01(sx - Mathf.Floor(sx));
                    Color32 a = source[y0 * sw + x0];
                    Color32 b = source[y0 * sw + x1];
                    Color32 c = source[y1 * sw + x0];
                    Color32 d = source[y1 * sw + x1];
                    output[y * size + x] = new Color32(
                        Mix(a.r, b.r, c.r, d.r, fx, fy),
                        Mix(a.g, b.g, c.g, d.g, fx, fy),
                        Mix(a.b, b.b, c.b, d.b, fx, fy),
                        Mix(a.a, b.a, c.a, d.a, fx, fy));
                }
            }
            return output;
        }

        private static byte Mix(byte a, byte b, byte c, byte d, float x, float y)
        {
            float top = Mathf.Lerp(a, b, x);
            float bottom = Mathf.Lerp(c, d, x);
            return (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(top, bottom, y)), 0, 255);
        }
    }
}