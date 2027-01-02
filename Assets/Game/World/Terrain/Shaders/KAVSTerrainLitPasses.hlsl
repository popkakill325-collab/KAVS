#ifndef UNIVERSAL_TERRAIN_LIT_PASSES_INCLUDED
#define UNIVERSAL_TERRAIN_LIT_PASSES_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferOutput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitFeatures.hlsl"

#if FEATURES_NORMALMAP && !defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
#define REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR 1
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 texcoord : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 uvMainAndLM              : TEXCOORD0; // xy: control, zw: lightmap
    #ifndef TERRAIN_SPLAT_BASEPASS
        float4 uvSplat01                : TEXCOORD1; // xy: splat0, zw: splat1
        float4 uvSplat23                : TEXCOORD2; // xy: splat2, zw: splat3
    #endif

    #if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
        half4 normal                    : TEXCOORD3;    // xyz: normal, w: viewDir.x
        half4 tangent                   : TEXCOORD4;    // xyz: tangent, w: viewDir.y
        half4 bitangent                 : TEXCOORD5;    // xyz: bitangent, w: viewDir.z
    #else
        half3 normal                    : TEXCOORD3;
        half3 vertexSH                  : TEXCOORD4; // SH
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        URP_LIGHT_ACCUM4 fogFactorAndVertexLight   : TEXCOORD6; // x: fogFactor, yzw: vertex light
    #else
        half  fogFactor                 : TEXCOORD6;
    #endif

    float3 positionWS               : TEXCOORD7;

    #if USE_VERTEX_SHADOW_COORD_INTERPOLATOR
        float4 shadowCoord              : TEXCOORD8;
    #endif

#if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    float2 dynamicLightmapUV        : DYNLIGHTMAPUV;
#endif

#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion           : PROBEOCCLUSION;
#endif

    float4 clipPos                  : SV_POSITION;
    UNITY_VERTEX_OUTPUT_STEREO
};

void InitializeInputData(Varyings IN, half3 normalTS, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.preExposureMultiplier = GetPreExposureMultiplier();

    inputData.positionWS = IN.positionWS;
    inputData.positionCS = IN.clipPos;

    inputData.normalWS = IN.normal.xyz;
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
    half3 SH = 0;

    #if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
        if (UseNormalMap())
        {
            viewDirWS = half3(IN.normal.w, IN.tangent.w, IN.bitangent.w);
            half3x3 tangentToWorld = half3x3(-IN.tangent.xyz, IN.bitangent.xyz, IN.normal.xyz);
            inputData.tangentToWorld = tangentToWorld;
            inputData.normalWS = TransformTangentToWorld(normalTS, tangentToWorld);
        }
        else
        {
            // vertexSH interpolator doesn't exist in this path; evaluate the vertex SH portion
            // per pixel so consumers composing with SampleSHPixel get the full result.
            SH = SampleSHVertex(IN.normal.xyz);
        }
    #else
        SH = IN.vertexSH;
        #if defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
            float2 sampleCoords = (IN.uvMainAndLM.xy / _TerrainHeightmapRecipSize.zw + 0.5f) * _TerrainHeightmapRecipSize.xy;
            half3 normalWS = TransformObjectToWorldNormal(normalize(SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, sampleCoords).rgb * 2 - 1));
            half3 tangentWS = cross(GetObjectToWorldMatrix()._13_23_33, normalWS);
            inputData.normalWS = TransformTangentToWorld(normalTS, half3x3(-tangentWS, cross(normalWS, tangentWS), normalWS));
        #endif
    #endif

    inputData.normalWS = NormalizeNormalPerPixel(inputData.normalWS, UseNormalMap());
    inputData.viewDirectionWS = viewDirWS;

    #if USE_VERTEX_SHADOW_COORD_INTERPOLATOR
        inputData.shadowCoord = ShadowCoordInterpolatorAvailable() ? IN.shadowCoord : TransformWorldToShadowCoord(inputData.positionWS, IsSurfaceTypeTransparent());
    #else
        inputData.shadowCoord = MainLightShadowsAvailable() ? TransformWorldToShadowCoord(inputData.positionWS, IsSurfaceTypeTransparent()) : float4(0, 0, 0, 0);
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        inputData.vertexLighting = IN.fogFactorAndVertexLight.yzw;
    #endif

    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.clipPos);

    #if defined(DEBUG_DISPLAY)
    #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    inputData.dynamicLightmapUV = IN.dynamicLightmapUV;
    #endif
    inputData.staticLightmapUV = IN.uvMainAndLM.zw;
    inputData.vertexSH = SH;
    #if defined(USE_APV_PROBE_OCCLUSION)
    inputData.probeOcclusion = IN.probeOcclusion;
    #endif
    #endif
}

