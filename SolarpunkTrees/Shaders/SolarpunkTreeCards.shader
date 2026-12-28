// One material for trunk and leaf cards of every tree. A leaf card stores its centre in all four
// vertices plus a corner offset in uv0.zw; the vertex shader turns it to the camera (in the shadow
// pass: to the light). Bark vertices have a zero offset and are never clipped. Palm leaflets and coconuts
// are solid geometry: zero offset, uv0.x = -1, flutter weight above zero.
// Cards (kind 1) and the cores behind them (kind 2) carry their mass and crown volume:
//   uv2 = mass centre, buried octants    uv3 = mass radii, kind
//   uv4 = crown centre, crown bottom  uv5 = crown radius, half height, top, tone
//   colour = middle of the gradient, a = shade / 1.25; normal / tangent = its shade / light ends
Shader "SolarpunkTrees/Tree Cards"
{
    Properties
    {
        _BaseMap ("Leaf atlas (linear: r shade, a coverage)", 2D) = "white" {}
        _ShadeScale ("Shade scale", Float) = 1.25
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _WindAmount ("Wind amount", Range(0, 2)) = 1
        _ShadowStrength ("Leaf shadow strength", Range(0, 1)) = 0.5
        _Translucency ("Back light", Range(0, 1)) = 0.3
        [NoScaleOffset] _BarkMaps ("Bark layers (r shade, gb normal, a smoothness)", 2DArray) = "" {}
        _BarkNormal ("Bark normal strength", Range(0, 2)) = 1
        _BarkSmoothness ("Bark smoothness scale", Range(0, 1)) = 1
        _LeafPBR ("Leaf PBR (0 = painted toon)", Range(0, 1)) = 1
        _LeafSmoothness ("Leaf smoothness", Range(0, 1)) = 0.22
        _LeafWrap ("Light through leaves", Range(0, 1)) = 0.5
        _CoreSink ("Core pushed back (of mass radius)", Range(0, 0.8)) = 0.35
        _CoreSolid ("Core: unbroken centre", Range(0, 1)) = 0.45
        _FragmentBlend ("Card to fragment normal", Range(0, 1)) = 0.5
        _CrownBlend ("Toward crown normal", Range(0, 1)) = 0.35
        _Bands ("Gradient steps", Range(2, 8)) = 4
        _BandSoftness ("Step softness", Range(0.02, 0.5)) = 0.3
        _Rim ("Rim light", Range(0, 2)) = 0.2
        _ShadowOffset ("Shadow read beyond the mass (m)", Range(0, 2)) = 0.25
        [Toggle] _ShadowCull ("Shadow: drop cards the cores hide from the light", Float) = 1
        [HideInInspector] _CutHeight ("Set while chopping: wood below is gone", Float) = -1000
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "DisableBatching" = "True" }
        Cull Off

        HLSLINCLUDE
        #include "SolarpunkCommon.hlsl"
        #include "SolarpunkCanopy.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D_ARRAY(_BarkMaps); SAMPLER(sampler_BarkMaps);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float _ShadeScale, _Cutoff, _WindAmount, _ShadowStrength, _Translucency;
            float _BarkNormal, _BarkSmoothness, _LeafPBR, _LeafSmoothness, _LeafWrap, _CutHeight;
            float _CoreSink, _CoreSolid, _FragmentBlend, _CrownBlend, _Bands, _BandSoftness, _Rim, _ShadowOffset, _ShadowCull;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;
            float4 uv0 : TEXCOORD0;      // xy texture, zw card corner in metres (zero on bark)
            float4 wind : TEXCOORD1;
            float4 tangentOS : TANGENT;  // bark: xyz tangent, w = -(1 + bark layer) / 8
            float4 puffCentre : TEXCOORD2;
            float4 puffRadii : TEXCOORD3;
            float4 crownCentre : TEXCOORD4;
            float4 crownSize : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float4 color : COLOR;
            float3 uv : TEXCOORD2;       // z = 1 on leaves, 0 on bark
            float fog : TEXCOORD3;
            float4 tangentWS : TEXCOORD4;
            nointerpolation float layer : TEXCOORD5;
            float heightOS : TEXCOORD6;
            float3 shadowWS : TEXCOORD7;                       // leaves: where the shadow map is read
            // canopy only
            float4 crownWS : TEXCOORD8;                        // crown gradient, w = core mask y
            float4 volume : TEXCOORD9;                         // clump height, crown height, tone, kind
            nointerpolation float3 shadeColour : TEXCOORD10;
            nointerpolation float3 lightColour : TEXCOORD11;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        // Volume data of a card or core vertex. rest = object space position of this corner.
        void Canopy(Attributes input, inout Varyings o, float3 rest, float3 lightWS)
        {
            float3 centre = input.puffCentre.xyz, radii = input.puffRadii.xyz;
            float3 crown = input.crownCentre.xyz;
            float bottom = input.crownCentre.w, top = input.crownSize.z;
            float3 crownRadii = float3(input.crownSize.x, input.crownSize.y, input.crownSize.x);
            float kind = input.puffRadii.w;

            // normalWS = flat per card, tangentWS = clump gradient at this corner (both linear in position)
            float3 card = kind < 1.5 ? input.positionOS.xyz : rest;
            o.normalWS = normalize(TransformObjectToWorldNormal(SPEllipsoidGradient(card, centre, radii), false));
            o.tangentWS.xyz = TransformObjectToWorldNormal(SPEllipsoidGradient(rest, centre, radii), false);
            o.crownWS.xyz = TransformObjectToWorldNormal(SPEllipsoidGradient(rest, crown, crownRadii), false);
            o.volume = float4((rest.y - centre.y) / radii.y, (rest.y - bottom) / max(0.1, top - bottom),
                              input.crownSize.w, kind);
            o.shadeColour = input.normalOS * 0.5 + 0.5;
            o.lightColour = input.tangentOS.xyz * 0.5 + 0.5;

            // read the shadow beyond the far side of this mass, so it never splits along a card
            float3 lightOS = TransformWorldToObjectDir(lightWS);
            float scale = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
            float leave = SPClumpExit(rest, lightOS, centre, radii) * scale + _ShadowOffset;
            o.shadowWS = o.positionWS + lightWS * min(leave, 4.0 * scale);
        }

        // right and up span the plane the leaf cards are opened in; sink pushes cores away from the viewer
        Varyings Build(Attributes input, float3 right, float3 up, float sink)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
            positionWS += SPWindOffset(positionWS, input.wind, _WindAmount);

            float2 corner = input.uv0.zw;
            float card = dot(corner, corner) > 1e-8 ? 1.0 : 0.0;
            float leaf = max(card, step(0.0005, input.wind.w));
            if (card > 0.5)
            {
                // every card shivers a little around its centre
                float strength = (_SPWind.w > 0 ? _SPWind.w : 0.5) * _WindAmount;
                float angle = sin(_Time.y * 4.5 + dot(input.positionOS.xyz, float3(2.3, 1.9, 2.9))) * 0.12 * strength;
                float s, c;
                sincos(angle, s, c);
                corner = float2(corner.x * c - corner.y * s, corner.x * s + corner.y * c);
                float scale = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
                positionWS += (right * corner.x + up * corner.y) * scale;
            }

            o.positionWS = positionWS;
            o.layer = max(0.0, round(-input.tangentOS.w * 8.0) - 1.0);
            o.heightOS = input.positionOS.y;
            o.color = input.color;
            o.uv = float3(input.uv0.xy, leaf);

            float3 lightWS = GetMainLight().direction;
            float kind = input.puffRadii.w;
            if (kind > 0.5)
            {
                float scale = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
                float3 rest = input.positionOS.xyz;
                if (kind < 1.5)
                    rest += TransformWorldToObjectDir(right * corner.x + up * corner.y) * length(corner);
                Canopy(input, o, rest, lightWS);
                if (kind > 1.5)
                {
                    // where this corner lies on the disc of its mass, for the ragged rim
                    float3 off = TransformObjectToWorldDir(rest - input.puffCentre.xyz, false);
                    float extent = max(input.puffRadii.x, input.puffRadii.y) * SP_CORE_MASK_EXTENT * scale;
                    o.tangentWS.w = dot(off, right) / extent;
                    o.crownWS.w = dot(off, up) / extent;
                    // sunk into the mass: the cards always stay in front of it
                    float depth = min(input.puffRadii.x, input.puffRadii.y) * sink * scale;
                    o.positionCS = TransformWorldToHClip(positionWS - GetWorldSpaceNormalizeViewDir(positionWS) * depth);
                }
                else o.positionCS = TransformWorldToHClip(positionWS);
            }
            else
            {
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // zero on palm leaves, so not normalised here
                o.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz, false), -GetOddNegativeScale());
                o.shadowWS = positionWS + lightWS * 1.2;
            }
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }

        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            // rows of the view matrix are the camera's right and up axes in world space
            return Build(input, UNITY_MATRIX_V[0].xyz, UNITY_MATRIX_V[1].xyz, _CoreSink);
        }

        // Returns the painted shade, discarding the transparent parts of leaf cards.
        float SampleAndClip(Varyings input)
        {
            bool core = input.volume.w > 1.5;
            float2 q = float2(input.tangentWS.w, input.crownWS.w);
            // a core reads the cluster of its species as a mask over the disc of its mass
            float2 uv = core ? input.uv.xy + SP_CELL * (0.5 + clamp(q * 0.5, -0.49, 0.49)) : input.uv.xy;
            float4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            bool painted = input.uv.z > 0.5 && input.uv.x >= 0.0;
            if (core)
            {
                clip(length(q) > _CoreSolid ? tex.a - _Cutoff : 1.0);
                painted = tex.a >= _Cutoff;
            }
            else clip(painted ? tex.a - _Cutoff : 1.0);
            // a felled tree leaves the wood below the cut to its stump
            clip(input.uv.z > 0.5 ? 1.0 : input.heightOS - _CutHeight);
            return painted ? tex.r * _ShadeScale : 1.0;
        }

        float4 SampleBark(Varyings input)
        {
            return SAMPLE_TEXTURE2D_ARRAY(_BarkMaps, sampler_BarkMaps, input.uv.xy, input.layer);
        }

        // Leaves use the normal of their mass; bark adds its normal map.
        float3 SurfaceNormal(Varyings input, float4 bark)
        {
            float3 n = normalize(input.normalWS);
            if (input.volume.w > 0.5)
                return SPCanopyNormal(n, input.tangentWS.xyz, input.crownWS.xyz, _FragmentBlend, _CrownBlend);
            if (input.uv.z > 0.5) return n;
            float3 t = normalize(input.tangentWS.xyz);
            float3 b = cross(n, t) * input.tangentWS.w;
            float2 xy = (bark.gb * 2.0 - 1.0) * _BarkNormal;
            return normalize(xy.x * t + xy.y * b + sqrt(saturate(1.0 - dot(xy, xy))) * n);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float shade = SampleAndClip(input);
                float4 bark = SampleBark(input);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                float3 n = SurfaceNormal(input, bark);
                float3 color;
                if (input.uv.z > 0.5)
                {
                    float3 srgb = input.color.rgb;
                    float ao = input.color.a;
                    float3 rim = 0;
                    if (input.volume.w > 0.5)
                    {
                        // the neutral mask is tinted by the gradient traced from the volume
                        float t = SPBanded(SPCanopyHeight(input.volume.xy, input.volume.z), _Bands, _BandSoftness);
                        srgb = SPGradient(input.shadeColour, input.color.rgb, input.lightColour, t) * (input.color.a * 1.25);
                        ao = SPCanopyOcclusion(input.volume.xy, input.volume.w > 1.5);
                        rim = SPToLinear(input.lightColour) * _Rim;
                    }
                    float3 albedo = SPToLinear(saturate(srgb * shade));
                    float3 painted = SPToon(albedo, n, input.positionWS, input.shadowWS, ao, _ShadowStrength, _Translucency, rim);
                    float3 lit = SPLitLeaf(albedo, n, input.positionWS, input.positionCS, input.shadowWS, ao, input.fog,
                                           _LeafSmoothness, _LeafWrap, _ShadowStrength, _Translucency, rim);
                    color = lerp(painted, lit, _LeafPBR);
                }
                else
                {
                    float k = bark.r * 2.0;
                    float3 albedo = SPToLinear(saturate(input.color.rgb * k));
                    // grooves are dark in the pattern; input.color.a darkens wood inside the crown
                    float occlusion = lerp(0.45, 1.0, saturate((k - 0.5) * 2.0)) * input.color.a;
                    color = SPLit(albedo, n, input.positionWS, input.positionCS,
                                  TransformWorldToShadowCoord(input.positionWS), bark.a * _BarkSmoothness, occlusion, input.fog);
                }
                float fogCoord = InitializeInputDataFog(float4(input.positionWS, 1), input.fog);
                return half4(MixFog(color, fogCoord), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            Varyings ShadowVert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDir = normalize(_LightPosition - TransformObjectToWorld(input.positionOS.xyz));
                #else
                    float3 lightDir = _LightDirection;
                #endif
                // cards open toward the light, so the crown casts a full shadow from any camera angle
                float3 axis = abs(lightDir.y) < 0.99 ? float3(0, 1, 0) : float3(0, 0, 1);
                float3 right = normalize(cross(axis, lightDir));
                // cores are not sunk here: they cast from where they are
                Varyings o = Build(input, right, cross(lightDir, right), 0);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                // a card that cores hide from this light adds nothing to their shadow: collapse it
                if (_ShadowCull > 0.5 && abs(input.puffRadii.w - 1.0) < 0.5 &&
                    SPBuried(input.puffCentre.w, TransformWorldToObjectDir(lightDir)) > 0.5)
                    o.positionCS = float4(0, 0, 0, 1);
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SampleAndClip(input);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            float DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SampleAndClip(input);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment NormalFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            half4 NormalFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SampleAndClip(input);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                float3 n = SurfaceNormal(input, SampleBark(input));
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
                #else
                    return half4(n, 0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
