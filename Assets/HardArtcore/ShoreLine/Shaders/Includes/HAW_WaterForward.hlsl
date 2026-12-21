#ifndef HAW_WATER_FORWARD_INCLUDED
#define HAW_WATER_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "HAW_Version.hlsl"
#include "HAW_Input.hlsl"
#include "HAW_Depth.hlsl"
#include "HAW_Waves.hlsl"
#include "HAW_Lighting.hlsl"
#include "HAW_Foam.hlsl"
#include "HAW_Refraction.hlsl"
#include "HAW_Caustics.hlsl"
#include "HAW_SurfaceEffects.hlsl"
#include "HAW_Alive.hlsl"

struct Attributes
{
    float4 positionOS : POSITION;
    float2 oceanRing  : TEXCOORD1; // generated ocean meshes: x = ring index
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS    : TEXCOORD1;
    float4 screenPos  : TEXCOORD2;
    half crest        : TEXCOORD3; // 0..1 normalized wave height, for crest foam
    half waveH        : TEXCOORD4; // KAVS ocean: signed wave height, +-1 = about two sigma (0 on other water)
    half pinch        : TEXCOORD5; // KAVS ocean with Choppy Crests: 0..1 where the surface bunches up (whitecap foam)
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings WaterVert(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionOS = input.positionOS.xyz;
#if defined(_HAW_WAVES)
    float4 waves[4] = { _WaveA, _WaveB, _WaveC, _WaveD };
    // Generated ocean mesh: odd vertices morph toward the coarser ring, and each wave fades by its ring's spacing.
    bool generated = _HAW_OceanGenerated > 0.5;
    float4 oceanWeights = 1.0;
    UNITY_BRANCH
    if (generated)
        oceanWeights = HAW_OceanVertex(positionOS, input.oceanRing.x, TransformWorldToObject(_HAW_OceanLodCenter.xyz),
            length(UNITY_MATRIX_M._m00_m10_m20), float4(_WaveA.w, _WaveB.w, _WaveC.w, _WaveD.w),
            _HAW_OceanLod, _HAW_OceanRings0, _HAW_OceanRings1);
#endif
    float3 positionWS = TransformObjectToWorld(positionOS);
    float3 normalWS = float3(0.0, 1.0, 0.0);

#if defined(_HAW_WAVES)
    // Fade waves out with horizontal camera distance (ocean mode: must end inside the fine inner grid).
    float distanceXZ = distance(positionWS.xz, _WorldSpaceCameraPos.xz);
    float fade = 1.0 - saturate((distanceXZ - _WaveFadeStart) / max(_WaveFadeEnd - _WaveFadeStart, 1e-3));
#if defined(_HAW_WAVE_DAMPING)
    // Waves calm down in shallow water, so a shoreline on flat ground doesn't follow the straight wave crests.
    fade *= HAW_ShallowWaterDamping(HAW_VertexWaterDepth(positionWS), _WaveDampingDepth);
#endif
    float3 waveNormal;
#if defined(_KAVS_NOISE_WAVES)
    // The Long clipmap extends to 678 m, while the authored wave fade ends at 400 m.
    // Outside the active wave rings all weights are zero: skip six 3D-noise evaluations per vertex.
    float4 waveWeights = oceanWeights * fade;
    UNITY_BRANCH
    if (any(waveWeights > 1e-4))
    {
        float waveJacobian;
        float3 waveOffset = HAW_NoiseOceanOffset(positionWS,waves,(int)_WaveCount,_WaveSpeed,_Time.y,
            _WavePhase,waveWeights,float4(_KavsWind.xy,_KavsDrift,_KavsGust),_KavsChop,_KavsNormalBoost,
            waveNormal,waveJacobian);
        positionWS += waveOffset;
        normalWS = waveNormal;
        output.pinch = saturate((0.75 - waveJacobian) / 0.45);
        float noiseMaxAmplitude = HAW_NoiseOceanMaxAmplitude(waves,(int)_WaveCount);
        output.crest = saturate(waveOffset.y / max(noiseMaxAmplitude,1e-3));
        output.waveH = clamp(waveOffset.y / max(0.35 * noiseMaxAmplitude,1e-3), -1.0, 1.0);
    }
    else
    {
        output.crest = 0.0h;
        output.waveH = 0.0h;
        output.pinch = 0.0h;
    }
#else
    UNITY_BRANCH
    if (generated)
    {
        float3 waveOffset = HAW_GerstnerOffsetWeighted(positionWS, waves, (int)_WaveCount, _WaveSpeed, _Time.y, _WavePhase, oceanWeights * fade, waveNormal);
        positionWS += waveOffset;
        normalWS = waveNormal;
        output.crest = saturate(waveOffset.y / max(HAW_GerstnerMaxAmplitude(waves, (int)_WaveCount), 1e-3));
    }
    else
    {
        float3 waveOffset = HAW_GerstnerOffset(positionWS, waves, (int)_WaveCount, _WaveSpeed, _Time.y, _WavePhase, waveNormal);
        positionWS += waveOffset * fade;
        normalWS = normalize(lerp(normalWS, waveNormal, fade));
        output.crest = saturate(waveOffset.y * fade / max(HAW_GerstnerMaxAmplitude(waves, (int)_WaveCount), 1e-3));
    }
#endif
#endif

    // Add-on Surface Effects (ripples, wakes): uniform branch, no variants, skipped when no source is active.
    UNITY_BRANCH
    if (_HAW_SurfaceEffectsEnabled > 0.5)
        positionWS.y += HAW_SampleSurfaceEffectsLOD(positionWS).r;

    output.positionWS = positionWS;
    output.normalWS = normalWS;
    output.positionCS = TransformWorldToHClip(positionWS);
    output.screenPos = ComputeScreenPos(output.positionCS);
    return output;
}

// Two scrolling world-space normal map samples, applied on top of the geometric (wave) normal.
// (A one-sample option was measured on the OnePlus 3T: ~1 fps, within noise, so it isn't offered.)
// flowMS (m/s, zero = off): the ripples also travel with the wind, the second copy across it at 0.7x.
half3 HAW_DetailNormal(float3 positionWS, half3 geometricNormalWS, float2 flowMS)
{
    float2 uv = positionWS.xz * _NormalTiling;
    float t = _Time.y * _NormalSpeed + _ScrollPhase.x;
    float2 flow1 = flowMS * (_Time.y * _NormalTiling);
    float2 flow2 = 0.7 * float2(flowMS.x * 0.765 - flowMS.y * 0.644, flowMS.x * 0.644 + flowMS.y * 0.765) * (_Time.y * _NormalTiling);

    // Two crossing, non-axis-aligned flows with slow domain warping break the obvious
    // "texture conveyor belt" look without introducing another texture sample.
    float2 warp = float2(
        sin(dot(uv, float2(0.37, 0.61)) + t * 0.19),
        sin(dot(uv, float2(-0.53, 0.29)) - t * 0.13)) * 0.32;
    half3 n1 = UnpackNormalScale(
        SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv - flow1 + warp + t * float2(0.79, 0.61)),
        _NormalStrength);
    half3 n2 = UnpackNormalScale(
        SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv * 0.77 - flow2 * 0.77 - warp * 0.72 - t * float2(-0.48, 0.88)),
        _NormalStrength);
    half3 normalTS = normalize(half3(n1.xy + n2.xy, n1.z * n2.z));

    // World-space TBN around the geometric normal (the mesh has no tangents).
    half3 tangentWS = normalize(cross(geometricNormalWS, half3(0.0, 0.0, 1.0)));
    half3 bitangentWS = cross(tangentWS, geometricNormalWS);
    return normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + geometricNormalWS * normalTS.z);
}