void InitializeBakedGIData(Varyings IN, inout InputData inputData)
{
    GIParams giParams = (GIParams)0;

    #if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
    // vertexSH interpolator doesn't exist in this path; evaluate the vertex SH portion per pixel
    // instead so the later SampleSHPixel composes to the full result in all SH evaluation modes.
    giParams.vertexSH = UseNormalMap() ? half3(0, 0, 0) : SampleSHVertex(inputData.normalWS);
    #else
    giParams.vertexSH = IN.vertexSH;
    #endif
    #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    giParams.dynamicLightmapUV = IN.dynamicLightmapUV;
    #endif
    #ifdef USE_APV_PROBE_OCCLUSION
    giParams.vertexProbeOcclusion = IN.probeOcclusion;
    #endif

    giParams.staticLightmapUV = IN.uvMainAndLM.zw;
    giParams.positionWS = inputData.positionWS;
    giParams.normalWS = inputData.normalWS;
    giParams.viewDirWS = inputData.viewDirectionWS;
    giParams.positionSS = inputData.positionCS.xy;

    InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);
}

#ifndef TERRAIN_SPLAT_BASEPASS

float3 KAVSTerrainTriWeights(half3 geometricNormalWS)
{
    float3 w = abs(normalize((float3)geometricNormalWS));
    w *= w;
    return w / max(w.x + w.y + w.z, 1e-4);
}

float2 KAVSTerrainRockUVX(float3 p, float s)
{
    return float2(p.z * s, -p.y) * (_Splat2_ST.xy / max(_KAVSTerrainWorldSize, 1.0)) + _Splat2_ST.zw;
}
float2 KAVSTerrainRockUVY(float3 p, float s)
{
    return float2(p.x, -p.z * s) * (_Splat2_ST.xy / max(_KAVSTerrainWorldSize, 1.0)) + _Splat2_ST.zw;
}
float2 KAVSTerrainRockUVZ(float3 p, float s)
{
    return float2(p.x * s, p.y) * (_Splat2_ST.xy / max(_KAVSTerrainWorldSize, 1.0)) + _Splat2_ST.zw;
}

half4 KAVSSampleRockAlbedo(float3 p, half3 n)
{
    float3 w = KAVSTerrainTriWeights(n);
    float3 s = step(0.0, (float3)n) * 2.0 - 1.0;
    half4 result = half4(0.0h, 0.0h, 0.0h, 0.0h);
    if (w.y > 0.985)
        result = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, KAVSTerrainRockUVY(p, s.y));
    else if (w.x > 0.985)
        result = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, KAVSTerrainRockUVX(p, s.x));
    else if (w.z > 0.985)
        result = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, KAVSTerrainRockUVZ(p, s.z));
    else
    {
        half4 x = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, KAVSTerrainRockUVX(p, s.x));
        half4 y = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, KAVSTerrainRockUVY(p, s.y));
        half4 z = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, KAVSTerrainRockUVZ(p, s.z));
        result = x * w.x + y * w.y + z * w.z;
    }
    return result;
}

