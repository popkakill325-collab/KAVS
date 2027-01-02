using System;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace KAVS.World
{
    /// <summary>
    /// Owns runtime Unity Terrain layers, fallback diffuse textures, packed PBR mask maps
    /// and the project Terrain material instance. Layer order remains defined by TerrainColor.
    /// </summary>
    internal sealed class TerrainMaterialRuntime
    {
        readonly struct TerrainMaskSource
        {
            readonly Material material;
            readonly Texture2D metallicSmoothness;
            readonly Texture2D occlusion;
            readonly Texture2D height;
            readonly float metallic;
            readonly float smoothness;
            readonly float occlusionStrength;

            public TerrainMaskSource(Material source)
            {
                material = source;
                metallicSmoothness = GetTerrainMaterialTexture(source, "_MetallicGlossMap");
                occlusion = GetTerrainMaterialTexture(source, "_OcclusionMap");
                height = GetTerrainMaterialTexture(source, "_ParallaxMap");
                metallic = GetMaterialFloat(source, "_Metallic", 0f);
                smoothness = GetMaterialFloat(source, "_Smoothness", 0f);
                occlusionStrength = GetMaterialFloat(source, "_OcclusionStrength", 1f);
            }

            public bool Matches(Material source)
            {
                return material == source &&
                       metallicSmoothness == GetTerrainMaterialTexture(source, "_MetallicGlossMap") &&
                       occlusion == GetTerrainMaterialTexture(source, "_OcclusionMap") &&
                       height == GetTerrainMaterialTexture(source, "_ParallaxMap") &&
                       Mathf.Approximately(metallic, GetMaterialFloat(source, "_Metallic", 0f)) &&
                       Mathf.Approximately(smoothness, GetMaterialFloat(source, "_Smoothness", 0f)) &&
                       Mathf.Approximately(occlusionStrength, GetMaterialFloat(source, "_OcclusionStrength", 1f));
            }
        }

        const float TerrainTextureTargetTexelsPerMeter = 128f;
        static readonly ProfilerMarker TerrainMaskReadbackMarker = new ProfilerMarker("KAVS.Terrain.MaskReadback");

        TerrainLayer[] runtimeTerrainLayers;
        Texture2D[] runtimeTerrainLayerTextures;
        Texture2D[] runtimeTerrainMaskMaps;
        TerrainMaskSource[] runtimeTerrainMaskSources;
        Material runtimeTerrainMaskPackMaterial;
        Material runtimeUnityTerrainMaterial;
        UnityEngine.Object logContext;

        internal TerrainLayer[] Layers => runtimeTerrainLayers;
        internal Material TerrainMaterial => runtimeUnityTerrainMaterial;
        internal bool IsReady => runtimeTerrainLayers != null;

        internal Texture GetGrassLayerTexture(int layer) => runtimeTerrainLayers?[layer]?.diffuseTexture;

        internal void Setup(
            Material[] terrainMaterials,
            Shader terrainMaskPackShader,
            Shader terrainLitShader,
            float chunkSize,
            PaletteParams paletteParams,
            UnityEngine.Object logContext)
        {
            if (terrainMaterials == null || terrainMaterials.Length != TerrainColor.LayerCount)
                throw new ArgumentException("Terrain material input must match TerrainColor.LayerCount.", nameof(terrainMaterials));

            this.logContext = logContext;

            // Exactly TerrainColor.LayerCount runtime layers, in the canonical TerrainColor order.
            if (runtimeTerrainLayers == null ||
                runtimeTerrainLayers.Length != TerrainColor.LayerCount ||
                runtimeTerrainLayerTextures == null ||
                runtimeTerrainLayerTextures.Length != TerrainColor.LayerCount)
            {
                DisposeLayerResources();
                runtimeTerrainLayers = new TerrainLayer[TerrainColor.LayerCount];
                runtimeTerrainLayerTextures = new Texture2D[TerrainColor.LayerCount];
            }

            Texture2D[] terrainAlbedos = new Texture2D[TerrainColor.LayerCount];
            for (int i = 0; i < TerrainColor.LayerCount; i++)
                terrainAlbedos[i] = GetTerrainMaterialTexture(terrainMaterials[i], "_BaseMap");

            // Reuse packed masks while their source materials, textures and scalar map controls
            // stay unchanged. Inspector edits followed by Rebuild must not keep stale GPU readbacks.
            bool rebuildMaskMaps = runtimeTerrainMaskMaps == null ||
                                   runtimeTerrainMaskMaps.Length != TerrainColor.LayerCount ||
                                   runtimeTerrainMaskSources == null ||
                                   runtimeTerrainMaskSources.Length != TerrainColor.LayerCount;
            if (!rebuildMaskMaps)
            {
                for (int i = 0; i < TerrainColor.LayerCount; i++)
                {
                    if (runtimeTerrainMaskSources[i].Matches(terrainMaterials[i]))
                        continue;
                    rebuildMaskMaps = true;
                    break;
                }
            }

            if (rebuildMaskMaps)
            {
                DestroyTerrainMaskMaps();
                runtimeTerrainMaskMaps = new Texture2D[TerrainColor.LayerCount];
                runtimeTerrainMaskSources = new TerrainMaskSource[TerrainColor.LayerCount];
                for (int i = 0; i < TerrainColor.LayerCount; i++)
                {
                    runtimeTerrainMaskSources[i] = new TerrainMaskSource(terrainMaterials[i]);
                    runtimeTerrainMaskMaps[i] = CreateTerrainMaskMap(terrainMaterials[i], i, terrainMaskPackShader);
                }
            }

            for (int i = 0; i < TerrainColor.LayerCount; i++)
            {
                Texture2D albedo = terrainAlbedos[i];
                if (albedo == null)
                {
                    if (runtimeTerrainLayerTextures[i] == null)
                    {
                        runtimeTerrainLayerTextures[i] = new Texture2D(1, 1, TextureFormat.RGBA32, false, true)
                        {
                            name = "KAVS Terrain Layer " + i,
                            wrapMode = TextureWrapMode.Repeat,
                            filterMode = FilterMode.Bilinear
                        };
                    }

                    float3 lc = TerrainColor.LayerColor(i, paletteParams);
                    runtimeTerrainLayerTextures[i].SetPixel(0, 0, new Color(lc.x, lc.y, lc.z, 1f));
                    runtimeTerrainLayerTextures[i].Apply(false, false);
                }

                if (runtimeTerrainLayers[i] == null)
                    runtimeTerrainLayers[i] = new TerrainLayer { name = "KAVS Terrain Layer " + i };

                Material sourceMaterial = terrainMaterials[i];
                TerrainLayer layer = runtimeTerrainLayers[i];
                layer.diffuseTexture = albedo != null ? albedo : runtimeTerrainLayerTextures[i];
                layer.normalMapTexture = GetTerrainMaterialTexture(sourceMaterial, "_BumpMap");
                layer.maskMapTexture = runtimeTerrainMaskMaps != null ? runtimeTerrainMaskMaps[i] : null;
                layer.maskMapRemapMin = Vector4.zero;
                layer.maskMapRemapMax = Vector4.one;

                if (albedo != null)
                {
                    Vector2 baseMapScale = GetMaterialTextureScale(sourceMaterial, "_BaseMap");
                    layer.tileSize = new Vector2(
                        GetAlignedTerrainTileSize(chunkSize, baseMapScale.x, albedo.width),
                        GetAlignedTerrainTileSize(chunkSize, baseMapScale.y, albedo.width));
                    layer.tileOffset = GetMaterialTextureOffset(sourceMaterial, "_BaseMap");
                }
                else
                {
                    layer.tileSize = new Vector2(chunkSize, chunkSize);
                    layer.tileOffset = Vector2.zero;
                }

                layer.normalScale = Mathf.Max(0f, GetMaterialFloat(sourceMaterial, "_BumpScale", 1f));
                layer.metallic = Mathf.Clamp01(GetMaterialFloat(sourceMaterial, "_Metallic", 0f));
                layer.smoothness = Mathf.Clamp01(GetMaterialFloat(sourceMaterial, "_Smoothness", 0f));
                // Mask Map alpha is the URP Terrain Lit smoothness source. If mask packing
                // fails, use the material's scalar smoothness instead of diffuse alpha.
                layer.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
            }

            Shader terrainShader = terrainLitShader != null
                ? terrainLitShader
                : Shader.Find("KAVS/Terrain Lit Triplanar");
            if (terrainShader == null)
            {
                Debug.LogError("[KAVS Terrain] Triplanar Terrain Lit shader is missing. Falling back to URP Terrain Lit.", logContext);
                terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            }

            if (terrainShader != null &&
                (runtimeUnityTerrainMaterial == null || runtimeUnityTerrainMaterial.shader != terrainShader))
            {
                DestroyRuntimeObject(runtimeUnityTerrainMaterial);
                runtimeUnityTerrainMaterial = new Material(terrainShader) { name = "KAVS Unity Terrain" };
            }
            if (runtimeUnityTerrainMaterial != null &&
                runtimeUnityTerrainMaterial.HasProperty("_KAVSTerrainWorldSize"))
                runtimeUnityTerrainMaterial.SetFloat("_KAVSTerrainWorldSize", chunkSize);
        }

        Texture2D CreateTerrainMaskMap(Material sourceMaterial, int layerIndex, Shader terrainMaskPackShader)
        {
            if (sourceMaterial == null)
                return null;

            Texture2D metallicSmoothness = GetTerrainMaterialTexture(sourceMaterial, "_MetallicGlossMap");
            Texture2D occlusion = GetTerrainMaterialTexture(sourceMaterial, "_OcclusionMap");
            Texture2D height = GetTerrainMaterialTexture(sourceMaterial, "_ParallaxMap");
            if (metallicSmoothness == null && occlusion == null && height == null)
                return null;

            Shader packShader = terrainMaskPackShader != null
                ? terrainMaskPackShader
                : Shader.Find("Hidden/KAVS/TerrainMaskPack");
            if (packShader == null)
            {
                Debug.LogWarning("[KAVS Terrain] Terrain Mask Pack shader is unavailable; this layer will use its matte fallback.", logContext);
                return null;
            }

            if (runtimeTerrainMaskPackMaterial == null || runtimeTerrainMaskPackMaterial.shader != packShader)
            {
                DestroyRuntimeObject(runtimeTerrainMaskPackMaterial);
                runtimeTerrainMaskPackMaterial = new Material(packShader)
                {
                    name = "KAVS Terrain Mask Packer",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            int sourceWidth = 1;
            int sourceHeight = 1;
            IncludeTextureSize(metallicSmoothness, ref sourceWidth, ref sourceHeight);
            IncludeTextureSize(occlusion, ref sourceWidth, ref sourceHeight);
            IncludeTextureSize(height, ref sourceWidth, ref sourceHeight);

            // Keep packed-mask memory bounded to 1024² per layer on PC.
            const int targetMaxDimension = 1024;
            int maxDimension = SystemInfo.maxTextureSize > 0
                ? Mathf.Min(targetMaxDimension, SystemInfo.maxTextureSize)
                : targetMaxDimension;
            float resolutionScale = Mathf.Min(1f, maxDimension / (float)Mathf.Max(sourceWidth, sourceHeight));
            int width = Mathf.Max(1, Mathf.RoundToInt(sourceWidth * resolutionScale));
            int heightPixels = Mathf.Max(1, Mathf.RoundToInt(sourceHeight * resolutionScale));

            RenderTexture renderTexture = null;
            Texture2D maskMap = null;
            RenderTexture previousActive = RenderTexture.active;
            bool previousSrgbWrite = GL.sRGBWrite;

            try
            {
                RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)
                    ? RenderTextureFormat.ARGB32
                    : RenderTextureFormat.Default;
                renderTexture = RenderTexture.GetTemporary(
                    width, heightPixels, 0, format, RenderTextureReadWrite.Linear, 1);
                renderTexture.name = "KAVS Terrain Mask RT " + layerIndex;
                renderTexture.filterMode = FilterMode.Bilinear;
                renderTexture.wrapMode = TextureWrapMode.Repeat;

                Material packer = runtimeTerrainMaskPackMaterial;
                packer.SetTexture("_MetallicSmoothnessTex", metallicSmoothness != null ? metallicSmoothness : Texture2D.blackTexture);
                packer.SetTexture("_OcclusionTex", occlusion != null ? occlusion : Texture2D.whiteTexture);
                packer.SetTexture("_HeightTex", height != null ? height : Texture2D.blackTexture);
                packer.SetFloat("_HasMetallicSmoothness", metallicSmoothness != null ? 1f : 0f);
                packer.SetFloat("_HasOcclusion", occlusion != null ? 1f : 0f);
                packer.SetFloat("_HasHeight", height != null ? 1f : 0f);
                packer.SetFloat("_Metallic", sourceMaterial.HasProperty("_Metallic")
                    ? Mathf.Clamp01(sourceMaterial.GetFloat("_Metallic"))
                    : 0f);
                packer.SetFloat("_Smoothness", sourceMaterial.HasProperty("_Smoothness")
                    ? Mathf.Clamp01(sourceMaterial.GetFloat("_Smoothness"))
                    : 0f);
                packer.SetFloat("_OcclusionStrength", sourceMaterial.HasProperty("_OcclusionStrength")
                    ? Mathf.Clamp01(sourceMaterial.GetFloat("_OcclusionStrength"))
                    : 1f);

                // Source textures are imported as linear data; write a linear RGBA mask.
                GL.sRGBWrite = false;
                Graphics.Blit(Texture2D.blackTexture, renderTexture, packer);
                RenderTexture.active = renderTexture;

                maskMap = new Texture2D(width, heightPixels, TextureFormat.RGBA32, true, true)
                {
                    name = "KAVS Terrain Mask " + layerIndex,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 4,
                    hideFlags = HideFlags.HideAndDontSave
                };
                using (TerrainMaskReadbackMarker.Auto())
                {
                    maskMap.ReadPixels(new Rect(0, 0, width, heightPixels), 0, 0, false);
                    maskMap.Apply(true, true);
                }
                return maskMap;
            }
            catch (Exception exception)
            {
                DestroyRuntimeObject(maskMap);
                Debug.LogWarning($"[KAVS Terrain] Could not build Mask Map for layer {layerIndex} ({sourceMaterial.name}); keeping matte fallback. {exception.Message}", logContext);
                return null;
            }
            finally
            {
                GL.sRGBWrite = previousSrgbWrite;
                RenderTexture.active = previousActive;
                if (renderTexture != null)
                    RenderTexture.ReleaseTemporary(renderTexture);
            }
        }

        static void IncludeTextureSize(Texture2D texture, ref int width, ref int height)
        {
            if (texture == null)
                return;

            width = Mathf.Max(width, texture.width);
            height = Mathf.Max(height, texture.height);
        }

        static Texture2D GetTerrainMaterialTexture(Material material, string propertyName)
        {
            return material != null && material.HasProperty(propertyName)
                ? material.GetTexture(propertyName) as Texture2D
                : null;
        }

        static Vector2 GetMaterialTextureScale(Material material, string propertyName)
        {
            return material != null && material.HasProperty(propertyName)
                ? material.GetTextureScale(propertyName)
                : Vector2.one;
        }

        static Vector2 GetMaterialTextureOffset(Material material, string propertyName)
        {
            return material != null && material.HasProperty(propertyName)
                ? material.GetTextureOffset(propertyName)
                : Vector2.zero;
        }

        static float GetMaterialFloat(Material material, string propertyName, float fallback)
        {
            return material != null && material.HasProperty(propertyName)
                ? material.GetFloat(propertyName)
                : fallback;
        }

        internal static float GetAlignedTerrainTileSize(float chunkWorldSize, float materialScale, int textureResolution)
        {
            float safeScale = Mathf.Abs(materialScale);
            if (safeScale < 0.001f)
                safeScale = 1f;

            float safeResolution = Mathf.Max(1, textureResolution);
            float desiredTileSize = safeResolution / TerrainTextureTargetTexelsPerMeter / safeScale;
            int repeatsPerChunk = Mathf.Max(1, Mathf.RoundToInt(chunkWorldSize / desiredTileSize));
            return chunkWorldSize / repeatsPerChunk;
        }

        void DestroyTerrainMaskMaps()
        {
            if (runtimeTerrainMaskMaps != null)
                for (int i = 0; i < runtimeTerrainMaskMaps.Length; i++)
                    DestroyRuntimeObject(runtimeTerrainMaskMaps[i]);

            runtimeTerrainMaskMaps = null;
            runtimeTerrainMaskSources = null;
        }

        void DisposeLayerResources()
        {
            if (runtimeTerrainLayers != null)
                for (int i = 0; i < runtimeTerrainLayers.Length; i++)
                    DestroyRuntimeObject(runtimeTerrainLayers[i]);
            if (runtimeTerrainLayerTextures != null)
                for (int i = 0; i < runtimeTerrainLayerTextures.Length; i++)
                    DestroyRuntimeObject(runtimeTerrainLayerTextures[i]);

            DestroyTerrainMaskMaps();
            DestroyRuntimeObject(runtimeTerrainMaskPackMaterial);
            runtimeTerrainLayers = null;
            runtimeTerrainLayerTextures = null;
            runtimeTerrainMaskPackMaterial = null;
        }

        internal void Dispose()
        {
            // Preserve the previous teardown order: release the active Terrain material
            // before the TerrainLayer and mask resources it references.
            DestroyRuntimeObject(runtimeUnityTerrainMaterial);
            runtimeUnityTerrainMaterial = null;
            DisposeLayerResources();
            logContext = null;
        }

        static void DestroyRuntimeObject(UnityEngine.Object instance)
        {
            if (instance == null)
                return;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(instance);
            else
                UnityEngine.Object.DestroyImmediate(instance);
        }
    }
}
