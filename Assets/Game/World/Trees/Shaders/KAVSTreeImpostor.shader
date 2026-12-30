// Two triangle, eight view impostor. One material serves every tree variant: each variant is a row
// of the shared atlas. The quad turns around the tree's vertical axis toward the camera (or the light).
Shader "KAVS/World/Trees/Impostor"
{
    Properties
    {
        _AlbedoMap ("Albedo atlas (a = coverage)", 2D) = "white" {}
        _NormalMap ("Normal atlas (rg oct, b leaf, a AO)", 2D) = "gray" {}
        _AtlasScale ("Occupied atlas UV scale", Vector) = (1, 1, 0, 0)
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.45
        _WindAmount ("Wind amount", Range(0, 2)) = 1
        _ShadowStrength ("Leaf shadow strength", Range(0, 1)) = 0.5
        _Translucency ("Back light", Range(0, 1)) = 0.3
        _MaxViewDistance ("Maximum tree view distance", Float) = 250
        _BarkSmoothness ("Legacy bark smoothness", Range(0, 1)) = 0.15
        [HideInInspector] _UseAuthoredBark ("Use authored bark impostor data", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "DisableBatching" = "True" }
        Cull Off

        HLSLINCLUDE
        #include "KAVSTreeCommon.hlsl"

        TEXTURE2D(_AlbedoMap); SAMPLER(sampler_AlbedoMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        CBUFFER_START(UnityPerMaterial)
            float _Cutoff, _WindAmount, _ShadowStrength, _Translucency;
            float _MaxViewDistance, _BarkSmoothness, _UseAuthoredBark;
            float4 _AtlasScale;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;     // x = lateral offset, y = height
            float2 uv : TEXCOORD0;            // position inside an atlas cell
            float2 row : TEXCOORD1;           // x = atlas row, y = row count
            float4 treeData : TEXCOORD2;      // xyz = per-tree pivot, w = yaw in radians
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float4 uv : TEXCOORD1;                          // uv for view A (xy) and view B (zw)
            nointerpolation float blend : TEXCOORD2;
            float fog : TEXCOORD3;
            nointerpolation float treeYaw : TEXCOORD4;
            nointerpolation float3 treeOriginWS : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        // towardOS: direction from the tree to whoever is looking, in object space
        Varyings Build(Attributes input, float3 towardOS)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            // The billboard itself always faces the camera/light in chunk space.
            float2 facing = normalize(towardOS.xz + float2(1e-5, 1e-5));
            float3 right = float3(-facing.y, 0, facing.x);
            float3 positionOS = input.treeData.xyz + right * input.positionOS.x +
                                float3(0, input.positionOS.y, 0);
            float3 positionWS = TransformObjectToWorld(positionOS);
            float sway = pow(saturate(input.uv.y), 1.8);
            positionWS += SPWindOffset(positionWS, float4(sway, sway * 0.25, 0, 0), _WindAmount);

            // The eight-view atlas was baked in the tree's local orientation. Undo each
            // tree's yaw for view selection without rotating the billboard away from camera.
            float sy = sin(input.treeData.w);
            float cy = cos(input.treeData.w);
            float2 atlasDirection = float2(cy * towardOS.x - sy * towardOS.z,
                                            sy * towardOS.x + cy * towardOS.z);
            float sector = atan2(atlasDirection.x, atlasDirection.y) /
                           (PI * 0.25);   // view k was baked from azimuth k * 45 degrees
            sector = fmod(sector + 8.0, 8.0);
            float viewA = fmod(floor(sector), 8.0);
            float viewB = fmod(viewA + 1.0, 8.0);
            // short cross blend half way between two views
            o.blend = saturate((frac(sector) - 0.42) / 0.16);
            float v = (input.row.x + input.uv.y) / input.row.y;
            o.uv = float4((viewA + input.uv.x) / 8.0, v, (viewB + input.uv.x) / 8.0, v);
            o.treeYaw = input.treeData.w;
            o.treeOriginWS = TransformObjectToWorld(input.treeData.xyz);
            o.positionWS = positionWS;
            o.positionCS = TransformWorldToHClip(positionWS);
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }

        float3 TowardCamera(float3 treeOriginOS)
        {
            // Ordinary prefab impostors have a zero pivot. A combined far-forest mesh
            // supplies the original pivot per vertex so each tree chooses its own atlas views.
            float3 origin = TransformObjectToWorld(treeOriginOS);
            float3 toward = IsPerspectiveProjection() ? GetCameraPositionWS() - origin : -GetViewForwardDir();
            return TransformWorldToObjectDir(toward);
        }

        float TreeViewDistance(float3 treeOriginWS)
        {
            float3 toTree = treeOriginWS - GetCameraPositionWS();
            return IsPerspectiveProjection() ? length(toTree) : max(0.0, dot(toTree, GetViewForwardDir()));
        }

        void ClipMaxViewDistance(Varyings input)
        {
            clip(_MaxViewDistance - TreeViewDistance(input.treeOriginWS));
        }

        // out: colour of the two blended views and the uv of the dominant one
        float3 SampleViews(Varyings input, out float2 dominant)
        {
            LODFadeCrossFade(input.positionCS);
            float2 uvA = input.uv.xy * _AtlasScale.xy;
            float2 uvB = input.uv.zw * _AtlasScale.xy;
            // The view blend is non-zero only in a narrow angular window between atlas views.
            // Outside that window one view is exact, so perform only the single required texture fetch.
            if (input.blend <= 0.0)
            {
                float4 a = SAMPLE_TEXTURE2D(_AlbedoMap, sampler_AlbedoMap, uvA);
                clip(a.a - _Cutoff);
                dominant = uvA;
                return a.rgb;
            }
            if (input.blend >= 1.0)
            {
                float4 b = SAMPLE_TEXTURE2D(_AlbedoMap, sampler_AlbedoMap, uvB);
                clip(b.a - _Cutoff);
                dominant = uvB;
                return b.rgb;
            }

            float4 a = SAMPLE_TEXTURE2D(_AlbedoMap, sampler_AlbedoMap, uvA);
            float4 b = SAMPLE_TEXTURE2D(_AlbedoMap, sampler_AlbedoMap, uvB);
            float wa = a.a * (1.0 - input.blend), wb = b.a * input.blend;
            clip(wa + wb - _Cutoff);
            dominant = wa >= wb ? uvA : uvB;
            return (a.rgb * wa + b.rgb * wb) / max(wa + wb, 1e-4);
        }

        // world normal from the baked atlas; data.b = leaf mask, data.a = occlusion
        float3 ViewNormal(float2 uv, out float4 data, float treeYaw)
        {
            data = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv);
            float x = data.r * 2 - 1, z = data.g * 2 - 1;
            float y = 1 - abs(x) - abs(z);
            if (y < 0)
            {
                float ox = x;
                x = (1 - abs(z)) * (ox >= 0 ? 1 : -1);
                z = (1 - abs(ox)) * (z >= 0 ? 1 : -1);
            }
            float3 normalOS = normalize(float3(x, y, z));
            float sy = sin(treeYaw);
            float cy = cos(treeYaw);
            normalOS = float3(cy * normalOS.x + sy * normalOS.z,
                              normalOS.y,
                              -sy * normalOS.x + cy * normalOS.z);
            return TransformObjectToWorldNormal(normalOS);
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return Build(input, TowardCamera(input.treeData.xyz));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ClipMaxViewDistance(input);
                float2 uv;
                float3 albedo = SampleViews(input, uv);
                float4 data;
                float3 n = ViewNormal(uv, data, input.treeYaw);
                float3 color;
                if (data.b > 0.5)
                {
                    color = SPToon(albedo, n, input.positionWS, data.a, true,
                                   _ShadowStrength, _Translucency);
                }
                else
                {
                    // r15 atlases store authored smoothness; older atlases stored bark AO in alpha.
                    float authored = saturate(_UseAuthoredBark);
                    float smoothness = lerp(_BarkSmoothness, data.a, authored);
                    float occlusion = lerp(data.a, 1.0, authored);
                    color = SPLit(albedo, n, input.positionWS, input.positionCS,
                                  TransformWorldToShadowCoord(input.positionWS), 0.0,
                                  smoothness, occlusion, input.fog);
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
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 origin = TransformObjectToWorld(input.treeData.xyz);
                    float3 lightDir = normalize(_LightPosition - origin);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                Varyings o = Build(input, TransformWorldToObjectDir(lightDir));
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, lightDir, lightDir));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 uv;
                SampleViews(input, uv);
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
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return Build(input, TowardCamera(input.treeData.xyz));
            }

            float Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ClipMaxViewDistance(input);
                float2 uv;
                SampleViews(input, uv);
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

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return Build(input, TowardCamera(input.treeData.xyz));
            }

            half4 NormalFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ClipMaxViewDistance(input);
                float2 uv;
                SampleViews(input, uv);
                float4 data;
                float3 n = ViewNormal(uv, data, input.treeYaw);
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