half4 KAVSSampleRockMask(float3 p, half3 n)
{
    float3 w = KAVSTerrainTriWeights(n);
    float3 s = step(0.0, (float3)n) * 2.0 - 1.0;
    half4 result = half4(0.0h, 0.0h, 0.0h, 0.0h);
    if (w.y > 0.985)
        result = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, KAVSTerrainRockUVY(p, s.y));
    else if (w.x > 0.985)
        result = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, KAVSTerrainRockUVX(p, s.x));
    else if (w.z > 0.985)
        result = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, KAVSTerrainRockUVZ(p, s.z));
    else
    {
        half4 x = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, KAVSTerrainRockUVX(p, s.x));
        half4 y = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, KAVSTerrainRockUVY(p, s.y));
        half4 z = SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, KAVSTerrainRockUVZ(p, s.z));
        result = x * w.x + y * w.y + z * w.z;
    }
    return result;
}

half3 KAVSSampleRockNormalWS(float3 p, half3 n)
{
    float3 w = KAVSTerrainTriWeights(n);
    float3 s = step(0.0, (float3)n) * 2.0 - 1.0;
    half3 result = normalize(n);

    if (w.y > 0.985)
    {
        half3 ny = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, KAVSTerrainRockUVY(p, s.y)), _NormalScale2);
        result = normalize(half3(ny.x, s.y * ny.z, -s.y * ny.y));
    }
    else if (w.x > 0.985)
    {
        half3 nx = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, KAVSTerrainRockUVX(p, s.x)), _NormalScale2);
        result = normalize(half3(s.x * nx.z, -nx.y, s.x * nx.x));
    }
    else if (w.z > 0.985)
    {
        half3 nz = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, KAVSTerrainRockUVZ(p, s.z)), _NormalScale2);
        result = normalize(half3(s.z * nz.x, nz.y, s.z * nz.z));
    }
    else
    {
        half3 nx = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, KAVSTerrainRockUVX(p, s.x)), _NormalScale2);
        half3 ny = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, KAVSTerrainRockUVY(p, s.y)), _NormalScale2);
        half3 nz = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, KAVSTerrainRockUVZ(p, s.z)), _NormalScale2);
        half3 wx = half3(s.x * nx.z, -nx.y, s.x * nx.x);
        half3 wy = half3(ny.x, s.y * ny.z, -s.y * ny.y);
        half3 wz = half3(s.z * nz.x, nz.y, s.z * nz.z);
        result = normalize(wx * w.x + wy * w.y + wz * w.z);
    }

    return result;
}

half3 KAVSGetTerrainGeometricNormal(Varyings IN, half rockWeight)
{
    half3 n = normalize(IN.normal.xyz);
#ifdef ENABLE_TERRAIN_PERPIXEL_NORMAL
    if (rockWeight > 1e-4h)
    {
        float2 uv = (IN.uvMainAndLM.xy / _TerrainHeightmapRecipSize.zw + 0.5f) * _TerrainHeightmapRecipSize.xy;
        n = TransformObjectToWorldNormal(normalize(SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, uv).rgb * 2 - 1));
    }
#endif
    return n;
}

void NormalMapMix(float4 uvSplat01, float4 uvSplat23, inout half4 splatControl, inout half3 mixedNormal)
{
    if (UseNormalMap())
    {
        half3 nrm = half(0.0);
        nrm += splatControl.r * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal0, sampler_Normal0, uvSplat01.xy), _NormalScale0);
        nrm += splatControl.g * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal1, sampler_Normal0, uvSplat01.zw), _NormalScale1);
        nrm += splatControl.a * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal3, sampler_Normal0, uvSplat23.zw), _NormalScale3);

        half nonRockWeight = splatControl.r + splatControl.g + splatControl.a;
        if (nonRockWeight > 1e-4h)
            nrm /= nonRockWeight;
        else
            nrm = half3(0.0h, 0.0h, 1.0h);

        // avoid risk of NaN when normalizing.
        #if !HALF_IS_FLOAT
            nrm.z += half(0.01);
        #else
            nrm.z += 1e-5f;
        #endif

        mixedNormal = normalize(nrm.xyz);
    }
}