half4 WaterFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float2 screenUV = input.screenPos.xy / input.screenPos.w;
    float rawDepth = SampleSceneDepth(screenUV);
    float3 sceneWS = HAW_ReconstructWorldPos(screenUV, rawDepth);
    float waterDepth = HAW_IsFarPlane(rawDepth) ? 1e4 : HAW_WaterDepth(input.positionWS, sceneWS);

    // Per-fragment view direction: ring triangles can be a kilometer long.
    half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

    // Cull Off renders both sides. Determine the actual triangle face from the rasterizer:
    // a wave's shading normal can point away from the camera on a visible top-side slope,
    // so dot(normal, viewDir) must not be used to classify the water side.
    half3 geometricNormalWS = normalize(input.normalWS);
    bool viewingUnderside = !IS_FRONT_VFACE(face, true, false);
    if (viewingUnderside)
        geometricNormalWS = -geometricNormalWS;
    bool alive = _AliveEnabled > 0.5;
    float2 windDir = HAW_SafeWind(_KavsWind.xy);
    half3 normalWS = HAW_DetailNormal(input.positionWS, geometricNormalWS, alive ? windDir * _RippleDrift : float2(0.0, 0.0));

    float4 effects = 0.0;
    half effectsNoise = 1.0;
    // Bubble-sized detail on top of the buffer's coarse density: the foam texture at 3x the material tiling, mixed
    // with a rotated sample at another scale so the trail doesn't show the tile repeating. Gradients are taken
    // outside the branch, so the texture can be sampled inside it with mips.
    float2 effectsFoamUV = input.positionWS.xz * _FoamTiling;
    float2 effectsFoamDX = ddx(effectsFoamUV), effectsFoamDY = ddy(effectsFoamUV);
    UNITY_BRANCH
    if (_HAW_SurfaceEffectsEnabled > 0.5)
    {
        effects = HAW_SampleSurfaceEffects(input.positionWS);
        normalWS = normalize(normalWS + half3(effects.g, 0.0, effects.b));
        const float2x2 effectsFoamRot = float2x2(0.8, -0.6, 0.6, 0.8) * 1.37;
        effectsNoise = 0.5 * (
            SAMPLE_TEXTURE2D_GRAD(_FoamTexture, sampler_FoamTexture, effectsFoamUV * 3.0, effectsFoamDX * 3.0, effectsFoamDY * 3.0).r +
            SAMPLE_TEXTURE2D_GRAD(_FoamTexture, sampler_FoamTexture, mul(effectsFoamRot, effectsFoamUV) + 0.31,
                mul(effectsFoamRot, effectsFoamDX), mul(effectsFoamRot, effectsFoamDY)).r);
    }

    half depthT = saturate(waterDepth / max(_DepthDistance, 1e-3));
    half4 baseColor = lerp(_ShallowColor, _DeepColor, depthT);
    // Aerated water: under add-on foam the water turns milky turquoise and opaque, also between the bubbles.
    baseColor = lerp(baseColor, half4(lerp(_ShallowColor.rgb, _FoamColor.rgb, 0.3), 1.0), (half)saturate(effects.a * 1.5) * 0.5);
    UNITY_BRANCH
    if (alive)
    {
        // The body color breathes with the swell: crests turn toward the shallow turquoise, troughs deepen.
        baseColor.rgb = lerp(baseColor.rgb, _DeepColor.rgb, saturate(-input.waveH) * 0.35h);
        baseColor.rgb = lerp(baseColor.rgb, _ShallowColor.rgb, saturate(input.waveH) * 0.3h);
    }
    half fresnel = HAW_Fresnel(normalWS, viewDirWS, _HorizonPower);
    baseColor.rgb = lerp(baseColor.rgb, _HorizonColor.rgb, fresnel * _HorizonColor.a);

