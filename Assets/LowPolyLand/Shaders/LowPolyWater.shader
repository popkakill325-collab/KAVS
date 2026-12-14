Shader "LowPoly/Water"
{
    Properties
    {
        _BaseColor ("Water color (A = opacity)", Color) = (0.16,0.50,0.72,0.74)
        _FresnelColor ("Horizon tint", Color) = (0.72,0.84,0.95,1)
        _Facet ("Facet size (m)", Range(1,12)) = 4
        _Wave ("Wave strength", Range(0,3)) = 1.2
        _Speed ("Wave speed", Range(0,3)) = 1
        _SpecPower ("Sun glint sharpness", Range(8,256)) = 90
        _SpecStrength ("Sun glint strength", Range(0,2)) = 0.8
        _Ambient ("Extra ambient", Range(0,1)) = 0.15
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

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _FresnelColor;
                half _Facet;
                half _Wave;
                half _Speed;
                half _SpecPower;
                half _SpecStrength;
                half _Ambient;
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
                // «Гранёная» рябь: нормаль постоянна внутри клетки, поэтому вода выглядит low-poly.
                float2 cell = floor(IN.positionWS.xz / _Facet);
                float2 cc = (cell + 0.5) * _Facet;
                float t = _Time.y * _Speed;
                float gx = cos(cc.x * 0.21 + t * 1.3) * 0.21 + cos((cc.x + cc.y) * 0.13 - t * 0.9) * 0.13;
                float gz = cos(cc.y * 0.17 - t * 1.1) * 0.17 + cos((cc.x - cc.y) * 0.11 + t * 0.7) * 0.11;
                half3 n = normalize(half3(-gx * _Wave, 1.0, -gz * _Wave));

                half3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                Light l = GetMainLight();
                half diff = saturate(dot(n, l.direction));
                half3 h = normalize(l.direction + v);
                half spec = pow(saturate(dot(n, h)), _SpecPower) * _SpecStrength;
                half fres = pow(1.0 - saturate(dot(n, v)), 4.0);

                half3 col = _BaseColor.rgb * (SampleSH(n) + _Ambient + l.color * diff * 0.6);
                col = lerp(col, _FresnelColor.rgb, fres * 0.6) + l.color * spec;
                col = MixFog(col, IN.fogFactor);

                half a = saturate(_BaseColor.a + fres * 0.3 + spec * 0.5);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