void SplatmapMix(float4 uvMainAndLM, float4 uvSplat01, float4 uvSplat23,
    inout half4 splatControl, out half weight, out half4 mixedDiffuse,
    out half4 defaultSmoothness, inout half3 mixedNormal,
    float3 positionWS, half3 geometricNormalWS)
{
    half4 diffAlbedo[4];

    diffAlbedo[0] = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, uvSplat01.xy);
    diffAlbedo[1] = SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, uvSplat01.zw);
    diffAlbedo[2] = splatControl.b > 1e-4h
        ? KAVSSampleRockAlbedo(positionWS, geometricNormalWS)
        : SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, uvSplat23.xy);
    diffAlbedo[3] = SAMPLE_TEXTURE2D(_Splat3, sampler_Splat0, uvSplat23.zw);

    half4 diffuseAlpha = half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a);
    half4 smoothnessConstants = half4(_Smoothness0, _Smoothness1, _Smoothness2, _Smoothness3);
    half4 smoothnessSources = half4(_SmoothnessSource0, _SmoothnessSource1, _SmoothnessSource2, _SmoothnessSource3);

    // Process each layer's smoothness based on its source mode.
    defaultSmoothness.r = (smoothnessSources.r < 0.5) ? diffuseAlpha.r * smoothnessConstants.r : // kConstantMultipliedByDiffuseAlpha
                          (smoothnessSources.r < 1.5) ? diffuseAlpha.r :                         // kDiffuseAlphaChannel
                          smoothnessConstants.r;                                                 // kConstant

    defaultSmoothness.g = (smoothnessSources.g < 0.5) ? diffuseAlpha.g * smoothnessConstants.g :
                          (smoothnessSources.g < 1.5) ? diffuseAlpha.g :
                          smoothnessConstants.g;

    defaultSmoothness.b = (smoothnessSources.b < 0.5) ? diffuseAlpha.b * smoothnessConstants.b :
                          (smoothnessSources.b < 1.5) ? diffuseAlpha.b :
                          smoothnessConstants.b;

    defaultSmoothness.a = (smoothnessSources.a < 0.5) ? diffuseAlpha.a * smoothnessConstants.a :
                          (smoothnessSources.a < 1.5) ? diffuseAlpha.a :
                          smoothnessConstants.a;

#ifndef _TERRAIN_BLEND_HEIGHT // density blending
    if(_NumLayersCount <= 4)
    {
        // 20.0 is the number of steps in inputAlphaMask (Density mask. We decided 20 empirically)
        half4 opacityAsDensity = saturate((half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a) - (1 - splatControl)) * 20.0);
        opacityAsDensity += 0.001h * splatControl;      // if all weights are zero, default to what the blend mask says
        half4 useOpacityAsDensityParam = { _DiffuseRemapScale0.w, _DiffuseRemapScale1.w, _DiffuseRemapScale2.w, _DiffuseRemapScale3.w }; // 1 is off
        splatControl = lerp(opacityAsDensity, splatControl, useOpacityAsDensityParam);
    }
#endif

    // Now that splatControl has changed, we can compute the final weight and normalize
    weight = dot(splatControl, 1.0h);

#ifdef TERRAIN_SPLAT_ADDPASS
    clip(weight <= 0.005h ? -1.0h : 1.0h);
#endif

#ifndef _TERRAIN_BASEMAP_GEN
    // Normalize weights before lighting and restore weights in final modifier functions so that the overal
    // lighting result can be correctly weighted.
    splatControl /= (weight + HALF_MIN);
#endif

    mixedDiffuse = 0.0h;
    mixedDiffuse += diffAlbedo[0] * half4(_DiffuseRemapScale0.rgb * splatControl.rrr, 1.0h);
    mixedDiffuse += diffAlbedo[1] * half4(_DiffuseRemapScale1.rgb * splatControl.ggg, 1.0h);
    mixedDiffuse += diffAlbedo[2] * half4(_DiffuseRemapScale2.rgb * splatControl.bbb, 1.0h);
    mixedDiffuse += diffAlbedo[3] * half4(_DiffuseRemapScale3.rgb * splatControl.aaa, 1.0h);

    NormalMapMix(uvSplat01, uvSplat23, splatControl, mixedNormal);
}

