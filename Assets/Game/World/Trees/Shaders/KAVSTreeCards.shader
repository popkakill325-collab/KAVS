// One material for trunk and leaf cards of every tree. A leaf card stores its centre in all four
// vertices plus a corner offset in uv0.zw; the vertex shader turns it to the camera (in the shadow
// pass: to the light). Bark vertices have a zero offset and are never clipped. Palm leaflets and coconuts
// are solid geometry: zero offset, uv0.x = -1, flutter weight above zero.
Shader "KAVS/World/Trees/Cards"
{
    Properties
    {
        _BaseMap ("Leaf atlas (linear: r shade, a coverage)", 2D) = "white" {}
        _ShadeScale ("Shade scale", Float) = 1.25
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _WindAmount ("Wind amount", Range(0, 2)) = 1
        _ShadowStrength ("Leaf shadow strength", Range(0, 1)) = 0.36
        _Translucency ("Back light", Range(0, 1)) = 0.3
        [NoScaleOffset] _BarkAlbedo ("Authored bark albedo layers (RGB)", 2DArray) = "" {}
        [NoScaleOffset] _BarkSurface ("Bark surface layers (RG normal, B metallic, A smoothness)", 2DArray) = "" {}
        [HideInInspector] _BarkMaps ("Legacy bark maps (pre-r15 kits)", 2DArray) = "" {}
        [HideInInspector] _UseAuthoredBark ("Use authored bark maps", Float) = 0
        _BarkNormal ("Bark normal strength", Range(0, 2)) = 1
        _BarkSmoothness ("Bark smoothness scale", Range(0, 1)) = 1
        _VolumeShading ("Canopy volume shading", Range(0, 1)) = 0.60
        [HideInInspector] _CutHeight ("Set while chopping: wood below is gone", Float) = -1000
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "DisableBatching" = "True" }
        Cull Off

        HLSLINCLUDE
        #include "KAVSTreeCommon.hlsl"
        #include "KAVSTreeCanopy.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D_ARRAY(_BarkAlbedo); SAMPLER(sampler_BarkAlbedo);
        TEXTURE2D_ARRAY(_BarkSurface); SAMPLER(sampler_BarkSurface);
        TEXTURE2D_ARRAY(_BarkMaps); SAMPLER(sampler_BarkMaps);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float _ShadeScale, _Cutoff, _WindAmount, _ShadowStrength, _Translucency;
            float _BarkNormal, _BarkSmoothness, _CutHeight, _UseAuthoredBark;
            float _VolumeShading;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;
            float4 uv0 : TEXCOORD0;      // xy texture, zw card corner in metres (zero on bark)
            float4 wind : TEXCOORD1;
            float4 crownVolume : TEXCOORD2;
            float4 tangentOS : TANGENT;  // bark only: xyz tangent, w = -(1 + bark layer)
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
            float4 crownVolume : TEXCOORD7;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        // right and up span the plane the leaf cards are opened in
        Varyings Build(Attributes input, float3 right, float3 up)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float2 corner = input.uv0.zw;
            float card = dot(corner, corner) > 1e-8 ? 1.0 : 0.0;
            float leaf = max(card, step(0.0005, input.wind.w));
            float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);

            // Compute canopy shading from the fixed card centre before its billboard corners
            // are expanded. This keeps the normal field fixed as the camera rotates.
            float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            if (leaf > 0.5 && input.crownVolume.w > 0.001)
                normalWS = KAVSTreeCanopyNormal(input.positionOS.xyz, input.crownVolume,
                                                normalWS, _VolumeShading);

            float3 treeOriginWS = TransformObjectToWorld(float3(0, 0, 0));
            positionWS += SPWindOffset(positionWS, input.wind, _WindAmount, treeOriginWS);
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
            o.positionCS = TransformWorldToHClip(positionWS);

            o.normalWS = normalWS;
            // zero on leaves, so not normalised here
            o.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz, false), -GetOddNegativeScale());
            o.crownVolume = input.crownVolume;
            o.layer = max(0.0, round(-input.tangentOS.w) - 1.0);
            o.heightOS = input.positionOS.y;
            o.color = input.color;
            o.uv = float3(input.uv0.xy, leaf);
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }

        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            // rows of the view matrix are the camera's right and up axes in world space
            return Build(input, UNITY_MATRIX_V[0].xyz, UNITY_MATRIX_V[1].xyz);
        }

        // Returns the painted shade, discarding the transparent parts of leaf cards.
        float SampleAndClip(Varyings input)
        {
            LODFadeCrossFade(input.positionCS);
            bool leaf = input.uv.z > 0.5;
            bool painted = leaf && input.uv.x >= 0.0;
            if (painted)
            {
                float4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
                clip(tex.a - _Cutoff);
                return tex.r * _ShadeScale;
            }

            // Solid palm geometry has no atlas coverage; bark still respects the chop plane.
            clip(leaf ? 1.0 : input.heightOS - _CutHeight);
            return 1.0;
        }

        float4 SampleBarkAlbedo(Varyings input)
        {
            return SAMPLE_TEXTURE2D_ARRAY(_BarkAlbedo, sampler_BarkAlbedo, input.uv.xy, input.layer);
        }

        float4 SampleBarkSurface(Varyings input)
        {
            return SAMPLE_TEXTURE2D_ARRAY(_BarkSurface, sampler_BarkSurface, input.uv.xy, input.layer);
        }

        float4 SampleLegacyBark(Varyings input)
        {
            return SAMPLE_TEXTURE2D_ARRAY(_BarkMaps, sampler_BarkMaps, input.uv.xy, input.layer);
        }

        // Leaves use the normal of their mass; bark adds its normal map.
        float3 SurfaceNormal(Varyings input, float4 barkSurface)
        {
            float3 n = normalize(input.normalWS);
            if (input.uv.z > 0.5)
            {
                // Canopy normals were evaluated once at the card centre in Build().
                if (input.crownVolume.w > 0.001)
                    return n;
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                return dot(n, view) < 0.0 ? -n : n;
            }
            float3 t = normalize(input.tangentWS.xyz);
            float3 b = cross(n, t) * input.tangentWS.w;
            float2 normalXY = _UseAuthoredBark > 0.5 ? barkSurface.rg : barkSurface.gb;
            float2 xy = (normalXY * 2.0 - 1.0) * _BarkNormal;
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float shade = SampleAndClip(input);
                float3 color;
                if (input.uv.z > 0.5)
                {
                    // Foliage normals are fully described by the card/canopy data; no bark-array fetch is needed.
                    float3 n = SurfaceNormal(input, float4(0, 0, 0, 0));
                    float3 albedo = SPToLinear(saturate(input.color.rgb * shade));
                    color = SPToon(albedo, n, input.positionWS, input.positionCS, input.color.a, true,
                                   _ShadowStrength, _Translucency);
                }
                else if (_UseAuthoredBark > 0.5)
                {
                    float4 barkAlbedo = SampleBarkAlbedo(input);
                    float4 barkSurface = SampleBarkSurface(input);
                    float3 n = SurfaceNormal(input, barkSurface);
                    float3 albedo = SPToLinear(saturate(input.color.rgb * barkAlbedo.rgb));
                    // Authored bark maps contain no baked AO. Keep only the trunk's geometric canopy occlusion.
                    color = SPLit(albedo, n, input.positionWS, input.positionCS,
                                  TransformWorldToShadowCoord(input.positionWS), barkSurface.b,
                                  barkSurface.a * _BarkSmoothness, input.color.a, input.fog);
                }
                else
                {
                    // Compatibility path for Tree Kits baked before r15, which still serialize BarkMaps.
                    float4 bark = SampleLegacyBark(input);
                    float3 n = SurfaceNormal(input, bark);
                    float k = bark.r * 2.0;
                    float3 albedo = SPToLinear(saturate(input.color.rgb * k));
                    float occlusion = lerp(0.45, 1.0, saturate((k - 0.5) * 2.0)) * input.color.a;
                    color = SPLit(albedo, n, input.positionWS, input.positionCS,
                                  TransformWorldToShadowCoord(input.positionWS), 0.0,
                                  bark.a * _BarkSmoothness, occlusion, input.fog);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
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
                Varyings o = Build(input, right, cross(lightDir, right));
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SampleAndClip(input);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            float DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SampleAndClip(input);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            half4 NormalFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SampleAndClip(input);
                float4 barkSurface = _UseAuthoredBark > 0.5 ? SampleBarkSurface(input) : SampleLegacyBark(input);
                float3 n = SurfaceNormal(input, barkSurface);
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
