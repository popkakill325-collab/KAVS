Shader "LowPoly/River"
{
    Properties
    {
        _ShallowColor ("Shallow water", Color) = (0.38,0.70,0.72,1)
        _DeepColor ("Deep water", Color) = (0.06,0.30,0.45,1)
        _FoamColor ("Foam", Color) = (0.93,0.97,1,1)
        _DepthFade ("Depth for full color (m)", Range(0.2,6)) = 1.6
        _Refraction ("Refraction", Range(0,0.2)) = 0.05
        _FoamWidth ("Shore foam width (m)", Range(0.05,2)) = 0.45
        _Facet ("Ripple length (m)", Range(0.5,8)) = 2.5
        _Wave ("Ripple strength", Range(0,3)) = 1.4
        _Speed ("Flow speed", Range(0,6)) = 2.2
        _SpecPower ("Sun glint sharpness", Range(8,256)) = 70
        _SpecStrength ("Sun glint strength", Range(0,2)) = 0.9
        _Ambient ("Extra ambient", Range(0,1)) = 0.18
        [HideInInspector] _UseDepth ("Use depth/opaque textures", Float) = 1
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
            Cull Off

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
                half4 _ShallowColor;
                half4 _DeepColor;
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
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR; // rg = течение, b = глубина (запасной вариант), a = пороги
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 color : COLOR;
                half fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.color = IN.color;
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 flow = (IN.color.rg - 0.5) * 2.0;
                half depthV = IN.color.b;
                half rapid = IN.color.a;
                float spd = length(flow);
                float2 dir = flow / max(spd, 1e-3);
                float2 side = float2(-dir.y, dir.x);

                // Грани ряби бегут вниз по течению; быстрее на порогах.
                float along = dot(IN.positionWS.xz, dir);
                float across = dot(IN.positionWS.xz, side);
                float t = _Time.y * _Speed * (0.25 + spd * 1.5);
                float2 cell = floor(float2(along / _Facet - t, across / (_Facet * 1.7)));
                float h1 = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                float h2 = frac(sin(dot(cell, float2(39.346, 11.135))) * 24634.6345);

                half amp = _Wave * (0.4 + spd) * (1.0 + rapid);
                half3 n = normalize(half3(
                    (dir.x * (h1 - 0.5) + side.x * (h2 - 0.5) * 0.6) * amp,
                    1.0,
                    (dir.y * (h1 - 0.5) + side.y * (h2 - 0.5) * 0.6) * amp));

                half3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                Light l = GetMainLight();
                half diff = saturate(dot(n, l.direction));
                half3 hv = normalize(l.direction + v);
                half spec = pow(saturate(dot(n, hv)), _SpecPower) * _SpecStrength;

                // Настоящая глубина воды и преломление дна
                half depthM = depthV * 2.0;
                half3 under = _ShallowColor.rgb;
                if (_UseDepth > 0.5)
                {
                    float2 suv = GetNormalizedScreenSpaceUV(IN.positionCS);
                    float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                    float surfEye = -TransformWorldToView(IN.positionWS).z;
                    depthM = max(0.0, sceneEye - surfEye);
                    float2 ruv = suv + n.xz * _Refraction * saturate(depthM);
                    under = SampleSceneColor(ruv);
                }

                half t01 = saturate(depthM / _DepthFade);
                half3 waterCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, t01);
                half3 lit = waterCol * (SampleSH(n) + _Ambient + l.color * diff * 0.6);
                half3 col = lerp(under, lit, saturate(0.30 + 0.70 * t01));

                // Пена у берегов и на перекатах
                half shore = 1.0 - saturate(depthM / _FoamWidth);
                half foam = shore * (0.35 + 0.65 * step(0.5, h1)) * (0.5 + spd) + rapid * step(0.6, h2) * 0.9;
                col = lerp(col, _FoamColor.rgb * (SampleSH(n) + 0.55 + l.color * 0.35), saturate(foam));
                col += l.color * spec;
                col = MixFog(col, IN.fogFactor);

                half a = saturate(depthM / 0.15 + foam);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
