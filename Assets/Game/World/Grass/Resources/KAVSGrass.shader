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
            float dark;
            float cutTime;
            float kind;
            float sunPatch;
        };
        StructuredBuffer<GrassInstance> _Grass;

        float4 _WindParams;  // xy = направление, z = сила, w = скорость
        float4 _Shape;       // x = высота, y = ширина, z = радиус, w = размер порыва
        float4 _Regrow;      // x = пауза, y = отрастание, z = жизнь следа
        float4 _Trail[8];    // xyz = точка, w = время
        half4 _RootTint, _TipTint, _SunTint;
        // Albedo-текстуры травы самого Terrain: младший mip = их средний цвет, без чтения на CPU.
        TEXTURE2D(_GroundBrightMap);
        TEXTURE2D(_GroundDarkMap);
        float _GroundBrightMip;
        float _GroundDarkMip;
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
            float4 data : TEXCOORD2;  // x = доля высоты, y = тёмная трава, z = порыв, w = солнечное пятно
            float2 part : TEXCOORD3;  // x = часть меша, y = цвет цветка
            float fogFactor : TEXCOORD4;
            half3 ground : TEXCOORD5;
        };

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ValueNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i), b = Hash21(i + float2(1, 0));
            float c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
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
            if (!flower && IN.extra.y > 2.5) alive *= 1.0 - smoothstep(16.0, 22.0, distanceXZ);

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

            float height = (flower ? _Shape.x * 1.15 : _Shape.x * IN.root.w) * g.height * alive * grown;

            // Ветер: бегущие по лугу порывы плюс мелкая дрожь.
            float2 windDir = normalize(_WindParams.xy + 1e-5);
            float2 flow = root.xz - windDir * (_Time.y * _WindParams.w * 3.0);
            float gust = ValueNoise(flow / _Shape.w) * 0.72 + ValueNoise(flow / (_Shape.w * 0.31)) * 0.28;
            gust = smoothstep(0.28, 0.82, gust);
            float flutter = sin(_Time.y * (3.1 + _WindParams.w) + Hash21(root.xz) * 6.283 + dot(root.xz, windDir) * 1.3);
            float2 bend = windDir * _WindParams.z * (0.15 + gust * 0.9 + flutter * 0.08);

            float bs, bc;
            sincos(yaw, bs, bc);
            float2 forward = float2(bs, bc);
            float3 right = float3(bc, 0.0, -bs);
            bend += forward * IN.extra.x;

            // Следы: трава отклоняется от игрока и постепенно распрямляется.
            float flatten = 0.0;
            for (int i = 0; i < 8; i++)
            {
                float2 away = root.xz - _Trail[i].xz;
                float distanceSq = dot(away, away);
                if (distanceSq >= 0.7225 || abs(root.y - _Trail[i].y) > 1.5)
                    continue;

                float d = sqrt(distanceSq);
                float fresh = saturate(1.0 - (_Time.y - _Trail[i].w) / _Regrow.z);
                float force = saturate(1.0 - d / 0.85) * fresh;
                if (force > flatten)
                {
                    flatten = force;
                    bend = lerp(bend, away / max(d, 0.05) * 1.5, saturate(force * 1.6));
                }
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
                float taper = 1.0 - arc * 0.55;
                float width = _Shape.y * g.width * widen * taper * step(0.001, alive);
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
            o.data = float4(t, g.dark, gust, g.sunPatch);
            o.part = float2(part, g.kind);
            o.fogFactor = ComputeFogFactor(o.positionCS.z);
            o.ground = lerp(
                SAMPLE_TEXTURE2D_LOD(_GroundBrightMap, sampler_KavsGrass_linear_clamp, float2(0.5, 0.5), _GroundBrightMip).rgb,
                SAMPLE_TEXTURE2D_LOD(_GroundDarkMap, sampler_KavsGrass_linear_clamp, float2(0.5, 0.5), _GroundDarkMip).rgb,
                g.dark);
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
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                float t = i.data.x;
                half3 root = i.ground * _RootTint.rgb;
                half3 tip = i.ground * _TipTint.rgb;
                tip = lerp(tip, tip * _SunTint.rgb, i.data.w);
                half3 albedo = lerp(root, tip, smoothstep(0.1, 1.0, t));
                albedo *= 1.0 + i.data.z * t * t * 0.22;       // светлые волны ветра
                albedo *= lerp(0.86, 1.0, saturate(t * 2.5));  // мягкая тень у корней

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

                float3 normalWS = normalize(i.normalWS);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 sun = mainLight.color * mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 lit = SampleSH(normalWS) + sun * saturate(dot(normalWS, mainLight.direction));
                // Просвет на контровом солнце.
                half back = pow(saturate(dot(viewWS, -mainLight.direction)), 4.0);
                lit += sun * back * t * 0.45;

            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light extraLight = GetAdditionalLight(lightIndex, i.positionWS);
                    lit += extraLight.color * extraLight.distanceAttenuation * saturate(dot(normalWS, extraLight.direction));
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