#endif

#ifdef _TERRAIN_BLEND_HEIGHT
void HeightBasedSplatModify(inout half4 splatControl, in half4 masks[4])
{
    // heights are in mask blue channel, we multiply by the splat Control weights to get combined height
    half4 splatHeight = half4(masks[0].b, masks[1].b, masks[2].b, masks[3].b) * splatControl.rgba;
    half maxHeight = max(splatHeight.r, max(splatHeight.g, max(splatHeight.b, splatHeight.a)));

    // Ensure that the transition height is not zero.
    half transition = max(_HeightTransition, 1e-5);

    // This sets the highest splat to "transition", and everything else to a lower value relative to that, clamping to zero
    // Then we clamp this to zero and normalize everything
    half4 weightedHeights = splatHeight + transition - maxHeight.xxxx;
    weightedHeights = max(0, weightedHeights);

    // We need to add an epsilon here for active layers (hence the blendMask again)
    // so that at least a layer shows up if everything's too low.
    weightedHeights = (weightedHeights + 1e-6) * splatControl;

    // Normalize (and clamp to epsilon to keep from dividing by zero)
    half sumHeight = max(dot(weightedHeights, half4(1, 1, 1, 1)), 1e-6);
    splatControl = weightedHeights / sumHeight.xxxx;
}
#endif


void SplatmapFinalColor(inout URP_LIGHT_ACCUM4 color, float4 positionCS)
{
    color.rgb *= color.a;

    #ifndef TERRAIN_GBUFFER // Technically we don't need fogCoord, but it is still passed from the vertex shader.

    #ifdef TERRAIN_SPLAT_ADDPASS
        color.rgb = BlendDistanceFogColor(color.rgb, positionCS, half3(0,0,0));
    #else
        color.rgb = BlendDistanceFog(color.rgb, positionCS);
    #endif

    #endif
}

void SetupTerrainDebugTextureData(inout InputData inputData, float2 uv)
{
    #if defined(DEBUG_DISPLAY)
        #if defined(TERRAIN_SPLAT_ADDPASS)
            if (_DebugMipInfoMode != DEBUGMIPINFOMODE_NONE)
            {
                discard; // Layer 4 & beyond are done additively, doesn't make sense for the mipmap streaming debug views -> stop.
            }
        #endif

        switch (_DebugMipMapTerrainTextureMode)
        {
            case DEBUGMIPMAPMODETERRAINTEXTURE_CONTROL:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Control), _Control);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER0:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat0), _Splat0);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER1:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat1), _Splat1);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER2:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat2), _Splat2);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER3:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat3), _Splat3);
                break;
            default:
                break;
        }

        // TERRAIN_STREAM_INFO: no streamInfo will have been set (no MeshRenderer); set status to "6" to reflect in the debug status that this is a terrain
        // also, set the per-material status to "4" to indicate warnings
        inputData.streamInfo = TERRAIN_STREAM_INFO;
    #endif
}

///////////////////////////////////////////////////////////////////////////////
//                  Vertex and Fragment functions                            //
///////////////////////////////////////////////////////////////////////////////

