Shader "LowPoly/Water"
{
    Properties
    {
        _BaseColor ("Deep water", Color) = (0.05,0.28,0.45,1)
        _ShallowColor ("Shallow water", Color) = (0.30,0.72,0.76,1)
        _FresnelColor ("Horizon tint", Color) = (0.72,0.84,0.95,1)
        _FoamColor ("Foam", Color) = (0.95,0.98,1,1)
        _DepthFade ("Depth for full color (m)", Range(0.5,30)) = 7
        _Refraction ("Refraction", Range(0,0.2)) = 0.04
        _FoamWidth ("Shore foam width (m)", Range(0.1,4)) = 1.2
        _Facet ("Facet size (m)", Range(1,12)) = 4
        _Wave ("Wave strength", Range(0,3)) = 1.2
        _Speed ("Wave speed", Range(0,3)) = 1
        _SpecPower ("Sun glint sharpness", Range(8,256)) = 90
        _SpecStrength ("Sun glint strength", Range(0,2)) = 0.8
        _Ambient ("Extra ambient", Range(0,1)) = 0.15
        [HideInInspector] _UseDepth ("Use depth texture", Float) = 1
        [HideInInspector] _UseOpaque ("Use opaque color texture", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShallowColor;
                half4 _FresnelColor;
                half4 _FoamColor;
                half _DepthFade;
                half _Refraction;
                half _FoamWidth;
                half _Facet;
                half _Wave;
                half _Speed;
                half _SpecPower;
                half _SpecStrength;
                half _Ambient;
                half _UseDepth;
                half _UseOpaque;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // «Гранёные» волны: нормаль постоянна внутри клетки
                float2 cell = floor(IN.positionWS.xz / _Facet);
                float2 cc = (cell + 0.5) * _Facet;
                float t = _Time.y * _Speed;
                float gx = cos(cc.x * 0.21 + t * 1.3) * 0.21 + cos((cc.x + cc.y) * 0.13 - t * 0.9) * 0.13;
                float gz = cos(cc.y * 0.17 - t * 1.1) * 0.17 + cos((cc.x - cc.y) * 0.11 + t * 0.7) * 0.11;
                half3 n = normalize(half3(-gx * _Wave, 1.0, -gz * _Wave));
                float hr = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);

                half3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                Light l = GetMainLight();
                half diff = saturate(dot(n, l.direction));
                half3 hv = normalize(l.direction + v);
                half spec = pow(saturate(dot(n, hv)), _SpecPower) * _SpecStrength;
                half fres = pow(1.0 - saturate(dot(n, v)), 4.0);

                half depthM = 50.0;
                half3 under = _BaseColor.rgb;
                if (_UseDepth > 0.5)
                {
                    float2 suv = GetNormalizedScreenSpaceUV(IN.positionCS);
                    float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                    float surfEye = -TransformWorldToView(IN.positionWS).z;
                    depthM = max(0.0, sceneEye - surfEye);

                    // The opaque-color copy is optional and is disabled on mobile.
                    if (_UseOpaque > 0.5)
                    {
                        float2 ruv = suv + n.xz * _Refraction * saturate(depthM * 0.5);
                        under = SampleSceneColor(ruv);
                    }
                }

                half t01 = saturate(depthM / _DepthFade);
                half3 waterCol = lerp(_ShallowColor.rgb, _BaseColor.rgb, t01);
                half3 lit = waterCol * (SampleSH(n) + _Ambient + l.color * diff * 0.6);
                half3 col = lerp(under, lit, saturate(0.35 + 0.65 * t01));
                col = lerp(col, _FresnelColor.rgb, fres * 0.55);

                // Прибой: полосы пены набегают на берег
                half shore = 1.0 - saturate(depthM / _FoamWidth);
                half wave = 0.5 + 0.5 * sin(depthM * 5.0 - _Time.y * 1.6 + hr * 6.0);
                half foam = shore * (0.35 + 0.65 * step(0.45, wave));
                col = lerp(col, _FoamColor.rgb * (SampleSH(n) + 0.55 + l.color * 0.35), saturate(foam));
                col += l.color * spec;
                col = MixFog(col, IN.fogFactor);

                half a = saturate(depthM / 0.2 + foam);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
