#ifndef HAW_INPUT_INCLUDED
#define HAW_INPUT_INCLUDED

// Water material properties. Only HAW_Input.hlsl and HAW_WaterForward.hlsl read these;
// every other include takes its inputs as parameters so add-on shaders can reuse it.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    half4 _ShallowColor;
    half4 _DeepColor;
    half4 _HorizonColor;
    float _DepthDistance;
    half _HorizonPower;
    float _EdgeFade;

    float _NormalStrength;
    float _NormalTiling;
    float _NormalSpeed;

    half4 _SpecularColor;
    half _Smoothness;

    float4 _WaveA;
    float4 _WaveB;
    float4 _WaveC;
    float4 _WaveD;
    float _WaveCount;
    float _WaveSpeed;
    float _WaveFadeStart;
    float _WaveFadeEnd;
    float _WaveDampingDepth;
    float4 _WavePhase;      // per-wave phase (radians), set by WaterTuning
    float4 _ScrollPhase;    // normal, foam, shore band and caustics scroll offsets, set by WaterTuning

    half4 _FoamColor;
    float _IntersectionFoamWidth;
    float _IntersectionFoamSoftness;
    float _SurfaceFoamAmount;
    float _SurfaceFoamCrest;
    float _FoamTiling;
    float _FoamSpeed;
    float _ShoreWaveCount;
    float _ShoreWaveSpeed;
    float _ShoreWaveWidth;
    float _ShoreWaveRange;

    float _RefractionStrength;
    float _CausticsStrength;
    float _CausticsTiling;
    float _CausticsSpeed;
    float _CausticsDepth;
    half _ReflectionStrength;

    float _AliveEnabled;
    float4 _KavsWind;       // xy = wind direction on XZ (also read by the CPU wave mirror)
    float _KavsDrift;
    float _KavsGust;
    float _KavsChop;
    float _KavsNormalBoost;
    float _KavsFoamTone;
    float _RippleDrift;
    half4 _SubsurfaceColor;
    float _GlitterStrength;
    float _GlitterScale;

    float _QualityTier;
CBUFFER_END

// Generated ocean mesh (WaterSurface Mesh Source = Generated): per-renderer, set through a MaterialPropertyBlock and 0 on
// every other water. Outside UnityPerMaterial, so they don't take Asset water out of the SRP Batcher.
//   _HAW_OceanGenerated  1 for a generated mesh (read it with UNITY_BRANCH)
//   _HAW_OceanLod        (fine spacing, max snap offset, ring count, 0), object units
//   _HAW_OceanRings0/1   the layout's half-sizes [0..7], object units
//   _HAW_OceanLodCenter  world position the rings fade waves from: the followed camera (play mode) or the ocean's centre
float _HAW_OceanGenerated;
float4 _HAW_OceanLod;
float4 _HAW_OceanRings0;
float4 _HAW_OceanRings1;
float4 _HAW_OceanLodCenter;

TEXTURE2D(_NormalMap);
SAMPLER(sampler_NormalMap);
TEXTURE2D(_FoamTexture);
SAMPLER(sampler_FoamTexture);
TEXTURE2D(_CausticsTexture);
SAMPLER(sampler_CausticsTexture);

#endif


