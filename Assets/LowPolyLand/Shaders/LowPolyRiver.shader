Shader "LowPoly/River"
{
    Properties
    {
        _ShallowColor ("Shallow water", Color) = (0.36,0.68,0.72,1)
        _DeepColor ("Deep water", Color) = (0.08,0.34,0.50,1)
        _FoamColor ("Foam", Color) = (0.92,0.97,1,1)
        _Facet ("Facet length (m)", Range(0.5,8)) = 2.5
        _Wave ("Ripple strength", Range(0,3)) = 1.4
        _Speed ("Flow speed", Range(0,6)) = 2.2
        _SpecPower ("Sun glint sharpness", Range(8,256)) = 70
        _SpecStrength ("Sun glint strength", Range(0,2)) = 0.9
        _Ambient ("Extra ambient", Range(0,1)) = 0.18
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

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half _Facet;
                half _Wave;
                half _Speed;
                half _SpecPower;
                half _SpecStrength;
                half _Ambient;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR; // rg = направление течения, b = глубина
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
                half depth = saturate(IN.color.b);
                float spd = length(flow);
                float2 dir = flow / max(spd, 1e-3);
                float2 side = float2(-dir.y, dir.x);

                float along = dot(IN.positionWS.xz, dir);
                float across = dot(IN.positionWS.xz, side);
                float t = _Time.y * _Speed * (0.25 + spd);

                // «Гранёная» рябь бежит вниз по течению: клетки сдвигаются вдоль потока.
                float2 cell = floor(float2(along / _Facet - t, across / (_Facet * 1.7)));
                float h1 = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                float h2 = frac(sin(dot(cell, float2(39.346, 11.135))) * 24634.6345);

                half3 n = normalize(half3(
                    (dir.x * (h1 - 0.5) + side.x * (h2 - 0.5) * 0.6) * _Wave * (0.4 + spd),
                    1.0,
                    (dir.y * (h1 - 0.5) + side.y * (h2 - 0.5) * 0.6) * _Wave * (0.4 + spd)));

                half3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                Light l = GetMainLight();
                half diff = saturate(dot(n, l.direction));
                half3 hv = normalize(l.direction + v);
                half spec = pow(saturate(dot(n, hv)), _SpecPower) * _SpecStrength;

                half3 baseCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, saturate(depth * 1.2));
                half3 col = baseCol * (SampleSH(n) + _Ambient + l.color * diff * 0.6);

                // Пена у берегов и на перекатах.
                half shore = saturate(1.0 - depth * 3.5);
                half foam = shore * (0.30 + 0.70 * step(0.55, h1)) * (0.4 + spd);
                col = lerp(col, _FoamColor.rgb, saturate(foam));
                col += l.color * spec;
                col = MixFog(col, IN.fogFactor);

                half a = lerp(0.55, 0.93, saturate(depth * 1.3));
                a = saturate(max(a, foam * 0.9) + spec * 0.4);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
