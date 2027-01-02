Shader "KAVS/Grass"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Раскладка совпадает со struct GrassInstance в KavsGrassJob.cs.
        struct GrassInstance
        {
            float3 position;
            float yaw;
            float2 normalXZ;
            float height;
            float width;
            float rank;
            float cutTime;
            float kind;
            float sunPatch;
        };
        StructuredBuffer<GrassInstance> _Grass;

        float4 _GrassWindVectorA; // xyz = направление ветра, w = нижняя граница шума
        float4 _GrassWindVectorB; // xyz = мировое смещение шумового поля, w = верхняя граница шума
        float _GrassWindScale;
        float _GrassWindStrength;
        float4 _Shape;       // x = высота, y = ширина, z = радиус
        float4 _Regrow;      // x = пауза, y = отрастание
        float4 _GrassContact; // xyz = grounded player contact in world space, w = strength
        float _GrassContactRadius;
        half4 _RootTint, _TipTint, _SunTint;
        // Albedo-текстуры травы самого Terrain: младший mip = их средний цвет, без чтения на CPU.
        TEXTURE2D(_GroundMap);
        float _GroundMip;
        SAMPLER(sampler_KavsGrass_linear_clamp);

        struct Attributes
        {
            float3 positionOS : POSITION;
            float4 root : TEXCOORD0;
            float4 extra : TEXCOORD1;
            uint instanceID : SV_InstanceID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float2 data : TEXCOORD2;  // x = доля высоты, y = солнечное пятно
            float2 part : TEXCOORD3;  // x = часть меша, y = цвет цветка
            float fogFactor : TEXCOORD4;
            half3 ground : TEXCOORD5;
            half rootOcclusion : TEXCOORD6;
        };

        // KAVS-owned 3D simplex noise field. The moving world-space field follows the
        // spatial-wind approach used by Point Grass Renderer without depending on its shader or renderer.
        float3 KAVSGrassMod289_3(float3 x)
        {
            return x - floor(x * (1.0 / 289.0)) * 289.0;
        }

        float4 KAVSGrassMod289_4(float4 x)
        {
            return x - floor(x * (1.0 / 289.0)) * 289.0;
        }

        float4 KAVSGrassPermute(float4 x)
        {
            return KAVSGrassMod289_4((x * 34.0 + 1.0) * x);
        }

        float4 KAVSGrassInvSqrt(float4 r)
        {
            return 1.79284291400159 - 0.85373472095314 * r;
        }

        float KAVSGrassSimplexNoise(float3 v)
        {
            const float3 Cx = float3(1.0 / 6.0, 1.0 / 6.0, 1.0 / 6.0);
            const float3 Cy = float3(1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0);

            float3 i = floor(v + dot(v, Cy));
            float3 x0 = v - i + dot(i, Cx);

            float3 g = step(x0.yzx, x0.xyz);
            float3 l = 1.0 - g;
            float3 i1 = min(g.xyz, l.zxy);
            float3 i2 = max(g.xyz, l.zxy);

            float3 x1 = x0 - i1 + Cx;
            float3 x2 = x0 - i2 + Cy;
            float3 x3 = x0 - 0.5;

            i = KAVSGrassMod289_3(i);
            float4 p = KAVSGrassPermute(
                KAVSGrassPermute(
                    KAVSGrassPermute(i.z + float4(0.0, i1.z, i2.z, 1.0))
                    + i.y + float4(0.0, i1.y, i2.y, 1.0))
                + i.x + float4(0.0, i1.x, i2.x, 1.0));

            float4 j = p - 49.0 * floor(p * (1.0 / 49.0));
            float4 x_ = floor(j * (1.0 / 7.0));
            float4 y_ = floor(j - 7.0 * x_);

            float4 x = x_ * (2.0 / 7.0) + 0.5 / 7.0 - 1.0;
            float4 y = y_ * (2.0 / 7.0) + 0.5 / 7.0 - 1.0;
            float4 h = 1.0 - abs(x) - abs(y);

            float4 b0 = float4(x.xy, y.xy);
            float4 b1 = float4(x.zw, y.zw);
            float4 s0 = floor(b0) * 2.0 + 1.0;
            float4 s1 = floor(b1) * 2.0 + 1.0;
            float4 sh = -step(h, 0.0);

            float4 a0 = b0.xzyw + s0.xzyw * sh.xxyy;
            float4 a1 = b1.xzyw + s1.xzyw * sh.zzww;

            float3 g0 = float3(a0.xy, h.x);
            float3 g1 = float3(a0.zw, h.y);
            float3 g2 = float3(a1.xy, h.z);
            float3 g3 = float3(a1.zw, h.w);

            float4 norm = KAVSGrassInvSqrt(float4(
                dot(g0, g0), dot(g1, g1), dot(g2, g2), dot(g3, g3)));
            g0 *= norm.x;
            g1 *= norm.y;
            g2 *= norm.z;
            g3 *= norm.w;

            float4 m = max(0.6 - float4(
                dot(x0, x0), dot(x1, x1), dot(x2, x2), dot(x3, x3)), 0.0);
            m *= m;
            m *= m;

            float4 px = float4(
                dot(x0, g0), dot(x1, g1), dot(x2, g2), dot(x3, g3));
            return 42.0 * dot(m, px);
        }

        Varyings GrassVertex(Attributes IN)
        {
            Varyings o = (Varyings)0;
            GrassInstance g = _Grass[IN.instanceID];
            float part = IN.extra.z;
            // У головки цветка positionOS.y - форма лепестков, а крепится она к вершине стебля.
            float t = part > 0.5 ? 1.0 : IN.positionOS.y;
            bool flower = g.kind > 0.5;

            float3 ground = g.position;
            float3 groundNormal = normalize(float3(g.normalXZ.x,
                sqrt(saturate(1.0 - dot(g.normalXZ, g.normalXZ))), g.normalXZ.y));
            float distanceXZ = distance(ground.xz, _WorldSpaceCameraPos.xz);

            // Прореживание и плавное исчезновение вдали (keep совпадает с KavsGrass.Draw).
            float keep = lerp(1.0, 0.3, smoothstep(16.0, 48.0, distanceXZ));
            float alive = flower ? 1.0 : saturate((keep - g.rank) / 0.03 + 1.0);
            float fadeEnd = _Shape.z * (1.0 - 0.18 * frac(g.rank * 17.31));
            alive *= saturate((fadeEnd - distanceXZ) / (_Shape.z * 0.12));
            // Лишние травинки ближнего меша уходят до переключения на дальний.
            if (!flower && IN.extra.y > 3.5) alive *= 1.0 - smoothstep(16.0, 22.0, distanceXZ);

            // Покос: стерня, потом отрастание.
            float age = _Time.y - g.cutTime;
            float grown = lerp(0.14, 1.0, smoothstep(_Regrow.x, _Regrow.x + _Regrow.y, age));

            float yaw = g.yaw + IN.root.z;
            float s, c;
            sincos(g.yaw, s, c);
            float2 rootOffset = float2(IN.root.x * c - IN.root.y * s, IN.root.x * s + IN.root.y * c);
            if (flower) rootOffset = 0;
            float3 root = ground;
            root.xz += rootOffset;
            root.y -= dot(groundNormal.xz, rootOffset) / max(groundNormal.y, 0.5) + 0.02;

            // Cheap clump-scale AO: the lowest blade section darkens, with a little extra
            // cavity shade for blades rooted nearer the centre of the tuft.
            float centreOcclusion = 1.0 - saturate(length(IN.root.xy) / 0.17);
            float rootFade = 1.0 - smoothstep(0.04, 0.44, t);
            float rootOcclusion = 1.0 - rootFade * (0.11 + centreOcclusion * 0.09);

            float height = (flower ? _Shape.x * 1.15 : _Shape.x * IN.root.w) * g.height * alive * grown;

            // Continuous world-space wind field: neighbouring clumps and Terrain tiles
            // sample the same scrolling 3D noise volume, so there is no per-tile phase seam.
            float3 windDirection = _GrassWindVectorA.xyz;
            windDirection *= rsqrt(max(dot(windDirection, windDirection), 1e-6));
            float3 windSample = (root + groundNormal) * _GrassWindScale - _GrassWindVectorB.xyz;
            float windNoise = KAVSGrassSimplexNoise(windSample);
            float windAmount = lerp(_GrassWindVectorA.w, _GrassWindVectorB.w,
                saturate(windNoise * 0.5 + 0.5));
            float2 bend = windDirection.xz * (_GrassWindStrength * windAmount);

            float bs, bc;
            sincos(yaw, bs, bc);
            float2 forward = float2(bs, bc);
            float3 right = float3(bc, 0.0, -bs);
            bend += forward * IN.extra.x;

            // Point Grass model: one live world-space contact source with a radial falloff.
            // No stored footprints or time-based trail; the field follows a grounded player.
            if (!flower && _GrassContact.w > 0.001)
            {
                float3 contactOffset = root - _GrassContact.xyz;
                float contactDistance = length(contactOffset);
                float contactRadius = max(_GrassContactRadius, 0.1);
                float contactFalloff = 1.0 - smoothstep(0.0, contactRadius, contactDistance);
                float contactForce = contactFalloff * saturate(_GrassContact.w);
                float2 contactAway = contactOffset.xz;
                float contactAwayLengthSq = dot(contactAway, contactAway);

                if (contactForce > 0.001 && contactAwayLengthSq > 1e-5)
                    bend += contactAway * rsqrt(contactAwayLengthSq) * contactForce;
            }

            float bendLength = length(bend);
            if (bendLength > 1.2) bend *= 1.2 / bendLength;
            bendLength = min(bendLength, 1.2);

            // Дуга: кончик уходит вбок и опускается, длина травинки почти не меняется.
            float arc = t * t;
            float3 spine = root;
            spine.xz += bend * arc * height * 0.85;
            spine.y += t * height * (1.0 - 0.36 * bendLength * bendLength * arc);

            float3 positionWS;
            float3 normalWS;
            if (part > 0.5)
            {
                float size = 0.052 * g.width * alive * step(0.5, grown);
                float3 local = IN.positionOS;
                local.xz = float2(local.x * c - local.z * s, local.x * s + local.z * c);
                positionWS = spine + local * size;
                normalWS = normalize(float3(bend.x * 0.3, 1.0, bend.y * 0.3));
            }
            else
            {
                // Вдали травинки шире — меньше ряби и дыр при меньшем числе.
                float widen = 1.0 + (1.0 / sqrt(keep) - 1.0) + smoothstep(12.0, 40.0, distanceXZ) * 0.6;
                float taper = 1.0 - arc * 0.42;
                float bladeWidthVariation = flower ? 1.0 : max(IN.extra.w, 0.82);
                float width = _Shape.y * g.width * widen * taper * bladeWidthVariation * step(0.001, alive);
                positionWS = spine + right * (IN.positionOS.x * 0.5 * width);

                float3 tangent = float3(bend.x * 2.0 * t * 0.85, 1.0, bend.y * 2.0 * t * 0.85);
                float3 faceNormal = normalize(cross(right, tangent));
                if (dot(faceNormal, _WorldSpaceCameraPos - positionWS) < 0) faceNormal = -faceNormal;
                // Нормаль в основном от земли: ровный мягкий свет без «шума» по травинкам.
                normalWS = normalize(groundNormal + faceNormal * 0.28 + right * IN.positionOS.x * 0.18);
            }

            o.positionWS = positionWS;
            o.positionCS = TransformWorldToHClip(positionWS);
            o.normalWS = normalWS;
            o.data = float2(t, g.sunPatch);
            o.part = float2(part, g.kind);
            o.fogFactor = ComputeFogFactor(o.positionCS.z);
            o.ground = SAMPLE_TEXTURE2D_LOD(_GroundMap, sampler_KavsGrass_linear_clamp, float2(0.5, 0.5), _GroundMip).rgb;
            o.rootOcclusion = rootOcclusion;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVertex
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                float t = i.data.x;
                half3 root = i.ground * _RootTint.rgb;
                half3 tip = i.ground * _TipTint.rgb;
                tip = lerp(tip, tip * _SunTint.rgb, i.data.y);
                half3 albedo = lerp(root, tip, smoothstep(0.1, 1.0, t));
                albedo *= lerp(0.86, 1.0, saturate(t * 2.5));

                if (i.part.x > 1.5)
                    albedo = i.part.y < 1.5 ? half3(1.0, 0.62, 0.05) : half3(0.55, 0.28, 0.03);
                else if (i.part.x > 0.5)
                {
                    // Белые, жёлтые, сиреневые, розовые (linear).
                    if (i.part.y < 1.5) albedo = half3(0.86, 0.86, 0.78);
                    else if (i.part.y < 2.5) albedo = half3(0.95, 0.66, 0.06);
                    else if (i.part.y < 3.5) albedo = half3(0.36, 0.22, 0.78);
                    else albedo = half3(0.88, 0.26, 0.40);
                }

                // Keep flower colours untouched; grass roots receive the local clump AO.
                if (i.part.y < 0.5)
                    albedo *= i.rootOcclusion;

                float3 normalWS = normalize(i.normalWS);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                AmbientOcclusionFactor screenAO = GetScreenSpaceAmbientOcclusion(
                    GetNormalizedScreenSpaceUV(i.positionCS), false);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 sun = mainLight.color * mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 ambient = SampleSH(normalWS) * screenAO.indirectAmbientOcclusion;
                half3 direct = sun * saturate(dot(normalWS, mainLight.direction)) *
                               screenAO.directAmbientOcclusion;
                half3 lit = ambient + direct;
                // Restrained foliage transmission: visible only when the main light is behind
                // the blade from the camera's point of view, and stronger toward the upper leaf.
                float viewBacklight = saturate(dot(viewWS, -mainLight.direction));
                float leafBacklight = saturate(dot(-normalWS, mainLight.direction));
                float transmission = pow(viewBacklight, 5.0)
                    * lerp(0.30, 1.0, leafBacklight)
                    * smoothstep(0.58, 0.98, t)
                    * (i.part.y < 0.5 ? 1.0 : 0.0);
                lit += sun * half3(0.78, 0.90, 0.64) * transmission *
                       0.22 * screenAO.directAmbientOcclusion;

            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light extraLight = GetAdditionalLight(lightIndex, i.positionWS);
                    lit += extraLight.color * extraLight.distanceAttenuation *
                           saturate(dot(normalWS, extraLight.direction)) * screenAO.directAmbientOcclusion;
                LIGHT_LOOP_END
            #endif

                return half4(MixFog(albedo * lit, i.fogFactor), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVertex
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVertex
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 Frag(Varyings i) : SV_Target
            {
                float3 normalWS = normalize(i.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normalWS);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
            #else
                return half4(NormalizeNormalPerPixel(normalWS), 0);
            #endif
            }
            ENDHLSL
        }
    }
}