#if defined(_HAW_RECEIVE_SHADOWS)
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
#else
    Light mainLight = GetMainLight();
#endif
    half3 color = HAW_StylizedDiffuse(baseColor.rgb, normalWS, mainLight);
    color += HAW_StylizedSpecular(normalWS, viewDirWS, mainLight, _Smoothness, _SpecularColor.rgb);

    // Alive water: crest glow and sun glitter. Surface side only (the underwater pass owns the view from below).
    half steep = 0.0;
    UNITY_BRANCH
    if (alive && !viewingUnderside)
    {
        steep = HAW_Steepness(geometricNormalWS, 1.0h + (half)_KavsNormalBoost, 0.06h, 0.08h);
        half3 lightLit = mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation);
        color += HAW_AliveSubsurface(normalWS, viewDirWS, mainLight.direction, lightLit, saturate(input.waveH),
            _SubsurfaceColor.rgb * _SubsurfaceColor.a);

        // Shallow water transmits more of the sunlit turquoise body and keeps the water from reading as a flat gloss layer.
        // This is a restrained view-dependent lift; the stronger light pattern on the seabed is handled by caustics below.
        half shallowTransmission = 1.0h - smoothstep(0.6h, 7.0h, (half)max(waterDepth, 0.0));
        half sunFacing = saturate(dot(geometricNormalWS, half3(mainLight.direction)) * 0.5h + 0.5h);
        half forwardScatter = pow(saturate(dot(viewDirWS, -half3(mainLight.direction))), 3.0h);
        half transmissionAmount = shallowTransmission * (0.04h + 0.10h * forwardScatter) *
            (0.72h + 0.28h * sunFacing) * _SubsurfaceColor.a;
        color += _SubsurfaceColor.rgb * lightLit * transmissionAmount;

        UNITY_BRANCH
        if (_GlitterStrength > 0.0)
        {
            float3 cameraDelta = input.positionWS - _WorldSpaceCameraPos;
            float viewDistanceSq = dot(cameraDelta, cameraDelta);
            color += _SpecularColor.rgb * lightLit * (HAW_Glitter(input.positionWS, normalWS, viewDirWS, mainLight.direction,
                _Time.y, _GlitterScale, viewDistanceSq, 25.0, 90.0) * _GlitterStrength);
        }
    }

#if defined(_HAW_REFLECTIONS)
    // Environment reflection (reflection probes / skybox), stronger at grazing angles.
    half3 reflectDir = reflect(-viewDirWS, normalWS);
    half3 reflection = GlossyEnvironmentReflection(reflectDir, input.positionWS, 1.0 - _Smoothness, 1.0, screenUV);
    color += reflection * (fresnel * _ReflectionStrength);
#endif

    half alpha = baseColor.a;
    alpha *= _EdgeFade > 0.0 ? saturate(waterDepth / _EdgeFade) : 1.0;

    // Foam: intersection, surface and shore bands combine with max and are lit like the water.
    half foam = 0.0;