// Used in Standard Terrain shader
Varyings SplatmapVert(Attributes v)
{
    Varyings o = (Varyings)0;

    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    TerrainInstancing(v.positionOS, v.normalOS, v.texcoord);

    VertexPositionInputs Attributes = GetVertexPositionInputs(v.positionOS.xyz);

    o.uvMainAndLM.xy = v.texcoord;
    o.uvMainAndLM.zw = v.texcoord * unity_LightmapST.xy + unity_LightmapST.zw;

    #ifndef TERRAIN_SPLAT_BASEPASS
        o.uvSplat01.xy = TRANSFORM_TEX(v.texcoord, _Splat0);
        o.uvSplat01.zw = TRANSFORM_TEX(v.texcoord, _Splat1);
        o.uvSplat23.xy = TRANSFORM_TEX(v.texcoord, _Splat2);
        o.uvSplat23.zw = TRANSFORM_TEX(v.texcoord, _Splat3);
    #endif

#if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    o.dynamicLightmapUV = v.texcoord * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
#endif

    #if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(Attributes.positionWS);
        float4 vertexTangent = float4(cross(float3(0, 0, 1), v.normalOS), 1.0);
        VertexNormalInputs normalInput = GetVertexNormalInputs(v.normalOS, vertexTangent);

        o.normal = half4(normalInput.normalWS, viewDirWS.x);
        o.tangent = half4(normalInput.tangentWS, viewDirWS.y);
        o.bitangent = half4(normalInput.bitangentWS, viewDirWS.z);
    #else
        o.normal = TransformObjectToWorldNormal(v.normalOS);
        OUTPUT_SH4(Attributes.positionWS, o.normal.xyz, GetWorldSpaceNormalizeViewDir(Attributes.positionWS), o.vertexSH, o.probeOcclusion);
    #endif

    half fogFactor = 0;

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        o.fogFactorAndVertexLight.x = fogFactor;
        o.fogFactorAndVertexLight.yzw = VertexLighting(Attributes.positionWS, o.normal.xyz);
    #else
        o.fogFactor = fogFactor;
    #endif

    o.positionWS = Attributes.positionWS;
    o.clipPos = Attributes.positionCS;

    #if USE_VERTEX_SHADOW_COORD_INTERPOLATOR
        o.shadowCoord = ShadowCoordInterpolatorAvailable() ? GetShadowCoord(Attributes, IsSurfaceTypeTransparent()) : float4(0, 0, 0, 0);
    #endif

    return o;
}

void ComputeMasks(out half4 masks[4], half4 hasMask,
    float4 uvSplat01, float4 uvSplat23, float3 positionWS, half3 geometricNormalWS, half rockWeight)
{
    masks[0] = 0.5h;
    masks[1] = 0.5h;
    masks[2] = 0.5h;
    masks[3] = 0.5h;

#ifdef _MASKMAP
    masks[0] = lerp(masks[0], SAMPLE_TEXTURE2D(_Mask0, sampler_Mask0, uvSplat01.xy), hasMask.x);
    masks[1] = lerp(masks[1], SAMPLE_TEXTURE2D(_Mask1, sampler_Mask0, uvSplat01.zw), hasMask.y);
    if (hasMask.z > 0.5h && rockWeight > 1e-4h)
        masks[2] = KAVSSampleRockMask(positionWS, geometricNormalWS);
    else
        masks[2] = 0.5h;
    masks[3] = lerp(masks[3], SAMPLE_TEXTURE2D(_Mask3, sampler_Mask0, uvSplat23.zw), hasMask.w);
#endif

    masks[0] *= _MaskMapRemapScale0.rgba;
    masks[0] += _MaskMapRemapOffset0.rgba;
    masks[1] *= _MaskMapRemapScale1.rgba;
    masks[1] += _MaskMapRemapOffset1.rgba;
    masks[2] *= _MaskMapRemapScale2.rgba;
    masks[2] += _MaskMapRemapOffset2.rgba;
    masks[3] *= _MaskMapRemapScale3.rgba;
    masks[3] += _MaskMapRemapOffset3.rgba;
}

// Used in Standard Terrain shader
#ifdef TERRAIN_GBUFFER
GBufferFragOutput SplatmapFragment(Varyings IN)
#else
void SplatmapFragment(
    Varyings IN
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
#endif
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
#ifdef _ALPHATEST_ON
    ClipHoles(IN.uvMainAndLM.xy);
#endif

    half3 normalTS = half3(0.0h, 0.0h, 1.0h);
    half4 splatControl = 0.0h;
#ifdef TERRAIN_SPLAT_BASEPASS
    half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uvMainAndLM.xy).rgb;
    half smoothness = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uvMainAndLM.xy).a;
    half metallic = SAMPLE_TEXTURE2D(_MetallicTex, sampler_MetallicTex, IN.uvMainAndLM.xy).r;
    half alpha = 1;
    half occlusion = 1;