#if defined(_HAW_INTERSECTION_FOAM) || defined(_HAW_SURFACE_FOAM) || defined(_HAW_SHORE_WAVES)
    float2 uvWS = input.positionWS.xz;
    float2 foamScroll = (_Time.y * _FoamSpeed + _ScrollPhase.y) * float2(1.0, 0.6);
    half foamNoise = HAW_AnimatedFoamNoise(uvWS, _FoamTiling, foamScroll,
        TEXTURE2D_ARGS(_FoamTexture, sampler_FoamTexture));
#endif
#if defined(_HAW_INTERSECTION_FOAM)
    foam = max(foam, HAW_IntersectionFoam(waterDepth, foamNoise,
        _IntersectionFoamWidth, _IntersectionFoamSoftness));
#endif
#if defined(_HAW_SURFACE_FOAM)
    foam = max(foam, HAW_SurfaceFoam(foamNoise, saturate(input.crest + steep * 0.8h + input.pinch),
        _SurfaceFoamAmount, _SurfaceFoamCrest));
#endif
#if defined(_HAW_SHORE_WAVES)
    half shoreNoise = foamNoise;
    foam = max(foam, HAW_ShoreWaves(waterDepth, shoreNoise, _ShoreWaveCount, 1.0,
        _ShoreWaveWidth, _ShoreWaveRange, _Time.y * _ShoreWaveSpeed + _ScrollPhase.z));
#endif
    foam = max(foam, HAW_EffectsFoam((half)saturate(effects.a), effectsNoise));
    foam *= _FoamColor.a;
    // Foam Tone softens the shore foam: the stock look is pure white at 1.6x, which blows out under bright sun.
    // Tone > 0 lights the foam with a flatter normal (the boosted wave normal makes it flicker), keeps it near
    // white without overexposing, tints it slightly toward the water and lets a little of the water show through.
    half foamTone = alive ? (half)saturate(_KavsFoamTone) : 0.0h;
    half3 foamNormal = normalize(lerp(half3(0.0h, 1.0h, 0.0h), normalWS, lerp(1.0h, 0.3h, foamTone)));
    half3 foamAlbedo = lerp(_FoamColor.rgb, _ShallowColor.rgb, 0.18h * foamTone);
    half foamCover = foam * lerp(1.0h, 0.8h, foamTone);
    color = lerp(color, HAW_StylizedDiffuse(foamAlbedo, foamNormal, mainLight) * lerp(1.6h, 1.0h, foamTone), foamCover);
    alpha = lerp(alpha, 1.0, foamCover);

    // What is seen through the water: caustic light on the scene below, optionally refracted.
    half3 caustics = 0.0;
#if defined(_HAW_CAUSTICS)
    // The full-screen underwater pass owns caustics while the camera is submerged.
    // Avoid drawing a second caustic layer on the back of the water surface.
    if (!viewingUnderside)
        caustics = HAW_Caustics(sceneWS, waterDepth,
            TEXTURE2D_ARGS(_CausticsTexture, sampler_CausticsTexture),
            TEXTURE2D_ARGS(_FoamTexture, sampler_FoamTexture),
            _CausticsTiling, 1.0, _CausticsStrength, _CausticsDepth,
            _Time.y * _CausticsSpeed + _ScrollPhase.w) *
            mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation);
#endif
    // Fog per fragment: linear fog saturates per vertex, which is wrong across kilometer-long ring triangles.
    float viewZ = -TransformWorldToView(input.positionWS).z;
    half fogFactor = ComputeFogFactorZ0ToFar(max(viewZ - _ProjectionParams.y, 0.0));

    bool refract = false;
#if defined(_HAW_REFRACTION)
    // Falls back to alpha blending when this camera has no opaque texture (never samples an unset texture).
    refract = _HAW_OpaqueTextureAvailable > 0.5;
#endif
    UNITY_BRANCH
    if (refract)
    {
        // The opaque texture is already fogged: fog only the water's own color, then blend over it.
        half3 behind = HAW_Refraction(screenUV, normalWS, _RefractionStrength, viewZ);
        // Caustics modulate the sampled seabed itself. Its albedo and hue remain visible through the light.
        half3 causticLift = caustics * (ComputeFogIntensity(fogFactor) * 0.55h);
        behind *= 1.0h + causticLift;
        color = lerp(behind, MixFog(color, fogFactor), alpha);
        alpha = 1.0;
    }
    else
    {
        // Alpha blending shows the framebuffer through (1 - alpha). Adding k*(1-a)/a here yields exactly
        // a*c + (1-a)*(dst + k) after blending (clamped on LDR targets, so caustics only get weaker).
        color += caustics * ((1.0 - alpha) / max(alpha, 0.05));
        color = MixFog(color, fogFactor);
    }
    return half4(color, alpha);
}

#endif