#else

    float2 splatUV = (IN.uvMainAndLM.xy * (_Control_TexelSize.zw - 1.0f) + 0.5f) * _Control_TexelSize.xy;
    splatControl = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);

    half4 hasMask = half4(_LayerHasMask0, _LayerHasMask1, _LayerHasMask2, _LayerHasMask3);
    half4 masks[4];
    half3 terrainGeometricNormalWS = KAVSGetTerrainGeometricNormal(IN, splatControl.b);
    ComputeMasks(masks, hasMask, IN.uvSplat01, IN.uvSplat23,
        IN.positionWS, terrainGeometricNormalWS, splatControl.b);

    half alpha = dot(splatControl, 1.0h);
#ifdef _TERRAIN_BLEND_HEIGHT
    // disable Height Based blend when there are more than 4 layers (multi-pass breaks the normalization)
    if (_NumLayersCount <= 4)
        HeightBasedSplatModify(splatControl, masks);
#endif

    half weight;
    half4 mixedDiffuse;
    half4 defaultSmoothness;
    SplatmapMix(IN.uvMainAndLM, IN.uvSplat01, IN.uvSplat23,
        splatControl, weight, mixedDiffuse, defaultSmoothness, normalTS,
        IN.positionWS, terrainGeometricNormalWS);
    half3 albedo = mixedDiffuse.rgb;

    half4 defaultMetallic = half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3);
    half4 defaultOcclusion = half4(_MaskMapRemapScale0.g, _MaskMapRemapScale1.g, _MaskMapRemapScale2.g, _MaskMapRemapScale3.g) +
                            half4(_MaskMapRemapOffset0.g, _MaskMapRemapOffset1.g, _MaskMapRemapOffset2.g, _MaskMapRemapOffset3.g);

    half4 maskSmoothness = half4(masks[0].a, masks[1].a, masks[2].a, masks[3].a);
    defaultSmoothness = lerp(defaultSmoothness, maskSmoothness, hasMask);
    half smoothness = dot(splatControl, defaultSmoothness);

    half4 maskMetallic = half4(masks[0].r, masks[1].r, masks[2].r, masks[3].r);
    defaultMetallic = lerp(defaultMetallic, maskMetallic, hasMask);
    half metallic = dot(splatControl, defaultMetallic);

    half4 maskOcclusion = half4(masks[0].g, masks[1].g, masks[2].g, masks[3].g);
    defaultOcclusion = lerp(defaultOcclusion, maskOcclusion, hasMask);
    half occlusion = dot(splatControl, defaultOcclusion);
#endif

    InputData inputData;
    InitializeInputData(IN, normalTS, inputData);
#ifndef TERRAIN_SPLAT_BASEPASS
    if (UseNormalMap() && splatControl.b > 1e-4h)
    {
        half3 rockNormalWS = KAVSSampleRockNormalWS(IN.positionWS, terrainGeometricNormalWS);
        inputData.normalWS = normalize(lerp(inputData.normalWS, rockNormalWS, splatControl.b));
    }
#endif
    SetupTerrainDebugTextureData(inputData, IN.uvMainAndLM.xy);

#if defined(_DBUFFER)
    ApplyDecalMetallic(IN.clipPos,
        albedo,
        inputData.normalWS,
        metallic,
        occlusion,
        smoothness);
#endif

    InitializeBakedGIData(IN, inputData);

#ifdef TERRAIN_GBUFFER

    BRDFData brdfData = InitializeBRDFData(albedo, metallic, /* specular */ half3(0.0h, 0.0h, 0.0h), smoothness, alpha, IsSpecularSetup(), UseAlphaPremultiply());

    // Baked lighting.
    URP_LIGHT_ACCUM4 color;
    Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask, ReceiveShadows(), IsSurfaceTypeTransparent());
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);
    color.rgb = GlobalIllumination(brdfData, (BRDFData)0, 0, inputData.bakedGI, occlusion, inputData.positionWS,
                                   inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV,
                                   UseClearCoat() || UseClearCoatMap(), UseEnvironmentReflections());
    color.a = alpha;
    SplatmapFinalColor(color, IN.clipPos);

    // Dynamic lighting: emulate SplatmapFinalColor() by scaling gbuffer material properties. This will not give the same results
    // as forward renderer because we apply blending pre-lighting instead of post-lighting.
    // Blending of smoothness and normals is also not correct but close enough?
    brdfData.albedo.rgb *= alpha;
    brdfData.diffuse.rgb *= alpha;
    brdfData.specular.rgb *= alpha;
    brdfData.reflectivity *= alpha;
    inputData.normalWS = inputData.normalWS * alpha;
    smoothness *= alpha;

    return PackGBuffersBRDFData(brdfData, inputData, smoothness, ClampExposed(inputData.preExposureMultiplier * color.rgb), occlusion, ReceiveShadows(), IsSpecularSetup(), UseSpecularHighlights());
#else

    URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(inputData, albedo, metallic, /* specular */ half3(0.0h, 0.0h, 0.0h), smoothness, occlusion, /* emission */ half3(0, 0, 0), alpha);

    SplatmapFinalColor(color, IN.clipPos);

    outColor = half4(ClampExposed(inputData.preExposureMultiplier * color.rgb), 1.0h);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
#endif
}

// Shadow pass

// Shadow Casting Light geometric parameters. These variables are used when applying the shadow Normal Bias and are set by UnityEngine.Rendering.Universal.ShadowUtils.SetupShadowCasterConstantBuffer in com.unity.render-pipelines.universal/Runtime/ShadowUtils.cs
// For Directional lights, _LightDirection is used when applying shadow Normal Bias.
// For Spot lights and Point lights, _LightPosition is used to compute the actual light direction because it is different at each shadow caster geometry vertex.
float3 _LightDirection;
float3 _LightPosition;

struct AttributesLean
{
    float4 position     : POSITION;
    float3 normalOS       : NORMAL;
    float2 texcoord     : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VaryingsLean
{
    float4 clipPos      : SV_POSITION;
    float2 texcoord     : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

VaryingsLean ShadowPassVertex(AttributesLean v)
{
    VaryingsLean o = (VaryingsLean)0;
    UNITY_SETUP_INSTANCE_ID(v);
    TerrainInstancing(v.position, v.normalOS, v.texcoord);

    float3 positionWS = TransformObjectToWorld(v.position.xyz);
    float3 normalWS = TransformObjectToWorldNormal(v.normalOS);

#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif

    float4 clipPos = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
#if UNITY_REVERSED_Z
    clipPos.z = min(clipPos.z, UNITY_NEAR_CLIP_VALUE);
#else
    clipPos.z = max(clipPos.z, UNITY_NEAR_CLIP_VALUE);
#endif

    o.clipPos = clipPos;

    o.texcoord = v.texcoord;

    return o;
}

half4 ShadowPassFragment(VaryingsLean IN) : SV_TARGET
{
#ifdef _ALPHATEST_ON
    ClipHoles(IN.texcoord);
#endif
    return 0;
}

// Depth pass

VaryingsLean DepthOnlyVertex(AttributesLean v)
{
    VaryingsLean o = (VaryingsLean)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    TerrainInstancing(v.position, v.normalOS);
    o.clipPos = TransformObjectToHClip(v.position.xyz);
    o.texcoord = v.texcoord;
    return o;
}

half4 DepthOnlyFragment(VaryingsLean IN) : SV_TARGET
{
#ifdef _ALPHATEST_ON
    ClipHoles(IN.texcoord);
#endif
#ifdef SCENESELECTIONPASS
    // We use depth prepass for scene selection in the editor, this code allow to output the outline correctly
    return half4(_ObjectId, _PassValue, 1.0, 1.0);
#endif
    return IN.clipPos.z;
}

#endif
